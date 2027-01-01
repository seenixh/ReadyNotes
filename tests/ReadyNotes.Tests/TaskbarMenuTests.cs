using System.Windows.Controls;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Services;
using static ReadyNotes.Tests.FolderTests;

namespace ReadyNotes.Tests;

/// <summary>The notes opened last, in the menu of the taskbar icon.</summary>
public class TaskbarMenuTests
{
    static TaskbarMenuTests() => BinderLock.UsualRounds = 1000;

    /// <summary>Windows' side of the menu: what stands there, and what the user took off it.</summary>
    private sealed class Bar
    {
        public List<TaskbarMenu.Entry> Lines = [];
        public List<string> TakenOff = [];
        public int Written;
        public bool Broken;
        public string Titles => string.Join(" ", Lines.Select(l => l.Title));

        public IReadOnlyList<string> Write(IReadOnlyList<TaskbarMenu.Entry> now)
        {
            Written++;
            if (Broken) throw new InvalidOperationException("Windows doesn't want to");
            var gone = TakenOff; TakenOff = [];
            Lines = [.. now.Where(l => !gone.Contains(l.Id))]; // as Windows does it: once, it is left out
            return gone;
        }
    }

    private static (TaskbarMenu Menu, Bar Bar) MenuOf(TestApp app) { var bar = new Bar(); var menu = new TaskbarMenu(app.Work, bar.Write); menu.Refresh(); return (menu, bar); }
    private static void Open(TestApp app, params Note[] notes) { foreach (var n in notes) { app.Window.Show(n); Ui.Pump(); } }

    [Fact]
    public void The_notes_opened_last_come_first() => Ui.Run(() =>
    {
        using var app = Empty();
        var n = Make(app, "a", "b", "c");
        Open(app, n[0], n[1], n[2]);
        var (menu, bar) = MenuOf(app);
        Assert.StartsWith("c b a", bar.Titles);
        Open(app, n[0]); menu.Refresh();
        Assert.StartsWith("a c b", bar.Titles);
        // Beside another note, and back on the side that is open already
        app.Window.ShowBeside(n[1]); Ui.Pump(); menu.Refresh();
        Assert.StartsWith("b a c", bar.Titles);
        app.Window.Show(n[0]); Ui.Pump(); menu.Refresh();
        Assert.StartsWith("a b c", bar.Titles);
        // Its name and where it is
        app.Work.Rename(n[1], "@work"); menu.Refresh();
        Assert.StartsWith("a @work c", bar.Titles.Replace("\u200B", ""));
        Assert.Equal(app.Work.Binder.Name, bar.Lines[0].About);
        // Nothing different: Windows is left alone
        int before = bar.Written; menu.Refresh(); Open(app, n[0]); menu.Refresh();
        Assert.Equal(before, bar.Written);
        // They are there again after a new start
        Assert.StartsWith("a", string.Join(" ", AppSettings.Parse(app.Store.Setting("app")).RecentNotes!.Select(id => app.Work.Find(id)!.Title)));
        // Never more than fit
        Open(app, [.. Enumerable.Range(1, 15).Select(i => app.Work.NewNote(NoteDoc.FromText("x"), "n" + i))]); menu.Refresh();
        Assert.Equal(TaskbarMenu.Most, bar.Lines.Count); Assert.Equal("n15", bar.Lines[0].Title);
        // Switched off
        app.Work.Settings.RecentInTaskbar = false; menu.Refresh();
        Assert.Empty(bar.Lines);
    });

    [Fact]
    public void Some_notes_are_never_in_it() => Ui.Run(() =>
    {
        using var app = Empty();
        var n = Make(app, "a", "b", "c", "d");
        var own = app.Work.NewBinder("Private", null);
        var secret = app.Work.NewNote(NoteDoc.FromText("zebra"), "secret", binder: own);
        var blank = app.Work.NewNote(new NoteDoc());
        Open(app, n[0], n[1], n[2], n[3], blank, secret);
        var (menu, bar) = MenuOf(app);
        Assert.StartsWith("secret d c b a", bar.Titles);
        Assert.DoesNotContain(bar.Lines, l => l.Id == blank.Id);
        // With a password on the binder it is gone, also while the binder is open
        app.Work.SetPassword(own, "made up words"); menu.Refresh();
        Assert.StartsWith("d c b a", bar.Titles);
        app.Window.Show(n[3]); app.Work.Lock(own); menu.Refresh(); Assert.StartsWith("d c b a", bar.Titles);
        app.Work.Unlock(own, "made up words"); menu.Refresh(); Assert.StartsWith("d c b a", bar.Titles);
        // Archived, deleted, and gone for good; one that is put back is there again
        app.Work.ToBin([n[2]]); app.Work.Archive([n[1]]); menu.Refresh(); Assert.StartsWith("d a", bar.Titles);
        app.Work.Restore([n[2]]); menu.Refresh(); Assert.StartsWith("d c a", bar.Titles);
        app.Work.DeleteForGood([n[0]]); menu.Refresh(); Assert.DoesNotContain(bar.Lines, l => l.Title == "a");
        // Looking at one in the bin doesn't bring it in
        app.Work.ToBin([n[2]]); Open(app, n[2]); menu.Refresh(); Assert.DoesNotContain(bar.Lines, l => l.Title == "c");
    });

    [Fact]
    public void What_the_user_takes_off_stays_off_until_it_is_opened_again() => Ui.Run(() =>
    {
        using var app = Empty();
        var n = Make(app, "a", "b", "c");
        Open(app, n[0], n[1], n[2]);
        var (menu, bar) = MenuOf(app);
        bar.TakenOff.Add(n[1].Id);
        app.Work.Rename(n[0], "A"); menu.Refresh();
        Assert.StartsWith("c A", bar.Titles);
        app.Work.Rename(n[0], "a"); menu.Refresh();
        Assert.DoesNotContain(bar.Lines, l => l.Id == n[1].Id);
        Open(app, n[1]); menu.Refresh();
        Assert.StartsWith("b c a", bar.Titles);
        // Taken off and opened again before Windows was asked
        bar.TakenOff.Add(n[0].Id);
        Open(app, n[0]); menu.Refresh();
        Assert.StartsWith("a b c", bar.Titles);
        // When Windows refuses, the app goes on, and tries again with the next change
        bar.Broken = true; Open(app, n[2]); menu.Refresh();
        int tries = bar.Written; menu.Refresh(); Assert.Equal(tries, bar.Written);
        bar.Broken = false; Open(app, n[1]); menu.Refresh();
        Assert.StartsWith("b c a", bar.Titles);
    });

    [Fact]
    public void A_click_in_the_menu_opens_the_note() => Ui.Run(() =>
    {
        using var app = Empty();
        var n = Make(app, "a", "b");
        var own = app.Work.NewBinder("Private", null);
        var secret = app.Work.NewNote(NoteDoc.FromText("zebra"), "secret", binder: own);
        Open(app, n[0]);
        string Shown() { Ui.Pump(); return app.Window.Title; }
        app.Window.OpenNote(n[1].Id); Assert.StartsWith("b", Shown());
        app.Window.OpenNote(secret.Id); Assert.StartsWith("secret", Shown());
        // One that was pinned before its binder got a password: it asks first
        app.Work.SetPassword(own, "made up words"); app.Window.Show(n[0]); app.Work.Lock(own); Ui.Pump();
        int asked = 0;
        app.Window.AskUnlock = _ => { asked++; return false; };
        app.Window.OpenNote(secret.Id); Assert.StartsWith("a", Shown()); Assert.Equal(1, asked);
        app.Window.AskUnlock = b => { asked++; return app.Work.Unlock(b, "made up words"); };
        app.Window.OpenNote(secret.Id); Assert.StartsWith("secret", Shown()); Assert.Equal(2, asked);
        // One that is pinned but gone, and an ID that never was one
        app.Window.Show(n[0]);
        app.Work.DeleteForGood([n[1]]);
        foreach (var id in new[] { n[1].Id, "nonsense", "" }) { app.Window.OpenNote(id); Assert.StartsWith("a", Shown()); }
        // One in the bin is shown as it is there
        app.Work.ToBin([secret]); app.Window.OpenNote(secret.Id); Assert.StartsWith("secret", Shown());
        Assert.Equal(NotePlace.Bin, secret.Place);
    });

    [Fact]
    public void The_icon_of_a_note_is_there_and_is_not_the_one_of_the_app()
    {
        byte[] Of(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, name));
        var page = Of(TaskbarMenu.NoteIcon);
        Assert.Equal([0, 0, 1, 0], page[..4]);
        var sizes = Enumerable.Range(0, page[4]).Select(i => (int)page[6 + 16 * i]).ToList();
        Assert.Empty(new[] { 16, 20, 24, 32 }.Except(sizes)); // what the menu takes at 100 to 200 %
        Assert.NotEqual(Of("quill.ico"), page);
    }

    [Fact]
    public void After_the_update_it_starts_with_the_notes_written_in_last() => Ui.Run(() =>
    {
        using var app = Empty();
        var n = Make(app, "a", "b", "c");
        app.Work.Settings.RecentNotes = null; // as an earlier version leaves it
        (n[0].Modified, n[1].Modified, n[2].Modified) = (DateTime.UtcNow.AddDays(1), DateTime.UtcNow.AddDays(-2), DateTime.UtcNow.AddDays(-1));
        var (_, bar) = MenuOf(app);
        Assert.StartsWith("a", bar.Titles);
        Assert.True(bar.Titles.IndexOf('c') < bar.Titles.IndexOf('b'));
        var s = AppSettings.Parse("""{"RecentNotes":["x","","x",null,"y"]}""");
        Assert.Equal(["x", "y"], s.RecentNotes!);
        Assert.Null(AppSettings.Parse("{}").RecentNotes);
        Assert.True(AppSettings.Parse("{}").RecentInTaskbar);
    });
}
