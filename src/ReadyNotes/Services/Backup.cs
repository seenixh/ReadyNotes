using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;

namespace ReadyNotes.Services;

/// <summary>What is known about the last backup.</summary>
public sealed record BackupState(DateTime? Made = null, string? File = null, int Notes = 0, DateTime? FailedAt = null, string? Problem = null)
{
    public const string Key = "backup";

    public static BackupState Parse(string? json)
    {
        try { return string.IsNullOrEmpty(json) ? new() : JsonSerializer.Deserialize<BackupState>(json) ?? new(); }
        catch (JsonException) { return new(); }
    }

    public string ToJson() => JsonSerializer.Serialize(this);
}

/// <summary>
/// Backups: one zip file with all notes in it, for the app to restore, and beside them each note as a file anyone can
/// read without the app.
/// </summary>
public static class Backup
{
    public const string Prefix = "ReadyNotes-backup-";
    private const string DatabaseEntry = "notes.db";

    public static string FileName(DateTime at) => $"{Prefix}{at.ToString("yyyy-MM-dd-HHmm", CultureInfo.InvariantCulture)}.zip";

    /// <summary>Makes a backup of the notes in this folder. It only gets its name when it is whole and was checked.</summary>
    public static BackupState Make(string database, string folder, bool readable, DateTime now)
    {
        Directory.CreateDirectory(folder);
        var work = Directory.CreateTempSubdirectory("ReadyNotes-").FullName;
        var file = Path.Combine(folder, FileName(now));
        for (int n = 2; File.Exists(file); n++) file = Path.Combine(folder, Path.GetFileNameWithoutExtension(FileName(now)) + $"-{n}.zip");
        var part = file + ".part";
        try
        {
            var copy = Path.Combine(work, DatabaseEntry);
            NoteStore.CopyTo(database, copy);
            using (var db = NoteStore.Connect(copy)) NoteStore.Prepare(db); // Windows can start this before the app itself has upgraded its file
            int count, closed;
            using (var zip = ZipFile.Open(part, ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(copy, DatabaseEntry);
                count = Readable(copy, readable ? zip : null, out closed);
                Write(zip, "About this backup.txt", $"""
                    Ready Notes backup, {now:yyyy-MM-dd HH:mm}: {count} notes.

                    To bring the notes back: in Ready Notes, choose File > Restore from a backup... and pick this zip file.
                    notes.db holds everything the app needs for that.
                    {(readable ? "The folder Notes has each note as a Markdown file, which any text editor opens." : "")}{(closed > 0 ? $"\nNotes in binders with a password: {closed}. They are in notes.db only, and can only be read in the app, with the password." : "")}
                    """);
            }
            using (var check = ZipFile.OpenRead(part))
                if (check.GetEntry(DatabaseEntry) is not { } entry || entry.Length != new FileInfo(copy).Length) throw new InvalidDataException("The backup file wasn't written completely.");
            File.Move(part, file);
            return new BackupState(now, file, count);
        }
        finally
        {
            try { File.Delete(part); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            try { Directory.Delete(work, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    // Each note as Markdown, in a folder for its binder. Returns how many notes there are.
    private static int Readable(string database, ZipArchive? zip, out int closed)
    {
        using var db = NoteStore.Connect(database, readOnly: true);
        using var c = db.CreateCommand();
        c.CommandText = "SELECT p.name, n.title, n.auto_title, n.doc, n.archived, n.modified, f.name, n.sealed FROM notes n JOIN profiles p ON p.id=n.profile LEFT JOIN folders f ON f.id=n.folder WHERE n.deleted IS NULL ORDER BY p.position, n.modified DESC";
        int count = 0;
        closed = 0;
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pictures = new HashSet<string>();
        var drawn = new HashSet<string>(); // these are in the backup already
        using (var r = c.ExecuteReader())
            while (r.Read())
            {
                count++;
                if (zip == null) continue;
                if (!r.IsDBNull(7)) { closed++; continue; } // with a password on its binder it is only in notes.db, sealed
                var title = r.IsDBNull(1) ? r.GetString(2) : r.GetString(1);
                var below = !r.IsDBNull(4) ? "Archive/" : r.IsDBNull(6) ? "" : Exporter.FileName(r.GetString(6)) + "/";
                var folder = $"Notes/{Exporter.FileName(r.GetString(0))}/{below}";
                var up = below.Length == 0 ? "../" : "../../";
                NoteDoc doc;
                try { doc = DocXml.Read(r.GetString(3)); }
                catch (System.Xml.XmlException e) { Log.Warn($"A note couldn't be written as Markdown ({e.GetType().Name}); it is in the backup's notes.db"); continue; }
                doc = Stamp.PicturesIntoSpaces(doc);
                // A picture space is one picture there, as it looks
                if (SpaceArt.HasSpaces(doc.Blocks))
                    try
                    {
                        (doc, var flat) = SpaceArt.Flatten(doc, new Kept(db));
                        foreach (var made in doc.Images().Select(i => i.Id).Distinct().Where(id => !drawn.Contains(id)))
                            if (flat.Get(made) is { } data) { drawn.Add(made); Picture(zip, made, data); }
                    }
                    catch (InvalidOperationException e) { Log.Warn("The picture spaces of a note couldn't be drawn for the backup; they are in its notes.db", e); }
                foreach (var picture in doc.Images()) pictures.Add(picture.Id);
                Write(zip, folder + Exporter.Unique(Exporter.FileName(title), name => used.Add(folder + name)) + ".md", MarkdownWriter.Write(doc.WithStickiesBelow(), id => $"{up}pictures/{id}.png", "\r\n") + "\r\n",
                    DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(5)).LocalDateTime);
            }
        foreach (var id in pictures.Except(drawn))
            if (new Kept(db).Get(id) is { } data) Picture(zip!, id, data);
        return count;
    }

    private static void Picture(ZipArchive zip, string id, byte[] data)
    {
        using var stream = zip.CreateEntry($"Notes/pictures/{id}.png", CompressionLevel.NoCompression).Open();
        stream.Write(data);
    }

    // The pictures of the notes file that is being backed up
    private sealed class Kept(SqliteConnection db) : INoteImages
    {
        public byte[]? Get(string id)
        {
            using var one = db.CreateCommand();
            one.CommandText = "SELECT data FROM images WHERE id=$id";
            one.Parameters.AddWithValue("$id", id);
            return one.ExecuteScalar() as byte[];
        }

        public string Add(byte[] data) => throw new NotSupportedException();
    }

    private static void Write(ZipArchive zip, string name, string text, DateTime? time = null)
    {
        var entry = zip.CreateEntry(name);
        if (time is { Year: >= 1980 and <= 2107 } t) entry.LastWriteTime = t;
        using var stream = entry.Open();
        stream.Write(new UTF8Encoding(true).GetPreamble());
        stream.Write(Encoding.UTF8.GetBytes(text));
    }

    /// <summary>Deletes the oldest backups the app made in this folder, beyond the number to keep.</summary>
    public static int Prune(string folder, int keep)
    {
        if (keep <= 0) return 0;
        int gone = 0;
        foreach (var old in Made(folder).Skip(keep))
            try { File.Delete(old); gone++; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Warn("An old backup couldn't be deleted", e); }
        return gone;
    }

    /// <summary>The backups in this folder, newest first.</summary>
    public static List<string> Made(string folder) =>
        !Directory.Exists(folder) ? [] : Directory.GetFiles(folder, Prefix + "*.zip")
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f), @"^ReadyNotes-backup-\d{4}-\d\d-\d\d-\d{4}(-\d+)?\.zip$"))
            .OrderByDescending(f => Path.GetFileNameWithoutExtension(f), StringComparer.Ordinal).ToList();

    /// <summary>
    /// Makes the backup that is due, if one is. The app does this while it is open and Windows' task scheduler starts it
    /// for this when it isn't; only one of them gets to it.
    /// </summary>
    public static BackupState? MakeIfDue(string database, DateTime now)
    {
        using var turn = new Mutex(false, "ReadyNotes-backup-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(database.ToUpperInvariant())))[..16]);
        try { if (!turn.WaitOne(0)) return null; }
        catch (AbandonedMutexException) { }
        try
        {
            AppSettings settings;
            BackupState state;
            using (var db = NoteStore.Connect(database))
            {
                settings = AppSettings.Parse(Setting(db, "app"));
                state = BackupState.Parse(Setting(db, BackupState.Key));
            }
            if (!BackupSchedule.IsDue(now, settings, state.Made)) return null;
            // A folder that can't be reached (a drive that isn't plugged in) is tried again every ten minutes
            if (state.FailedAt is { } failed && now - failed < TimeSpan.FromMinutes(10) && now >= failed) return null;
            return MakeNow(database, settings, now, state);
        }
        finally { turn.ReleaseMutex(); }
    }

    /// <summary>Makes a backup now, and notes how it went.</summary>
    public static BackupState MakeNow(string database, AppSettings settings, DateTime now, BackupState before)
    {
        BackupState state;
        try
        {
            state = Make(database, settings.BackupFolderOrUsual, settings.BackupReadable, now);
            int gone = Prune(settings.BackupFolderOrUsual, settings.BackupsKept);
            Log.Info($"Made a backup: {state.Notes} notes, {new FileInfo(state.File!).Length / 1024} KB{(gone > 0 ? $"; {gone} old ones deleted" : "")}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException or InvalidDataException or NotSupportedException or ArgumentException)
        {
            Log.Error("The backup couldn't be made", e);
            state = before with { FailedAt = now, Problem = e.Message };
        }
        using var db = NoteStore.Connect(database);
        using var c = db.CreateCommand();
        c.CommandText = "INSERT INTO settings(key, value) VALUES($key, $value) ON CONFLICT(key) DO UPDATE SET value=$value";
        c.Parameters.AddWithValue("$key", BackupState.Key);
        c.Parameters.AddWithValue("$value", state.ToJson());
        c.ExecuteNonQuery();
        return state;
    }

    private static string? Setting(SqliteConnection db, string key)
    {
        using var c = db.CreateCommand();
        c.CommandText = "SELECT value FROM settings WHERE key=$key";
        c.Parameters.AddWithValue("$key", key);
        return c.ExecuteScalar() as string;
    }

    // ---- Restoring --------------------------------------------------------------------------------------------------

    public sealed record Contents(string Database, string Folder, int Notes, int Missing, int Binders, DateTime? Newest) : IDisposable
    {
        public void Dispose() { try { Directory.Delete(Folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }

    /// <summary>Opens a backup (or a notes.db by itself) to see what is in it. Throws InvalidDataException when it isn't one.</summary>
    public static Contents Look(string file, IReadOnlySet<string> present)
    {
        var folder = Directory.CreateTempSubdirectory("ReadyNotes-").FullName;
        try
        {
            var copy = Path.Combine(folder, DatabaseEntry);
            if (Path.GetExtension(file).Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using var zip = ZipFile.OpenRead(file);
                (zip.GetEntry(DatabaseEntry) ?? throw new InvalidDataException("This isn't a backup of Ready Notes.")).ExtractToFile(copy);
            }
            else File.Copy(file, copy);
            using var db = NoteStore.Connect(copy);
            using var c = db.CreateCommand();
            c.CommandText = "PRAGMA user_version";
            var version = Convert.ToInt32(c.ExecuteScalar());
            if (version is 0) throw new InvalidDataException("This isn't a backup of Ready Notes.");
            if (version > NoteStore.SchemaVersion) throw new InvalidDataException("This backup was made by a newer version of Ready Notes. Update the app first.");
            if (!NoteStore.IsSound(db)) throw new InvalidDataException("This backup is damaged.");
            NoteStore.Prepare(db); // this is a copy, so one from an older version of the app can get what it doesn't have
            int notes = 0, missing = 0;
            DateTime? newest = null;
            c.CommandText = "SELECT id, modified FROM notes";
            using (var r = c.ExecuteReader())
                while (r.Read())
                {
                    notes++;
                    if (!present.Contains(r.GetString(0))) missing++;
                    var at = DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(1)).LocalDateTime;
                    if (newest == null || at > newest) newest = at;
                }
            c.CommandText = "SELECT COUNT(*) FROM profiles";
            return new Contents(copy, folder, notes, missing, Convert.ToInt32(c.ExecuteScalar()), newest);
        }
        catch (Exception e)
        {
            try { Directory.Delete(folder, true); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
            if (e is SqliteException) throw new InvalidDataException("This isn't a backup of Ready Notes.", e);
            throw;
        }
    }

    // ---- The app's own copies ---------------------------------------------------------------------------------------

    private static readonly Lock Copying = new(); // the one of the start and one that is asked for come after each other

    /// <summary>A copy of the notes beside them, once a day for a week: for when the file itself gets damaged.</summary>
    /// <returns>False when it couldn't be made.</returns>
    public static bool KeepSafetyCopy(string database, string folder, DateTime now, string? name = null)
    {
        try
        {
            using var _ = Copying.EnterScope();
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, name ?? $"notes-{now:yyyy-MM-dd}.db");
            if (File.Exists(file) && name == null) return true;
            NoteStore.CopyTo(database, file + ".part");
            File.Move(file + ".part", file, overwrite: true);
            foreach (var old in Directory.GetFiles(folder, "notes-????-??-??.db").OrderDescending().Skip(7)) File.Delete(old);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException or InvalidDataException) { Log.Warn("The safety copy couldn't be made", e); return false; }
    }

    /// <summary>
    /// Makes one new copy and deletes the older ones the app made itself: what they have can be read, and shouldn't be any more.
    /// Without a new one, the older ones stay.
    /// </summary>
    /// <returns>False when there are still older ones.</returns>
    public static bool RenewSafetyCopies(string database, string folder, DateTime now)
    {
        var name = $"notes-{now:yyyy-MM-dd}.db";
        if (!KeepSafetyCopy(database, folder, now, name)) return false;
        bool all = true;
        foreach (var old in new[] { "notes-????-??-??.db", "before-upgrade-from-*.db", "before-restore-*.db", "*.db.part*" }.SelectMany(p => Directory.GetFiles(folder, p)).Where(f => !Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase)))
            try { File.Delete(old); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Warn("An older safety copy couldn't be deleted", e); all = false; }
        Log.Info("The safety copies were made anew");
        return all;
    }
}
