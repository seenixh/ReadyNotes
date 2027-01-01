using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using ReadyNotes.Core;
using ReadyNotes.Documents;

namespace ReadyNotes.Data;

/// <summary>
/// All notes, in one database file. Every change is written at once, and a write only counts as done when it is on the
/// disk itself (synchronous=FULL), so a crash or a power cut loses nothing that was reported as saved. One thread does
/// all the reading and writing; the window only hands work to it.
/// </summary>
public sealed partial class NoteStore : INoteImages, IDisposable
{
    /// <summary>What the file looks like: 2 came with folders and the order of the list, 3 with passwords and reminders.</summary>
    public const int SchemaVersion = 3;

    private readonly BlockingCollection<Action<SqliteConnection>> _work = [];
    private readonly Thread _thread;
    private readonly SqliteConnection _db;
    private readonly Lock _lock = new();
    // The newest contents of each note that still have to be written: typing faster than the disk only replaces them
    private readonly Dictionary<string, Content> _waiting = [];
    private readonly Dictionary<string, byte[]> _images = [];
    private readonly HashSet<string> _knownImages = [];
    // Pictures put into a note since the start: the note may not be written yet, so they aren't unused
    private readonly HashSet<string> _newImages = [];
    private int _open;

    private sealed record Content(string Doc, string Text, string AutoTitle, DateTime Modified, bool KeepVersion);

    /// <summary>A note's contents are on the disk. Raised on the store's own thread.</summary>
    public event Action<string, DateTime>? Saved;
    /// <summary>Something couldn't be written; contents of notes are tried again. Raised on the store's own thread.</summary>
    public event Action<Exception>? Failed;

    public string FilePath { get; }
    /// <summary>Where the app keeps its own copies of the file; null when it keeps none.</summary>
    public string? SafetyFolder { get; }

    /// <summary>What was done about a damaged file at the start, to tell the user; null when all was well.</summary>
    public string? Recovery { get; private set; }

    /// <summary>How long after a version was kept the next one is.</summary>
    public static TimeSpan VersionEvery { get; set; } = TimeSpan.FromMinutes(5);
    public const int VersionsKept = 100;

    public NoteStore(string file, string? safetyFolder = null)
    {
        (FilePath, SafetyFolder) = (file, safetyFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        _db = OpenSound(file, safetyFolder);
        using (var r = Command(_db, "SELECT id FROM images").ExecuteReader()) while (r.Read()) _knownImages.Add(r.GetString(0));
        ReadLocks(_db);
        _thread = new Thread(Loop) { IsBackground = true, Name = "Notes" };
        _thread.Start();
    }

    // ---- Opening ----------------------------------------------------------------------------------------------------

    public static SqliteConnection Connect(string file, bool readOnly = false)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false, Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate }.ToString());
        db.Open();
        Run(db, "PRAGMA busy_timeout=5000");
        return db;
    }

    private static SqliteConnection Open(string file, string? safetyFolder)
    {
        var db = Connect(file);
        try
        {
            Run(db, "PRAGMA journal_mode=WAL");
            Run(db, "PRAGMA synchronous=FULL");
            Run(db, "PRAGMA secure_delete=ON"); // what is deleted is overwritten, not only left out
            if (!IsSound(db)) throw new SqliteException("The file is damaged", 11);
            KeepBeforeUpgrade(db, file, safetyFolder);
            Prepare(db);
            return db;
        }
        catch { db.Dispose(); throw; }
    }

    public static bool IsSound(SqliteConnection db) => Command(db, "PRAGMA quick_check(1)").ExecuteScalar() as string == "ok";

    private SqliteConnection OpenSound(string file, string? safetyFolder)
    {
        try { return Open(file, safetyFolder); }
        catch (SqliteException e) when (e.SqliteErrorCode is 11 or 26) // damaged, or not a database at all
        {
            Log.Error("The notes file is damaged", e);
            var aside = Path.Combine(Path.GetDirectoryName(file)!, $"notes-damaged-{DateTime.Now:yyyyMMdd-HHmmss}.db");
            File.Move(file, aside);
            foreach (var part in new[] { "-wal", "-shm" }) if (File.Exists(file + part)) File.Move(file + part, aside + part);
            var copies = safetyFolder != null && Directory.Exists(safetyFolder) ? Directory.GetFiles(safetyFolder, "notes-*.db").OrderDescending().ToArray() : [];
            foreach (var copy in copies)
                try
                {
                    File.Copy(copy, file, overwrite: true);
                    var db = Open(file, null);
                    Recovery = $"The file with your notes was damaged, so the app went back to its own copy from {File.GetLastWriteTime(copy):f}. The damaged file was kept: {aside}";
                    Log.Warn("Went back to a safety copy");
                    return db;
                }
                catch (SqliteException x) { Log.Warn("A safety copy couldn't be used", x); }
            foreach (var part in new[] { "", "-wal", "-shm" }) File.Delete(file + part);
            Recovery = $"The file with your notes was damaged and there was no copy to go back to. It was kept, and the app started with an empty one: {aside}";
            return Open(file, null);
        }
    }

    public static int VersionOf(SqliteConnection db) => Convert.ToInt32(Command(db, "PRAGMA user_version").ExecuteScalar());

    // The file as the earlier version of the app left it
    private static void KeepBeforeUpgrade(SqliteConnection db, string file, string? folder)
    {
        int version = VersionOf(db);
        if (folder == null || version is 0 or >= SchemaVersion) return;
        try
        {
            Directory.CreateDirectory(folder);
            CopyTo(file, Path.Combine(folder, $"before-upgrade-from-{version}.db"));
            Log.Info($"Upgrading the notes file from version {version} to {SchemaVersion}; a copy was kept");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException or InvalidDataException) { Log.Warn("The copy before the upgrade couldn't be made", e); }
    }

    /// <summary>Makes the tables, or adds what an older file doesn't have yet.</summary>
    public static void Prepare(SqliteConnection db)
    {
        int version = VersionOf(db);
        if (version > SchemaVersion) throw new InvalidDataException("The notes were saved by a newer version of the app.");
        if (version == SchemaVersion) return;
        using var t = db.BeginTransaction();
        if (version < 1) Run(db, """
            CREATE TABLE profiles(id TEXT PRIMARY KEY, name TEXT NOT NULL, color TEXT, position INTEGER NOT NULL, active_note TEXT);
            CREATE TABLE notes(id TEXT PRIMARY KEY, profile TEXT NOT NULL REFERENCES profiles(id), title TEXT, auto_title TEXT NOT NULL DEFAULT '', doc TEXT NOT NULL DEFAULT '', text TEXT NOT NULL DEFAULT '',
                color TEXT, pinned INTEGER NOT NULL DEFAULT 0, created INTEGER NOT NULL, modified INTEGER NOT NULL, tab INTEGER, caret INTEGER NOT NULL DEFAULT 0, scroll REAL NOT NULL DEFAULT 0,
                archived INTEGER, deleted INTEGER);
            CREATE TABLE versions(id INTEGER PRIMARY KEY AUTOINCREMENT, note TEXT NOT NULL, taken INTEGER NOT NULL, doc TEXT NOT NULL, text TEXT NOT NULL);
            CREATE INDEX versions_note ON versions(note, taken);
            CREATE TABLE images(id TEXT PRIMARY KEY, data BLOB NOT NULL);
            CREATE TABLE settings(key TEXT PRIMARY KEY, value TEXT NOT NULL);
            CREATE TABLE words(word TEXT PRIMARY KEY);
            """);
        if (version < 2) Run(db, """
            CREATE TABLE folders(id TEXT PRIMARY KEY, profile TEXT NOT NULL REFERENCES profiles(id), name TEXT NOT NULL, list_order INTEGER, folded INTEGER NOT NULL DEFAULT 0);
            ALTER TABLE notes ADD COLUMN folder TEXT;
            ALTER TABLE notes ADD COLUMN list_order INTEGER;
            """);
        // "sealed" says with which binder's key the words in a row are sealed; without one they are as they are
        if (version < 3) Run(db, """
            ALTER TABLE profiles ADD COLUMN lock TEXT;
            ALTER TABLE notes ADD COLUMN sealed TEXT;
            ALTER TABLE versions ADD COLUMN sealed TEXT;
            ALTER TABLE folders ADD COLUMN sealed TEXT;
            CREATE TABLE sealed_images(binder TEXT NOT NULL, id TEXT NOT NULL, data BLOB NOT NULL, PRIMARY KEY(binder, id));
            CREATE TABLE reminders(note TEXT NOT NULL, sticky TEXT NOT NULL DEFAULT '', due INTEGER NOT NULL, PRIMARY KEY(note, sticky));
            """);
        Run(db, $"PRAGMA user_version={SchemaVersion}");
        t.Commit();
    }

    // ---- The thread ---------------------------------------------------------------------------------------------------

    private void Loop()
    {
        foreach (var work in _work.GetConsumingEnumerable())
        {
            try { work(_db); }
            catch (Exception e)
            {
                Log.Error("The notes file couldn't be written", e);
                Failed?.Invoke(e);
            }
            finally { Interlocked.Decrement(ref _open); }
        }
    }

    private void Do(Action<SqliteConnection> work)
    {
        Interlocked.Increment(ref _open);
        _work.Add(work);
    }

    /// <summary>Runs on the store's thread, after everything handed in before, and waits for the answer.</summary>
    private T Ask<T>(Func<SqliteConnection, T> question)
    {
        var answer = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Do(db =>
        {
            try { answer.SetResult(question(db)); }
            catch (Exception e) { answer.SetException(e); }
        });
        return answer.Task.GetAwaiter().GetResult();
    }

    /// <summary>Waits until everything handed in is written; false when that took too long or something is still waiting.</summary>
    public bool Flush(int milliseconds = 10_000)
    {
        var until = Environment.TickCount64 + milliseconds;
        while (Volatile.Read(ref _open) > 0)
        {
            if (Environment.TickCount64 > until) return false;
            Thread.Sleep(2);
        }
        lock (_lock) return _waiting.Count == 0;
    }

    public bool HasWaiting { get { lock (_lock) return _waiting.Count > 0 || Volatile.Read(ref _open) > 0; } }

    public void Dispose()
    {
        if (_work.IsAddingCompleted) return;
        lock (_lock) foreach (var id in _waiting.Keys) Do(db => WriteContent(db, id)); // one more try for what failed
        _work.CompleteAdding();
        _thread.Join(10_000);
        _db.Dispose();
    }

    // ---- Notes --------------------------------------------------------------------------------------------------------

    public List<Binder> LoadBinders() => Ask(db =>
    {
        var list = new List<Binder>();
        using var r = Command(db, "SELECT id, name, color, position, active_note FROM profiles ORDER BY position, name").ExecuteReader();
        while (r.Read()) list.Add(new Binder { Id = r.GetString(0), Name = r.GetString(1), Color = Text(r, 2), Position = r.GetInt32(3), ActiveNote = Text(r, 4), HasPassword = HasPassword(r.GetString(0)), IsLocked = IsLocked(r.GetString(0)) });
        return list;
    });

    /// <summary>The folders of one binder, or of all that aren't locked.</summary>
    public List<NoteFolder> LoadFolders(string? binder = null) => Ask(db =>
    {
        var list = new List<NoteFolder>();
        using var r = Command(db, "SELECT id, profile, name, list_order, folded, sealed FROM folders WHERE $binder IS NULL OR profile=$binder", ("$binder", binder)).ExecuteReader();
        while (r.Read())
            if (!IsLocked(r.GetString(1)))
                list.Add(new NoteFolder { Id = r.GetString(0), BinderId = r.GetString(1), Name = Unseal(Text(r, 5), r.GetString(2)), Order = r.IsDBNull(3) ? null : r.GetInt32(3), Folded = r.GetInt32(4) != 0 });
        return list;
    });

    public void SaveFolder(NoteFolder f)
    {
        var key = KeyOf(f.BinderId);
        (string, object?)[] values = [("$id", f.Id), ("$profile", f.BinderId), ("$name", SealWith(key, f.Name)), ("$order", f.Order), ("$folded", f.Folded ? 1 : 0), ("$sealed", key == null ? null : f.BinderId)];
        Do(db => Command(db, "INSERT INTO folders(id, profile, name, list_order, folded, sealed) VALUES($id, $profile, $name, $order, $folded, $sealed) ON CONFLICT(id) DO UPDATE SET profile=$profile, name=$name, list_order=$order, folded=$folded, sealed=$sealed", values).ExecuteNonQuery());
    }

    /// <summary>Removes a folder; its notes must have left it before.</summary>
    public void RemoveFolder(string id) => Do(db => Command(db, "DELETE FROM folders WHERE id=$id", ("$id", id)).ExecuteNonQuery());

    /// <summary>The notes of one binder, or of all that aren't locked.</summary>
    public List<Note> LoadNotes(string? binder = null) => Ask(db =>
    {
        var list = new List<Note>();
        using var r = Command(db, "SELECT id, profile, title, auto_title, text, color, pinned, created, modified, tab, caret, scroll, archived, deleted, folder, list_order, sealed FROM notes WHERE $binder IS NULL OR profile=$binder", ("$binder", binder)).ExecuteReader();
        while (r.Read())
        {
            if (IsLocked(r.GetString(1))) continue;
            var by = Text(r, 16);
            list.Add(new Note
            {
                Id = r.GetString(0), BinderId = r.GetString(1), CustomTitle = r.IsDBNull(2) ? null : Unseal(by, r.GetString(2)), AutoTitle = Unseal(by, r.GetString(3)), Text = Unseal(by, r.GetString(4)), Color = Text(r, 5), Pinned = r.GetInt32(6) != 0,
                Created = Time(r.GetInt64(7)), Modified = Time(r.GetInt64(8)), Tab = r.IsDBNull(9) ? null : r.GetInt32(9), Caret = r.GetInt32(10), Scroll = r.GetDouble(11),
                Archived = r.IsDBNull(12) ? null : Time(r.GetInt64(12)), Deleted = r.IsDBNull(13) ? null : Time(r.GetInt64(13)),
                FolderId = Text(r, 14), Order = r.IsDBNull(15) ? null : r.GetInt32(15),
            });
        }
        return list;
    });

    public string LoadDoc(string id)
    {
        lock (_lock) if (_waiting.TryGetValue(id, out var newest)) return newest.Doc;
        return Ask(db => ReadSealed(db, "SELECT doc, sealed FROM notes WHERE id=$id", id));
    }

    private string ReadSealed(SqliteConnection db, string sql, object id)
    {
        using var r = Command(db, sql, ("$id", id)).ExecuteReader();
        return r.Read() ? Unseal(Text(r, 1), r.GetString(0)) : "";
    }

    /// <summary>Hands in a note's contents, to be written at once.</summary>
    /// <param name="keepVersion">Keeps what was there before as a version, however recent the last one is.</param>
    public void SaveContent(Note note, string doc, bool keepVersion = false)
    {
        lock (_lock)
        {
            keepVersion |= _waiting.TryGetValue(note.Id, out var before) && before.KeepVersion;
            _waiting[note.Id] = new Content(doc, note.Text, note.AutoTitle, note.Modified, keepVersion);
            if (before != null) return; // its turn comes already
        }
        Do(db => WriteContent(db, note.Id));
    }

    private void WriteContent(SqliteConnection db, string id)
    {
        Content? c;
        lock (_lock) if (!_waiting.TryGetValue(id, out c)) return;
        try
        {
            using (var t = db.BeginTransaction())
            {
                // It is sealed or not like the note itself; one whose binder is locked can't be written, and isn't written readable either
                var by = Command(db, "SELECT sealed FROM notes WHERE id=$id", ("$id", id)).ExecuteScalar() as string;
                var key = by == null ? null : KeyNow(by);
                KeepVersion(db, id, c, by, key);
                BringPictures(db, c.Doc, by, key, settled: true);
                Command(db, "UPDATE notes SET doc=$doc, text=$text, auto_title=$title, modified=$at WHERE id=$id", ("$doc", SealWith(key, c.Doc)), ("$text", SealWith(key, c.Text)), ("$title", SealWith(key, c.AutoTitle)), ("$at", Time(c.Modified)), ("$id", id)).ExecuteNonQuery();
                t.Commit();
            }
        }
        catch (Exception e)
        {
            Log.Error("A note couldn't be saved; trying again", e);
            Failed?.Invoke(e);
            Task.Delay(1000).ContinueWith(_ => { try { Do(d => WriteContent(d, id)); } catch (InvalidOperationException) { /* closing: Dispose tries once more */ } });
            return;
        }
        bool newer;
        lock (_lock)
        {
            newer = _waiting.TryGetValue(id, out var now) && !ReferenceEquals(now, c);
            if (!newer) _waiting.Remove(id);
        }
        if (newer) Do(d => WriteContent(d, id));
        else Saved?.Invoke(id, DateTime.Now);
    }

    // What a note said before is kept every few minutes, and whenever more than half of it goes at once
    private static void KeepVersion(SqliteConnection db, string id, Content c, string? by, byte[]? key)
    {
        string doc, text;
        DateTime modified, created;
        using (var r = Command(db, "SELECT doc, text, modified, created FROM notes WHERE id=$id", ("$id", id)).ExecuteReader())
        {
            if (!r.Read()) return;
            (doc, text, modified, created) = (OpenWith(key, r.GetString(0)), OpenWith(key, r.GetString(1)), Time(r.GetInt64(2)), Time(r.GetInt64(3)));
        }
        if (string.IsNullOrWhiteSpace(text) && !doc.Contains("<img") && !doc.Contains("<sh ") || doc == c.Doc) return;
        var last = Command(db, "SELECT MAX(taken) FROM versions WHERE note=$id", ("$id", id)).ExecuteScalar() is long at ? Time(at) : created;
        bool bigLoss = text.Length >= 40 && c.Text.Length < text.Length / 2;
        if (!c.KeepVersion && !bigLoss && c.Modified - last < VersionEvery) return;
        Command(db, "INSERT INTO versions(note, taken, doc, text, sealed) VALUES($id, $at, $doc, $text, $by)", ("$id", id), ("$at", Time(modified)), ("$doc", SealWith(key, doc)), ("$text", SealWith(key, text)), ("$by", by)).ExecuteNonQuery();
        Command(db, "DELETE FROM versions WHERE note=$id AND id NOT IN (SELECT id FROM versions WHERE note=$id ORDER BY id DESC LIMIT $n)", ("$id", id), ("$n", VersionsKept)).ExecuteNonQuery();
    }

    /// <summary>Adds a note, or writes everything about it but its contents. When it went to a binder with a password, or left one, its contents are sealed or opened.</summary>
    public void SaveNote(Note n)
    {
        var (id, by, key) = (n.Id, n.BinderId, KeyOf(n.BinderId));
        if (key == null) by = null;
        var values = Values(n, by, key);
        Do(db =>
        {
            using var t = db.BeginTransaction();
            bool closed = Seals(db, id, by, key);
            WriteNote(db, values);
            t.Commit();
            if (closed) Sweep(db, whole: false);
        });
    }

    private static void WriteNote(SqliteConnection db, (string, object?)[] values) =>
        Command(db, """
            INSERT INTO notes(id, profile, title, color, pinned, created, modified, tab, caret, scroll, archived, deleted, folder, list_order, sealed) VALUES($id, $profile, $title, $color, $pinned, $created, $modified, $tab, $caret, $scroll, $archived, $deleted, $folder, $order, $sealed)
            ON CONFLICT(id) DO UPDATE SET profile=$profile, title=$title, color=$color, pinned=$pinned, tab=$tab, caret=$caret, scroll=$scroll, archived=$archived, deleted=$deleted, folder=$folder, list_order=$order
            """, values).ExecuteNonQuery();

    /// <summary>
    /// Adds many new notes with their contents in one step: each by itself would take the disk several milliseconds. When that
    /// doesn't work they go in one by one, which tries again until each is written.
    /// </summary>
    public void AddNotes(IReadOnlyList<(Note Note, string Doc)> notes)
    {
        var all = notes.Select(n => { var key = KeyOf(n.Note.BinderId); return (n.Note.Id, Values: Values(n.Note, key == null ? null : n.Note.BinderId, key), By: key == null ? null : n.Note.BinderId, Key: key, n.Doc, n.Note.Text, n.Note.AutoTitle); }).ToList();
        Do(db =>
        {
            try
            {
                using var t = db.BeginTransaction();
                foreach (var n in all)
                {
                    WriteNote(db, n.Values);
                    BringPictures(db, n.Doc, n.By, n.Key, settled: true);
                    Command(db, "UPDATE notes SET doc=$doc, text=$text, auto_title=$title WHERE id=$id", ("$doc", SealWith(n.Key, n.Doc)), ("$text", SealWith(n.Key, n.Text)), ("$title", SealWith(n.Key, n.AutoTitle)), ("$id", n.Id)).ExecuteNonQuery();
                }
                t.Commit();
            }
            catch (Exception e)
            {
                Log.Error("Notes couldn't be added in one step; trying one by one", e);
                foreach (var (note, doc) in notes) { SaveNote(note); SaveContent(note, doc); }
            }
        });
    }

    public void SaveNotes(IEnumerable<Note> notes) { foreach (var n in notes) SaveNote(n); }

    private static (string, object?)[] Values(Note n, string? by, byte[]? key) =>
        [("$id", n.Id), ("$profile", n.BinderId), ("$color", n.Color), ("$pinned", n.Pinned ? 1 : 0), ("$created", Time(n.Created)), ("$modified", Time(n.Modified)),
         ("$tab", n.Tab), ("$caret", n.Caret), ("$scroll", double.IsFinite(n.Scroll) ? n.Scroll : 0), ("$archived", n.Archived is { } a ? Time(a) : null), ("$deleted", n.Deleted is { } d ? Time(d) : null), ("$folder", n.FolderId), ("$order", n.Order),
         ("$title", n.CustomTitle == null ? null : SealWith(key, n.CustomTitle)), ("$sealed", by)];

    /// <summary>Deletes notes for good, with their versions.</summary>
    public void Remove(IEnumerable<string> ids)
    {
        var list = ids.ToList();
        lock (_lock) foreach (var id in list) _waiting.Remove(id);
        Do(db =>
        {
            using var t = db.BeginTransaction();
            foreach (var id in list)
            {
                Command(db, "DELETE FROM versions WHERE note=$id", ("$id", id)).ExecuteNonQuery();
                Command(db, "DELETE FROM reminders WHERE note=$id", ("$id", id)).ExecuteNonQuery();
                Command(db, "DELETE FROM notes WHERE id=$id", ("$id", id)).ExecuteNonQuery();
            }
            t.Commit();
        });
    }

    public void SaveBinder(Binder p)
    {
        (string, object?)[] values = [("$id", p.Id), ("$name", p.Name), ("$color", p.Color), ("$position", p.Position), ("$active", p.ActiveNote)];
        Do(db => Command(db, "INSERT INTO profiles(id, name, color, position, active_note) VALUES($id, $name, $color, $position, $active) ON CONFLICT(id) DO UPDATE SET name=$name, color=$color, position=$position, active_note=$active", values).ExecuteNonQuery());
    }

    /// <summary>Removes a binder; its notes must have moved to another one before.</summary>
    public void RemoveBinder(string id) => Do(db => Command(db, "DELETE FROM profiles WHERE id=$id", ("$id", id)).ExecuteNonQuery());

    // ---- Versions -----------------------------------------------------------------------------------------------------

    public List<NoteVersion> Versions(string note) => Ask(db =>
    {
        var list = new List<NoteVersion>();
        using var r = Command(db, "SELECT id, taken, text, sealed FROM versions WHERE note=$id ORDER BY id DESC", ("$id", note)).ExecuteReader();
        while (r.Read()) list.Add(new NoteVersion(r.GetInt64(0), Time(r.GetInt64(1)), Unseal(Text(r, 3), r.GetString(2))));
        return list;
    });

    public string VersionDoc(long id) => Ask(db => ReadSealed(db, "SELECT doc, sealed FROM versions WHERE id=$id", id));

    // ---- Pictures -----------------------------------------------------------------------------------------------------

    public byte[]? Get(string id)
    {
        lock (_lock) if (_images.TryGetValue(id, out var data)) return data;
        return Ask(db => Picture(db, id));
    }

    /// <summary>Keeps a picture, and returns its key.</summary>
    public string Add(byte[] data) => Add(data, null);

    /// <param name="binder">The binder of the note it is for: with a password on that, the picture is sealed too.</param>
    public string Add(byte[] data, string? binder)
    {
        var id = Convert.ToHexStringLower(SHA256.HashData(data))[..32];
        if (binder != null && KeyOf(binder) is { } key)
        {
            lock (_lock)
            {
                if (!_sealedImages.Add((binder, id))) return id;
                _images[id] = data;
            }
            Do(db =>
            {
                AddSealed(db, binder, key, id, data);
                lock (_lock) _images.Remove(id);
            });
            return id;
        }
        lock (_lock)
        {
            _newImages.Add(id);
            if (!_knownImages.Add(id)) return id;
            _images[id] = data; // until it is written
        }
        Do(db =>
        {
            Command(db, "INSERT OR IGNORE INTO images(id, data) VALUES($id, $data)", ("$id", id), ("$data", data)).ExecuteNonQuery();
            lock (_lock) _images.Remove(id);
        });
        return id;
    }

    /// <summary>Drops pictures no note or version shows any more. Only at the start, before anything can be undone.</summary>
    public void DropUnusedImages() => Do(db =>
    {
        var unused = new List<string>();
        using (var r = Command(db, "SELECT id FROM images i WHERE NOT EXISTS(SELECT 1 FROM notes WHERE instr(doc, i.id)) AND NOT EXISTS(SELECT 1 FROM versions WHERE instr(doc, i.id))").ExecuteReader())
            while (r.Read()) unused.Add(r.GetString(0));
        foreach (var id in unused)
        {
            lock (_lock) { if (_newImages.Contains(id)) continue; _knownImages.Remove(id); }
            Command(db, "DELETE FROM images WHERE id=$id", ("$id", id)).ExecuteNonQuery();
        }
        if (unused.Count > 0) Log.Info($"Dropped {unused.Count} pictures no note uses any more");
    });

    // ---- Settings and words -------------------------------------------------------------------------------------------

    public string? Setting(string key) => Ask(db => Command(db, "SELECT value FROM settings WHERE key=$key", ("$key", key)).ExecuteScalar() as string);

    public void SaveSetting(string key, string value) =>
        Do(db => Command(db, "INSERT INTO settings(key, value) VALUES($key, $value) ON CONFLICT(key) DO UPDATE SET value=$value", ("$key", key), ("$value", value)).ExecuteNonQuery());

    public List<string> Words() => Ask(db =>
    {
        var list = new List<string>();
        using var r = Command(db, "SELECT word FROM words ORDER BY word COLLATE NOCASE").ExecuteReader();
        while (r.Read()) list.Add(r.GetString(0));
        return list;
    });

    public void AddWord(string word) => Do(db => Command(db, "INSERT OR IGNORE INTO words(word) VALUES($word)", ("$word", word)).ExecuteNonQuery());
    public void RemoveWord(string word) => Do(db => Command(db, "DELETE FROM words WHERE word=$word", ("$word", word)).ExecuteNonQuery());

    // ---- Copies -------------------------------------------------------------------------------------------------------

    /// <summary>Writes a whole copy of the notes, as one file, while the app goes on working.</summary>
    public static void CopyTo(string from, string to)
    {
        foreach (var part in new[] { "", "-journal", "-wal", "-shm" }) File.Delete(to + part); // also what one that was cut off left
        using (var source = Connect(from, readOnly: true))
        using (var target = Connect(to))
        {
            source.BackupDatabase(target);
            Run(target, "PRAGMA journal_mode=DELETE"); // one file, without others beside it
            if (!IsSound(target)) throw new InvalidDataException("The copy of the notes isn't sound.");
        }
    }

    /// <summary>Replaces every note and binder with those of another file, or adds the ones that are missing. Returns how many notes came in. The other file is a copy, and is changed.</summary>
    public int TakeFrom(string file, bool replace) => Ask(db =>
    {
        Command(db, "ATTACH DATABASE $file AS other", ("$file", file)).ExecuteNonQuery();
        try
        {
            using var t = db.BeginTransaction();
            int count;
            const string noteColumns = "id, profile, title, auto_title, doc, text, color, pinned, created, modified, tab, caret, scroll, archived, deleted, folder, list_order, sealed";
            const string folderColumns = "id, profile, name, list_order, folded, sealed";
            const string binderColumns = "id, name, color, position, active_note, lock";
            if (replace)
            {
                Run(db, $"""
                    DELETE FROM reminders; DELETE FROM sealed_images; DELETE FROM versions; DELETE FROM notes; DELETE FROM folders; DELETE FROM profiles;
                    INSERT INTO profiles({binderColumns}) SELECT {binderColumns} FROM other.profiles;
                    INSERT INTO folders({folderColumns}) SELECT {folderColumns} FROM other.folders;
                    INSERT INTO versions(note, taken, doc, text, sealed) SELECT note, taken, doc, text, sealed FROM other.versions ORDER BY id;
                    INSERT INTO sealed_images SELECT binder, id, data FROM other.sealed_images;
                    INSERT INTO reminders SELECT note, sticky, due FROM other.reminders;
                    INSERT OR REPLACE INTO settings(key, value) SELECT key, value FROM other.settings WHERE key='formats';
                    """);
                count = Command(db, $"INSERT INTO notes({noteColumns}) SELECT {noteColumns} FROM other.notes").ExecuteNonQuery();
            }
            else
            {
                // A binder that has a password only here, only there, or another one there, can't take the notes in: they come back in a binder of their own
                var apart = new List<string>();
                using (var r = Command(db, "SELECT o.id, o.lock, m.lock FROM other.profiles o JOIN main.profiles m ON m.id=o.id WHERE o.id IN (SELECT profile FROM other.notes WHERE id NOT IN (SELECT id FROM main.notes))").ExecuteReader())
                    while (r.Read()) if (BinderLock.Read(Text(r, 1))?.Id != BinderLock.Read(Text(r, 2))?.Id) apart.Add(r.GetString(0));
                foreach (var id in apart)
                {
                    (string, object?)[] names = [("$id", id), ("$new", Note.NewId())];
                    Command(db, $"INSERT INTO other.profiles({binderColumns}) SELECT $new, name || ' (from the backup)', color, (SELECT MAX(position) + 1 FROM main.profiles), active_note, lock FROM other.profiles WHERE id=$id", names).ExecuteNonQuery();
                    Command(db, "UPDATE other.notes SET profile=$new, folder=NULL, sealed=CASE WHEN sealed IS NULL THEN NULL ELSE $new END WHERE profile=$id", names).ExecuteNonQuery();
                    Command(db, "UPDATE other.versions SET sealed=$new WHERE sealed=$id", names).ExecuteNonQuery();
                    Command(db, "UPDATE other.sealed_images SET binder=$new WHERE binder=$id", names).ExecuteNonQuery();
                }
                Run(db, $"INSERT OR IGNORE INTO profiles({binderColumns}) SELECT {binderColumns} FROM other.profiles WHERE id IN (SELECT profile FROM other.notes WHERE id NOT IN (SELECT id FROM main.notes))");
                Run(db, $"INSERT OR IGNORE INTO folders({folderColumns}) SELECT {folderColumns} FROM other.folders WHERE profile IN (SELECT id FROM main.profiles) AND id IN (SELECT folder FROM other.notes WHERE id NOT IN (SELECT id FROM main.notes))");
                Run(db, "INSERT INTO versions(note, taken, doc, text, sealed) SELECT note, taken, doc, text, sealed FROM other.versions WHERE note NOT IN (SELECT id FROM main.notes) ORDER BY id");
                Run(db, "INSERT OR IGNORE INTO sealed_images SELECT binder, id, data FROM other.sealed_images WHERE binder IN (SELECT id FROM main.profiles)");
                Run(db, "INSERT OR IGNORE INTO reminders SELECT note, sticky, due FROM other.reminders WHERE note NOT IN (SELECT id FROM main.notes)");
                // They come back as closed notes, not as a pile of tabs
                count = Command(db, $"INSERT INTO notes({noteColumns}) SELECT {noteColumns.Replace("tab,", "NULL,")} FROM other.notes WHERE id NOT IN (SELECT id FROM main.notes)").ExecuteNonQuery();
            }
            Run(db, "INSERT OR IGNORE INTO images SELECT id, data FROM other.images; INSERT OR IGNORE INTO words SELECT word FROM other.words;");
            t.Commit();
            ReadLocks(db);
            using var known = Command(db, "SELECT id FROM images").ExecuteReader();
            lock (_lock) { while (known.Read()) _knownImages.Add(known.GetString(0)); if (replace) _waiting.Clear(); }
            return count;
        }
        finally { Run(db, "DETACH DATABASE other"); }
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------------

    private static SqliteCommand Command(SqliteConnection db, string sql, params (string Name, object? Value)[] values)
    {
        var c = db.CreateCommand();
        c.CommandText = sql;
        foreach (var (name, value) in values) c.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return c;
    }

    private static void Run(SqliteConnection db, string sql) => Command(db, sql).ExecuteNonQuery();

    private static string? Text(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    private static long Time(DateTime t) => new DateTimeOffset(t.ToUniversalTime()).ToUnixTimeMilliseconds();
    private static DateTime Time(long t) => DateTimeOffset.FromUnixTimeMilliseconds(t).UtcDateTime;
}
