using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Services;

namespace ReadyNotes.Tests;

public class StoreTests
{
    private static Note Add(NoteStore store, string binder, string text)
    {
        var n = new Note { Id = Note.NewId(), BinderId = binder, Modified = DateTime.UtcNow };
        store.SaveNote(n);
        Write(store, n, text);
        return n;
    }

    private static void Write(NoteStore store, Note n, string text)
    {
        n.Text = text;
        n.AutoTitle = PlainText.TitleOf(text);
        n.Modified = DateTime.UtcNow;
        store.SaveContent(n, DocXml.Write(NoteDoc.FromText(text)));
    }

    private static string Binder(NoteStore store) { store.SaveBinder(new Binder { Id = "p", Name = "Main" }); return "p"; }

    [Fact]
    public void What_was_saved_is_there_without_closing()
    {
        using var temp = new TempFolder();
        using var store = new NoteStore(temp["notes.db"]);
        var n = Add(store, Binder(store), "one");
        for (int i = 0; i < 500; i++) Write(store, n, "text " + i); // faster than any disk
        Assert.True(store.Flush());
        // Another reader sees it while the first one is still open: it is in the file, not only in this process
        using var other = new NoteStore(temp["notes.db"]);
        Assert.Equal("text 499", Assert.Single(other.LoadNotes()).Text);
        Assert.Contains("text 499", other.LoadDoc(n.Id));
    }

    [Fact]
    public void Versions_are_kept()
    {
        using var temp = new TempFolder();
        using var store = new NoteStore(temp["notes.db"]);
        var n = Add(store, Binder(store), "a long enough text that somebody would be sad to lose");
        store.Flush();
        Write(store, n, "a long enough text that somebody would be sad to lose, too");
        store.Flush();
        Assert.Empty(store.Versions(n.Id)); // a small change right after doesn't need one
        Write(store, n, "");
        store.Flush();
        Assert.EndsWith("too", Assert.Single(store.Versions(n.Id)).Text); // but deleting it all does
        Write(store, n, "new");
        store.Flush();
        n.Modified = DateTime.UtcNow.AddMinutes(6);
        n.Text = "newer";
        store.SaveContent(n, DocXml.Write(NoteDoc.FromText("newer")));
        store.Flush();
        Assert.Equal("new", store.Versions(n.Id)[0].Text); // and so do some minutes of writing
        store.Remove([n.Id]);
        Assert.Empty(store.Versions(n.Id));
        Assert.Empty(store.LoadNotes());
    }

    [Fact]
    public void Pictures_are_kept_once_and_dropped_when_unused()
    {
        using var temp = new TempFolder();
        string id, note;
        using (var store = new NoteStore(temp["notes.db"]))
        {
            id = store.Add(FakeImages.Dot);
            Assert.Equal(id, store.Add(FakeImages.Dot));
            store.DropUnusedImages(); // it was only just put in, and its note comes now
            var n = new Note { Id = note = Note.NewId(), BinderId = Binder(store) };
            store.SaveNote(n);
            store.SaveContent(n, $"<note v=\"1\"><p><img id=\"{id}\" /></p></note>");
        }
        using (var store = new NoteStore(temp["notes.db"]))
        {
            store.DropUnusedImages();
            Assert.Equal(FakeImages.Dot, store.Get(id));
            store.Remove([note]);
            store.DropUnusedImages();
            Assert.Null(store.Get(id));
            Assert.Equal(id, store.Add(FakeImages.Dot)); // and can come again
            Assert.Equal(FakeImages.Dot, store.Get(id));
        }
    }

    [Fact]
    public void A_damaged_file_is_set_aside_and_the_last_copy_used()
    {
        using var temp = new TempFolder();
        using (var store = new NoteStore(temp["notes.db"])) Add(store, Binder(store), "precious");
        Backup.KeepSafetyCopy(temp["notes.db"], temp["copies"], DateTime.Now);
        using (var f = File.OpenWrite(temp["notes.db"])) { f.Position = 0; f.Write(new byte[9000]); }
        using (var store = new NoteStore(temp["notes.db"], temp["copies"]))
        {
            Assert.NotNull(store.Recovery);
            Assert.Equal("precious", Assert.Single(store.LoadNotes()).Text);
        }
        Assert.Single(Directory.GetFiles(temp.Folder, "notes-damaged-*.db"));
        using (var again = new NoteStore(temp["notes.db"], temp["copies"])) Assert.Null(again.Recovery);
    }

    [Fact]
    public void Backup_can_be_made_looked_into_and_restored()
    {
        using var temp = new TempFolder();
        var now = new DateTime(2026, 12, 26, 20, 0, 0);
        using var store = new NoteStore(temp["notes.db"]);
        var a = Add(store, Binder(store), "first: note/with odd name\nbody");
        var b = Add(store, "p", "second");
        store.Flush();
        var state = Backup.Make(store.FilePath, temp["b"], true, now);
        Assert.Equal((2, temp["b/ReadyNotes-backup-2026-12-26-2000.zip"].Replace('/', '\\')), (state.Notes, state.File));
        using (var zip = System.IO.Compression.ZipFile.OpenRead(state.File!))
            Assert.Contains("Notes/Main/first- note-with odd name.md", zip.Entries.Select(e => e.FullName));
        Assert.EndsWith("-2000-2.zip", Backup.Make(store.FilePath, temp["b"], false, now).File);

        store.Remove([a.Id]);
        Write(store, b, "second, changed");
        store.Flush();
        using (var inside = Backup.Look(state.File!, new HashSet<string> { b.Id }))
        {
            Assert.Equal((2, 1), (inside.Notes, inside.Missing));
            Assert.Equal(1, store.TakeFrom(inside.Database, replace: false));
            Assert.Equal(["first: note/with odd name\nbody", "second, changed"], store.LoadNotes().Select(n => n.Text).Order());
            Assert.Equal(2, store.TakeFrom(inside.Database, replace: true));
            Assert.Equal(["first: note/with odd name\nbody", "second"], store.LoadNotes().Select(n => n.Text).Order());
        }
        File.WriteAllText(temp["no.zip"], "nonsense");
        Assert.Throws<InvalidDataException>(() => Backup.Look(temp["no.zip"], new HashSet<string>()));
        File.WriteAllText(temp["no.db"], "nonsense that is long enough to be read as the start of a file, surely");
        Assert.Throws<InvalidDataException>(() => Backup.Look(temp["no.db"], new HashSet<string>()));
    }

    [Fact]
    public void Only_the_newest_backups_stay_and_other_files_are_left_alone()
    {
        using var temp = new TempFolder();
        foreach (var name in new[] { "ReadyNotes-backup-2026-01-01-0900.zip", "ReadyNotes-backup-2026-01-02-0900.zip", "ReadyNotes-backup-2026-01-03-0900.zip", "ReadyNotes-backup-mine.zip", "other.zip" }) File.WriteAllText(temp[name], "");
        Assert.Equal(1, Backup.Prune(temp.Folder, 2));
        Assert.Equal(4, Directory.GetFiles(temp.Folder).Length);
        Assert.False(File.Exists(temp["ReadyNotes-backup-2026-01-01-0900.zip"]));
        Assert.Equal(0, Backup.Prune(temp.Folder, 0));
    }

    [Fact]
    public void The_backup_that_is_due_is_made_once()
    {
        using var temp = new TempFolder();
        using var store = new NoteStore(temp["notes.db"]);
        Add(store, Binder(store), "x");
        var s = new AppSettings { AutoBackup = true, BackupFolder = temp["b"], BackupMinute = 9 * 60, BackupSince = new DateTime(2026, 12, 25, 12, 0, 0) };
        store.SaveSetting("app", s.ToJson());
        store.Flush();
        Assert.Null(Backup.MakeIfDue(store.FilePath, new DateTime(2026, 12, 26, 8, 59, 0)));
        Assert.NotNull(Backup.MakeIfDue(store.FilePath, new DateTime(2026, 12, 26, 9, 0, 30)));
        Assert.Null(Backup.MakeIfDue(store.FilePath, new DateTime(2026, 12, 26, 9, 1, 0)));
        Assert.NotNull(Backup.MakeIfDue(store.FilePath, new DateTime(2026, 12, 28, 7, 0, 0))); // the PC was off on the 27th
        Assert.Equal(2, Backup.Made(temp["b"]).Count);

        // A folder that can't be written to is reported, and tried again later but not all the time
        File.WriteAllText(temp["file"], "");
        s.BackupFolder = temp["file"];
        store.SaveSetting("app", s.ToJson());
        store.Flush();
        var failed = Backup.MakeIfDue(store.FilePath, new DateTime(2026, 12, 28, 9, 0, 0));
        Assert.NotNull(failed!.Problem);
        Assert.NotNull(failed.Made);
        Assert.Null(Backup.MakeIfDue(store.FilePath, new DateTime(2026, 12, 28, 9, 5, 0)));
        Assert.NotNull(Backup.MakeIfDue(store.FilePath, new DateTime(2026, 12, 28, 9, 11, 0)));
    }

    [Fact]
    public void Schedule_follows_days_and_time()
    {
        var friday = new DateTime(2026, 12, 25, 10, 0, 0);
        int weekend = 1 << (int)DayOfWeek.Saturday | 1 << (int)DayOfWeek.Sunday;
        Assert.Equal(new DateTime(2026, 12, 26, 9, 0, 0), BackupSchedule.Next(friday, 540, weekend));
        Assert.Equal(new DateTime(2026, 12, 20, 9, 0, 0), BackupSchedule.LastDue(friday, 540, weekend));
        Assert.Equal(new DateTime(2026, 12, 25, 9, 0, 0), BackupSchedule.LastDue(friday, 540, 127));
        Assert.Null(BackupSchedule.Next(friday, 540, 0));
        Assert.Equal(friday.Date.AddDays(7).AddHours(10), BackupSchedule.Next(friday, 600, 1 << (int)DayOfWeek.Friday));
        var s = new AppSettings { AutoBackup = true, BackupMinute = 540, BackupSince = friday };
        Assert.False(BackupSchedule.IsDue(friday.AddMinutes(1), s, null)); // turned on after today's time: starts tomorrow
        Assert.True(BackupSchedule.IsDue(friday.AddDays(1), s, null));
        var xml = System.Xml.Linq.XDocument.Parse(BackupTask.Xml(new AppSettings { AutoBackup = true, BackupMinute = 545, BackupDays = weekend }, @"C:\A & B\x.exe", friday).Replace("encoding=\"UTF-16\"", ""));
        Assert.Contains("<Saturday", xml.ToString());
        Assert.DoesNotContain("<Friday", xml.ToString());
        Assert.Contains("T09:05:00", xml.ToString());
    }

    [Fact]
    public void Settings_survive_nonsense()
    {
        Assert.Equal(5, AppSettings.Parse(null).TabsPerRow);
        Assert.Equal(5, AppSettings.Parse("{ nonsense").TabsPerRow);
        var s = AppSettings.Parse("""{"TabsPerRow":99,"Zoom":0,"BackupMinute":-5,"Font":"","Unknown":1}""");
        Assert.Equal((20, 0.5, 0, "Segoe UI"), (s.TabsPerRow, s.Zoom, s.BackupMinute, s.Font));
        s.Theme = AppTheme.Dark;
        Assert.Equal(AppTheme.Dark, AppSettings.Parse(s.ToJson()).Theme);
    }

    [Fact]
    public void Log_masks_what_is_personal()
    {
        var text = LogPrivacy.Scrub($@"Could not find 'C:\Users\Anna\Taxes 2025\My diary.txt' for anna@example.com at 203.0.113.7 as {Environment.UserName} on {Environment.MachineName}");
        foreach (var secret in new[] { "Anna", "Taxes", "diary", "example.com", "203.0.113.7" }) Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(@"\b" + System.Text.RegularExpressions.Regex.Escape(Environment.MachineName) + @"\b", text);
        Assert.Contains("Ready Notes 1.0.0", LogPrivacy.Scrub("Started: Ready Notes 1.0.0"));
    }
}
