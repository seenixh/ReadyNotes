using System.Text;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Services;

namespace ReadyNotes.Tests;

/// <summary>Binders with a password: what the file has of them, and what the app does with them.</summary>
public class LockTests
{
    // With as much work as for real, the tests would mostly wait
    static LockTests() => BinderLock.UsualRounds = 1000;

    private static readonly byte[] Picture = [.. FakeImages.Dot, .. "a picture nobody else may see"u8];

    // Two binders: "Open" with a note, and "Private" with a folder, a picture, an older version and an archived note
    private static (Workspace Work, Binder Private, Note Note) Make(NoteStore store)
    {
        var work = new Workspace(store);
        work.DeleteForGood([.. work.Notes]);
        work.ChangeBinder(work.Binder, "Open", null);
        work.NewNote(NoteDoc.FromText("ordinary words for everyone"));
        var own = work.NewBinder("Private", null);
        var id = store.Add(Picture, own.Id);
        var doc = NoteDoc.FromText("diary of the zebra\nwith the marmalade plan");
        doc.Blocks.Add(new Para { Inlines = { new ImageInline { Id = id } } });
        var n = work.NewNote(doc, "Quicksilver title", binder: own);
        store.Flush();
        n.Text = "diary of the zebra\nwith the marmalade plan, and more";
        store.SaveContent(n, DocXml.Write(doc).Replace("marmalade plan", "marmalade plan, and more"), keepVersion: true);
        work.NewFolder("Rhubarb folder", [n], binder: own);
        work.Archive([work.NewNote(NoteDoc.FromText("put away walrus"), binder: own)]);
        Assert.True(store.Flush());
        return (work, own, n);
    }

    private static readonly string[] Secrets = ["zebra", "marmalade", "Quicksilver", "Rhubarb", "walrus", "a picture nobody"];

    // What of it can be read in the files on the disk, by anyone
    private static List<string> Readable(string folder)
    {
        var all = new StringBuilder();
        foreach (var file in Directory.GetFiles(folder, "notes.db*"))
        {
            using var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var r = new StreamReader(f, Encoding.Latin1);
            all.Append(r.ReadToEnd());
        }
        var text = all.ToString();
        return [.. Secrets.Where(s => text.Contains(s, StringComparison.Ordinal))];
    }

    [Fact]
    public void With_a_password_nothing_of_the_notes_can_be_read_in_the_file_and_all_of_it_with_the_password()
    {
        using var temp = new TempFolder();
        string own, note, before;
        List<string> versions;
        using (var store = new NoteStore(temp["notes.db"]))
        {
            var (work, b, n) = Make(store);
            Assert.Equal(Secrets, Readable(temp.Folder));
            (own, note, before) = (b.Id, n.Id, work.DocOf(n));
            versions = [.. store.Versions(note).Select(v => store.VersionDoc(v.Id))];
            Assert.Single(versions);

            work.SetPassword(b, "open sesame é");
            Assert.True(b is { HasPassword: true, IsLocked: false });
            Assert.Empty(Readable(temp.Folder));
            // As long as it is open it works like the others
            Assert.Equal(before, work.DocOf(n));
            Assert.Equal(Picture, store.Get(DocXml.Read(before).Images().First().Id));
            var more = work.NewNote(NoteDoc.FromText("another walrus"), "Quicksilver two", binder: b);
            work.Rename(more, "Quicksilver three");
            work.NewFolder("Rhubarb pie", [more], binder: b);
            store.Add([.. FakeImages.Dot, .. "a picture nobody saw"u8], b.Id);
            store.Flush();
            Assert.Empty(Readable(temp.Folder));

            Assert.True(work.Lock(b));
            Assert.Equal(["ordinary words for everyone"], work.Notes.Select(x => x.Text));
            Assert.Empty(work.FoldersIn(b));
            Assert.Throws<InvalidOperationException>(() => store.LoadDoc(note));
            Assert.Throws<InvalidOperationException>(() => store.SaveNote(n));
            Assert.Null(store.Get(DocXml.Read(before).Images().First().Id));
        }
        using (var store = new NoteStore(temp["notes.db"]))
        {
            var work = new Workspace(store);
            var b = work.Binders.Single(x => x.Id == own);
            Assert.True(b is { HasPassword: true, IsLocked: true, Name: "Private" });
            Assert.Null(work.Find(note));
            Assert.False(work.Unlock(b, "open sesame e"));
            Assert.False(work.Unlock(b, ""));
            Assert.True(b.IsLocked);
            Assert.True(work.Unlock(b, "open sesame e\u0301")); // the same letter, typed as two signs
            var n = work.Find(note)!;
            Assert.Equal(("Quicksilver title", "Rhubarb folder", "diary of the zebra\nwith the marmalade plan, and more"), (n.Title, work.FolderOf(n)!.Name, n.Text));
            Assert.Equal(before, work.DocOf(n));
            Assert.Equal(versions, store.Versions(note).Select(v => store.VersionDoc(v.Id)));
            Assert.Contains("zebra", store.Versions(note)[0].Text);
            Assert.Equal(Picture, store.Get(DocXml.Read(before).Images().First().Id));
            Assert.Equal(4, work.Notes.Count);
            store.Flush();
        }
        Assert.Empty(Readable(temp.Folder));
    }

    [Fact]
    public void A_picture_in_a_picture_space_is_locked_with_the_others()
    {
        using var temp = new TempFolder();
        using var store = new NoteStore(temp["notes.db"]);
        var (work, b, _) = Make(store);
        byte[] picture = [.. FakeImages.Dot, .. "a picture nobody in a space"u8];
        var id = store.Add(picture, b.Id);
        var n = work.NewNote(new NoteDoc([new SpaceBlock { Space = new Space { Items = [new() { Kind = SpaceKind.Picture, Id = id, Width = 20, Height = 20 }, new() { Kind = SpaceKind.Text, Width = 50, Height = 20, Size = 11, Text = "walrus on a picture" }] } }]), "Quicksilver space", binder: b);
        store.Flush();
        work.SetPassword(b, "one");
        store.DropUnusedImages();
        Assert.Empty(Readable(temp.Folder));
        Assert.Equal(picture, store.Get(id));
        work.Lock(b);
        Assert.Null(store.Get(id));
        Assert.True(work.Unlock(b, "one"));
        Assert.Equal(picture, store.Get(id));
        Assert.Contains("walrus on a picture", work.Find(n.Id)!.Text);
        // In another binder its picture comes along
        var open = work.Binders.First(x => x.Name == "Open");
        work.MoveTo([work.Find(n.Id)!], open);
        work.Lock(b);
        var there = DocXml.Read(work.DocOf(work.Find(n.Id)!)).Blocks.OfType<SpaceBlock>().Single().Space.Items[0].Id;
        Assert.Equal(picture, store.Get(there));
    }

    [Fact]
    public void A_password_can_be_changed_and_taken_off()
    {
        using var temp = new TempFolder();
        using var store = new NoteStore(temp["notes.db"]);
        var (work, b, n) = Make(store);
        var doc = work.DocOf(n);
        work.SetPassword(b, "one");
        work.SetPassword(b, "two");
        work.Lock(b);
        Assert.False(work.Unlock(b, "one"));
        Assert.True(work.Unlock(b, "two"));
        work.SetPassword(b, null);
        Assert.True(b is { HasPassword: false, IsLocked: false });
        Assert.Equal(doc, work.DocOf(work.Find(n.Id)!));
        Assert.Equal(Secrets, Readable(temp.Folder));
        using var other = new NoteStore(temp["notes.db"]);
        var again = new Workspace(other);
        Assert.Equal(3, again.Notes.Count);
        Assert.Equal(Picture, other.Get(DocXml.Read(doc).Images().First().Id));
        Assert.Equal("Rhubarb folder", again.FoldersIn(again.Binders.Single(x => x.Id == b.Id)).Single().Name);
    }

    [Fact]
    public void Notes_are_sealed_when_they_come_in_and_opened_when_they_leave()
    {
        using var temp = new TempFolder();
        using var store = new NoteStore(temp["notes.db"]);
        var (work, own, _) = Make(store);
        var closed = work.NewBinder("Closed", null);
        work.SetPassword(closed, "p");
        work.MoveTo([.. work.In(own)], closed);
        store.Flush();
        Assert.Equal(["Rhubarb"], Readable(temp.Folder)); // the folder didn't come along
        work.Lock(closed);
        Assert.Single(work.Notes);
        work.MoveTo([.. work.Notes], closed); // can't, as long as it is locked
        Assert.Single(work.Notes);
        work.Unlock(closed, "p");
        Assert.Equal(3, work.Notes.Count);
        var n = work.Notes.Single(x => x.CustomTitle != null);
        work.MoveTo([n], own);
        store.Flush();
        var doc = work.DocOf(n);
        work.Lock(closed);
        Assert.Equal(Picture, store.Get(DocXml.Read(doc).Images().First().Id)); // its picture left with it
        Assert.Contains("zebra", doc);
        Assert.Single(store.Versions(n.Id));

        // Words with a picture that are pasted from a sealed note bring that along too
        work.Unlock(closed, "p");
        work.MoveTo([n], closed);
        store.Flush();
        var paste = work.NewNote(DocXml.Read(doc), binder: own);
        store.Flush();
        work.Lock(closed);
        Assert.Equal(Picture, store.Get(DocXml.Read(work.DocOf(paste)).Images().First().Id));
    }

    [Fact]
    public void Backups_keep_them_sealed_and_bring_them_back()
    {
        using var temp = new TempFolder();
        using var store = new NoteStore(temp["notes.db"]);
        var (work, own, n) = Make(store);
        work.SetPassword(own, "p");
        var made = Backup.Make(store.FilePath, temp["b"], true, new DateTime(2026, 12, 29, 9, 0, 0));
        Assert.Equal(3, made.Notes);
        using (var zip = System.IO.Compression.ZipFile.OpenRead(made.File!))
        {
            Assert.Equal(["Notes/Open/ordinary words for everyone.md"], zip.Entries.Select(e => e.FullName).Where(x => x.StartsWith("Notes/")));
        }
        System.IO.Compression.ZipFile.ExtractToDirectory(made.File!, temp["out"]);
        Assert.Empty(Readable(temp["out"]));

        // Everything: it comes back locked, with the password it had
        work.Lock(own);
        using (var inside = Backup.Look(made.File!, new HashSet<string>())) store.TakeFrom(inside.Database, replace: true);
        work.Reload();
        own = work.Binders.Single(b => b.Name == "Private");
        Assert.True(own.IsLocked);
        Assert.True(work.Unlock(own, "p"));
        Assert.Equal("Quicksilver title", work.Find(n.Id)!.Title);

        // Only what is missing, into the binder that still has the same lock
        work.DeleteForGood([work.Find(n.Id)!]);
        work.SetPassword(own, "changed since");
        store.Flush();
        using (var inside = Backup.Look(made.File!, store.AllNotes().Keys.ToHashSet())) Assert.Equal((1, 1), (inside.Missing, store.TakeFrom(inside.Database, replace: false)));
        work.Reload();
        Assert.Equal(["Open", "Private"], work.Binders.Select(b => b.Name).Order());
        Assert.Equal("Quicksilver title", work.Find(n.Id)!.Title);

        // Without that lock they can't go in there: they come in a binder of their own, with the password of then
        work.DeleteForGood([work.Find(n.Id)!]);
        work.SetPassword(work.Binders.Single(b => b.Name == "Private"), null);
        store.Flush();
        using (var inside = Backup.Look(made.File!, store.AllNotes().Keys.ToHashSet())) Assert.Equal(1, store.TakeFrom(inside.Database, replace: false));
        work.Reload();
        var apart = work.Binders.Single(b => b.Name == "Private (from the backup)");
        Assert.True(apart.IsLocked);
        Assert.False(work.Unlock(apart, "changed since"));
        Assert.True(work.Unlock(apart, "p"));
        Assert.Equal(Picture, store.Get(DocXml.Read(work.DocOf(work.In(apart).Single())).Images().First().Id));
        Assert.Single(work.In(work.Binders.Single(b => b.Name == "Private")));
    }

    [Fact]
    public void Reminders_are_kept_and_say_nothing_about_a_locked_binder()
    {
        using var temp = new TempFolder();
        using var store = new NoteStore(temp["notes.db"]);
        var (work, own, n) = Make(store);
        var now = new DateTime(2027, 1, 5, 9, 0, 0, DateTimeKind.Local);
        work.Remind(n.Id, "", now);
        var binned = work.NewNote(ReadyNotes.Documents.NoteDoc.FromText("binned"), null);
        work.Remind(binned.Id, "", now.AddHours(-1));
        work.ToBin([binned]);
        Assert.DoesNotContain(work.Due(now.AddMinutes(-1)), d => d.Note == n);
        Assert.Equal(("Quicksilver title", "diary of the zebra\nwith the marmalade plan, and more"), (work.Due(now).Single().Title, work.Due(now).Single().Text));
        Assert.Equal(n.Id, Assert.Single(work.Reminders).NoteId); // that one was dropped
        work.SetPassword(own, "p");
        work.Lock(own);
        var due = Assert.Single(work.Due(now));
        Assert.Null(due.Note);
        Assert.DoesNotContain(Secrets, s => (due.Title + due.Text).Contains(s));
        store.Flush();
        Assert.Equal(now.ToUniversalTime(), Assert.Single(store.LoadReminders()).Due);
        work.Unlock(own, "p");
        work.ToBin([work.Find(n.Id)!]);
        Assert.Empty(work.Due(now));
        Assert.Empty(work.Reminders);
    }
}
