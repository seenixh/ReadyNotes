using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using ReadyNotes.Core;
using ReadyNotes.Documents;

namespace ReadyNotes.Data;

// Binders with a password. Everything their notes say is sealed in the file: names, contents, older versions, pictures and
// the names of their folders. The key is only in memory, from when the password was given until the binder is locked again.
public sealed partial class NoteStore
{
    private readonly Dictionary<string, BinderLock> _locks = [];
    private readonly Dictionary<string, byte[]> _keys = [];
    private readonly HashSet<(string Binder, string Id)> _sealedImages = [];

    public bool HasPassword(string binder) { lock (_lock) return _locks.ContainsKey(binder); }
    public bool IsLocked(string binder) { lock (_lock) return _locks.ContainsKey(binder) && !_keys.ContainsKey(binder); }

    private void ReadLocks(SqliteConnection db)
    {
        var read = new Dictionary<string, BinderLock>();
        using (var r = Command(db, "SELECT id, lock FROM profiles WHERE lock IS NOT NULL").ExecuteReader())
            while (r.Read()) if (BinderLock.Read(r.GetString(1)) is { } one) read[r.GetString(0)] = one;
        lock (_lock)
        {
            // A key stays only where it still fits
            foreach (var id in _keys.Keys.Where(id => !read.TryGetValue(id, out var now) || now.Id != _locks[id].Id).ToList()) Drop(id);
            _locks.Clear();
            foreach (var (id, one) in read) _locks[id] = one;
        }
    }

    private void Drop(string binder)
    {
        if (_keys.Remove(binder, out var key)) CryptographicOperations.ZeroMemory(key);
        _sealedImages.RemoveWhere(i => i.Binder == binder);
    }

    // The key for what is written in a binder now; null when it has no password. A copy: locking wipes the one that is kept.
    private byte[]? KeyOf(string binder) { lock (_lock) return _locks.ContainsKey(binder) ? KeyNow(binder) : null; }

    private byte[] KeyNow(string binder) { lock (_lock) return _keys.TryGetValue(binder, out var key) ? [.. key] : throw new InvalidOperationException("This binder is locked."); }

    private static string SealWith(byte[]? key, string text) => key == null ? text : Seal.Close(key, text);
    private static string OpenWith(byte[]? key, string text) => key == null ? text : Seal.Open(key, text);
    private string Unseal(string? by, string text) => by == null ? text : Seal.Open(KeyNow(by), text);

    /// <summary>Opens a binder. False when this isn't its password.</summary>
    public bool Unlock(string binder, string password)
    {
        BinderLock? its;
        lock (_lock) if (!_locks.TryGetValue(binder, out its) || _keys.ContainsKey(binder)) return true;
        if (its.Open(password) is not { } key) return false;
        lock (_lock) _keys[binder] = key;
        Do(db => DropUnusedSealed(db, binder));
        return true;
    }

    /// <summary>Whether this is the password of a binder, open or not.</summary>
    public bool Fits(string binder, string password)
    {
        BinderLock? its;
        lock (_lock) if (!_locks.TryGetValue(binder, out its)) return true;
        if (its.Open(password) is not { } key) return false;
        CryptographicOperations.ZeroMemory(key);
        return true;
    }

    /// <summary>Forgets a binder's key. What was typed must be written before.</summary>
    public void Lock(string binder) => Ask(_ => { lock (_lock) Drop(binder); return true; });

    /// <summary>
    /// Puts a password on a binder, changes it, or with null takes it off. With the first one everything in the binder is
    /// sealed, and what was readable of it is wiped out of the file.
    /// </summary>
    public void SetPassword(string binder, string? password) => Ask(db =>
    {
        BinderLock? before;
        byte[]? key;
        lock (_lock) before = _locks.GetValueOrDefault(binder);
        if (before == null && password == null) return true;
        key = before == null ? RandomNumberGenerator.GetBytes(Seal.KeySize) : KeyNow(binder);
        var now = password == null ? null : BinderLock.Make(password, key, before?.Id);
        lock (_lock) { if (now != null) _locks[binder] = now; _keys.TryAdd(binder, key); }
        try
        {
            using var t = db.BeginTransaction();
            Command(db, "UPDATE profiles SET lock=$lock WHERE id=$id", ("$lock", now?.ToString()), ("$id", binder)).ExecuteNonQuery();
            if (before == null || now == null)
            {
                var (by, with) = now == null ? (null, null) : (binder, key);
                foreach (var id in Ids(db, "SELECT id FROM notes WHERE profile=$id", binder)) Seals(db, id, by, with);
                foreach (var id in Ids(db, "SELECT id FROM folders WHERE profile=$id", binder))
                    Command(db, "UPDATE folders SET name=$name, sealed=$by WHERE id=$id", ("$name", SealWith(with, ReadSealed(db, "SELECT name, sealed FROM folders WHERE id=$id", id))), ("$by", by), ("$id", id)).ExecuteNonQuery();
                if (now == null) Command(db, "DELETE FROM sealed_images WHERE binder=$id", ("$id", binder)).ExecuteNonQuery();
            }
            t.Commit();
        }
        catch
        {
            lock (_lock) { if (before == null) { _locks.Remove(binder); Drop(binder); } else _locks[binder] = before; }
            throw;
        }
        if (now == null) lock (_lock) { _locks.Remove(binder); Drop(binder); }
        if (before == null) Sweep(db, whole: true);
        return true;
    });

    private static List<string> Ids(SqliteConnection db, string sql, string id)
    {
        var list = new List<string>();
        using var r = Command(db, sql, ("$id", id)).ExecuteReader();
        while (r.Read()) list.Add(r.GetString(0));
        return list;
    }

    // Seals a note and its versions with this key, or opens them. True when readable words were sealed.
    private bool Seals(SqliteConnection db, string id, string? by, byte[]? key)
    {
        string? before;
        using (var r = Command(db, "SELECT sealed FROM notes WHERE id=$id", ("$id", id)).ExecuteReader())
        {
            if (!r.Read()) return false; // a new one
            before = Text(r, 0);
        }
        if (before == by) return false;
        var old = before == null ? null : KeyNow(before);
        if (old == null) _toWipe.UnionWith(Ids(db, "SELECT doc FROM notes WHERE id=$id UNION ALL SELECT doc FROM versions WHERE note=$id", id).SelectMany(PicturesOf));
        string Again(string text) => SealWith(key, OpenWith(old, text));

        string? title;
        string auto, doc, text;
        using (var r = Command(db, "SELECT title, auto_title, doc, text FROM notes WHERE id=$id", ("$id", id)).ExecuteReader())
        {
            r.Read();
            (title, auto, doc, text) = (Text(r, 0), r.GetString(1), OpenWith(old, r.GetString(2)), r.GetString(3));
        }
        BringPictures(db, doc, by, key);
        Command(db, "UPDATE notes SET title=$title, auto_title=$auto, doc=$doc, text=$text, sealed=$by WHERE id=$id",
            ("$title", title == null ? null : Again(title)), ("$auto", Again(auto)), ("$doc", SealWith(key, doc)), ("$text", Again(text)), ("$by", by), ("$id", id)).ExecuteNonQuery();

        var versions = new List<long>();
        using (var r = Command(db, "SELECT id FROM versions WHERE note=$id", ("$id", id)).ExecuteReader()) while (r.Read()) versions.Add(r.GetInt64(0));
        foreach (var version in versions)
        {
            string was;
            using (var r = Command(db, "SELECT doc, text, sealed FROM versions WHERE id=$id", ("$id", version)).ExecuteReader())
            {
                r.Read();
                (doc, text, was) = (r.GetString(0), r.GetString(1), Text(r, 2) ?? "");
            }
            var its = was == "" ? null : was == before ? old : KeyNow(was);
            (doc, text) = (OpenWith(its, doc), OpenWith(its, text));
            BringPictures(db, doc, by, key);
            Command(db, "UPDATE versions SET doc=$doc, text=$text, sealed=$by WHERE id=$id", ("$doc", SealWith(key, doc)), ("$text", SealWith(key, text)), ("$by", by), ("$id", version)).ExecuteNonQuery();
        }
        return before == null;
    }

    // ---- Pictures -----------------------------------------------------------------------------------------------------

    [GeneratedRegex("<img id=\"([0-9a-f]+)\"")]
    private static partial Regex PictureIn();

    private byte[]? Picture(SqliteConnection db, string id)
    {
        if (Command(db, "SELECT data FROM images WHERE id=$id", ("$id", id)).ExecuteScalar() is byte[] data) return data;
        List<string> open;
        lock (_lock) open = [.. _keys.Keys];
        foreach (var binder in open)
        {
            var key = KeyNow(binder);
            if (Command(db, "SELECT data FROM sealed_images WHERE binder=$binder AND id=$id", ("$binder", binder), ("$id", Seal.NameOf(key, id))).ExecuteScalar() is byte[] closed) return Seal.Open(key, closed);
        }
        return null;
    }

    private static void AddSealed(SqliteConnection db, string binder, byte[] key, string id, byte[] data) =>
        Command(db, "INSERT OR IGNORE INTO sealed_images(binder, id, data) VALUES($binder, $id, $data)", ("$binder", binder), ("$id", Seal.NameOf(key, id)), ("$data", Seal.Close(key, data))).ExecuteNonQuery();

    private static List<string> PicturesOf(string doc) => doc.Contains("<img", StringComparison.Ordinal) ? [.. PictureIn().Matches(doc).Select(m => m.Groups[1].Value).Distinct()] : [];

    // A note can show pictures that came along from another one: they have to be where its own are, or they go when that one is locked
    private void BringPictures(SqliteConnection db, string doc, string? by, byte[]? key, bool settled = false)
    {
        foreach (var id in PicturesOf(doc))
        {
            lock (_lock) if (by == null ? _knownImages.Contains(id) : _sealedImages.Contains((by, id))) continue;
            bool there = by == null ? Command(db, "SELECT 1 FROM images WHERE id=$id", ("$id", id)).ExecuteScalar() != null
                : Command(db, "SELECT 1 FROM sealed_images WHERE binder=$binder AND id=$id", ("$binder", by), ("$id", Seal.NameOf(key!, id))).ExecuteScalar() != null;
            if (!there)
            {
                if (Picture(db, id) is not { } data) continue;
                if (by == null) Command(db, "INSERT OR IGNORE INTO images(id, data) VALUES($id, $data)", ("$id", id), ("$data", data)).ExecuteNonQuery();
                else AddSealed(db, by, key!, id, data);
            }
            // One that only comes with what is being written now may not stay, when that goes wrong
            else if (settled) lock (_lock) if (by == null) _knownImages.Add(id); else _sealedImages.Add((by, id));
        }
    }

    private readonly HashSet<string> _toWipe = []; // readable pictures of notes that are sealed now

    // After words were sealed: the pictures only they showed go, and what the file still had of it is wiped
    private void Sweep(SqliteConnection db, bool whole)
    {
        foreach (var id in _toWipe.ToList())
        {
            if (Command(db, "SELECT 1 WHERE EXISTS(SELECT 1 FROM notes WHERE instr(doc, $id)) OR EXISTS(SELECT 1 FROM versions WHERE instr(doc, $id))", ("$id", id)).ExecuteScalar() != null) continue;
            lock (_lock) { _knownImages.Remove(id); _newImages.Remove(id); }
            Command(db, "DELETE FROM images WHERE id=$id", ("$id", id)).ExecuteNonQuery();
        }
        _toWipe.Clear();
        try
        {
            if (whole) Run(db, "VACUUM");
            Run(db, "PRAGMA wal_checkpoint(TRUNCATE)");
        }
        catch (SqliteException e) { Log.Warn("What was readable before couldn't all be wiped out of the notes file yet", e); }
    }

    private void DropUnusedSealed(SqliteConnection db, string binder)
    {
        var key = KeyNow(binder);
        var used = new HashSet<string>();
        foreach (var table in new[] { "notes", "versions" })
        {
            using var r = Command(db, $"SELECT doc FROM {table} WHERE sealed=$binder", ("$binder", binder)).ExecuteReader();
            while (r.Read()) foreach (var id in PicturesOf(OpenWith(key, r.GetString(0)))) used.Add(Seal.NameOf(key, id));
        }
        lock (_lock) foreach (var (its, id) in _sealedImages) if (its == binder) used.Add(Seal.NameOf(key, id));
        foreach (var id in Ids(db, "SELECT id FROM sealed_images WHERE binder=$id", binder).Where(id => !used.Contains(id)))
            Command(db, "DELETE FROM sealed_images WHERE binder=$binder AND id=$id", ("$binder", binder), ("$id", id)).ExecuteNonQuery();
    }

    // ---- What is asked about notes that may be locked -------------------------------------------------------------------

    /// <summary>All notes there are, also those in a locked binder: which binder each is in.</summary>
    public Dictionary<string, string> AllNotes() => Ask(db =>
    {
        var all = new Dictionary<string, string>();
        using var r = Command(db, "SELECT id, profile FROM notes").ExecuteReader();
        while (r.Read()) all[r.GetString(0)] = r.GetString(1);
        return all;
    });

    /// <summary>The notes that have a post-it on the desktop, of those that can be read.</summary>
    public List<string> NotesOnDesktop() => Ask(db =>
    {
        var list = new List<string>();
        using var r = Command(db, "SELECT id, profile, sealed, doc FROM notes WHERE sealed IS NOT NULL OR instr(doc, $mark)", ("$mark", DocXml.DesktopMark)).ExecuteReader();
        while (r.Read())
            if (!IsLocked(r.GetString(1)) && (r.IsDBNull(2) || Unseal(r.GetString(2), r.GetString(3)).Contains(DocXml.DesktopMark, StringComparison.Ordinal))) list.Add(r.GetString(0));
        return list;
    });

    // ---- Reminders ----------------------------------------------------------------------------------------------------

    public List<Reminder> LoadReminders() => Ask(db =>
    {
        var list = new List<Reminder>();
        using var r = Command(db, "SELECT note, sticky, due FROM reminders").ExecuteReader();
        while (r.Read()) list.Add(new Reminder(r.GetString(0), r.GetString(1), Time(r.GetInt64(2))));
        return list;
    });

    public void SaveReminder(Reminder one) =>
        Do(db => Command(db, "INSERT INTO reminders(note, sticky, due) VALUES($note, $sticky, $due) ON CONFLICT(note, sticky) DO UPDATE SET due=$due", ("$note", one.NoteId), ("$sticky", one.Sticky), ("$due", Time(one.Due))).ExecuteNonQuery());

    public void RemoveReminder(string note, string sticky) => Do(db => Command(db, "DELETE FROM reminders WHERE note=$note AND sticky=$sticky", ("$note", note), ("$sticky", sticky)).ExecuteNonQuery());
}

/// <summary>When to say something about a note, or about the post-it on it that has this name.</summary>
public sealed record Reminder(string NoteId, string Sticky, DateTime Due);

/// <summary>The pictures of one note: what is put into it is kept like the note itself, sealed when its binder has a password.</summary>
public sealed class NoteImages(NoteStore store, Note note) : INoteImages
{
    public byte[]? Get(string id) => store.Get(id);
    public string Add(byte[] data) => store.Add(data, note.BinderId);
}

/// <summary>The pictures of notes that are on their way into a binder.</summary>
public sealed class BinderImages(NoteStore store, Binder binder) : INoteImages
{
    public byte[]? Get(string id) => store.Get(id);
    public string Add(byte[] data) => store.Add(data, binder.Id);
}
