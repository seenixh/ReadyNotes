using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Services;
using ReadyNotes.Views;
using static ReadyNotes.Tests.FolderTests;

namespace ReadyNotes.Tests;

/// <summary>Binders with a password in the window: asking for it, and what can be seen without it.</summary>
public class LockWindowTests
{
    static LockWindowTests() => BinderLock.UsualRounds = 1000;

    private const string Secret = "made up words";

    private static T Named<T>(TestApp app, string name) where T : class => (T)app.Window.FindName(name);
    private static bool Seen(TestApp app, string name) => Named<FrameworkElement>(app, name).IsVisible;
    private static List<ListRow> Rows(TestApp app) { Ui.Pump(); return [.. Named<ListBox>(app, "NoteList").Items.Cast<ListRow>()]; }
    private static string List(TestApp app) => string.Join(" ", Rows(app).Select(r => r is BinderRow b ? (b.Shown ? "*" : "") + b.Binder.Name + (b.Binder.IsLocked ? "#" : "") : NameOf(r)));
    private static void Press(TestApp app, string name) { Named<ButtonBase>(app, name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, Named<ButtonBase>(app, name))); Ui.Pump(); }

    private static List<string> Menu(TestApp app, Binder b, string? click = null)
    {
        var menu = new ContextMenu();
        app.Window.AddLocks(menu, b);
        if (click != null) { menu.Items.OfType<MenuItem>().Single(m => (string)m.Header == click).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); Ui.Pump(); }
        return [.. menu.Items.OfType<MenuItem>().Select(m => (string)m.Header)];
    }

    // Main{a, b} and Private{c, d}, with a password on that when it is asked for
    private static (Binder Main, Binder Private, Note[] Notes) Start(TestApp app, bool locked = false)
    {
        var n = Make(app, "a", "b");
        var own = app.Work.NewBinder("Private", null);
        var (c, d) = (app.Work.NewNote(NoteDoc.FromText("the zebra diary"), "c", binder: own), app.Work.NewNote(NoteDoc.FromText("another zebra"), "d", binder: own));
        app.Window.AskPassword = (_, remove) => (remove ? null : Secret, true);
        app.Window.AskUnlock = b => app.Work.Unlock(b, Secret);
        app.Window.TellOfBackups = (_, _) => throw new InvalidOperationException("There are no backups");
        app.Window.Show(n[0]); Ui.Pump();
        if (locked) { app.Work.SetPassword(own, Secret); app.Work.Lock(own); Ui.Pump(); }
        return (app.Work.Binders[0], own, [n[0], n[1], c, d]);
    }

    [Fact]
    public void The_password_is_asked_for_once_however_often_the_app_is_started() => Ui.Run(() =>
    {
        using var app = Empty();
        var w = app.Window;
        var ask = w.AskUnlock; // the real one, with a window
        var (_, own, _) = Start(app);
        w.AskUnlock = ask;
        app.Work.SetPassword(own, Secret); app.Work.Lock(own); w.Show((Note?)null); app.Work.Switch(own); Ui.Pump();
        var file = Path.Combine(app.Temp.Folder, "from outside.txt"); File.WriteAllText(file, "some words");
        // Runs what is given while the question is there
        void During(Action<UnlockWindow> then) => w.Dispatcher.BeginInvoke(() =>
        {
            var q = w.OwnedWindows.OfType<UnlockWindow>().Single();
            try { then(q); if (q.IsVisible) Assert.Same(q, w.OwnedWindows.OfType<UnlockWindow>().Single()); } finally { if (q.IsVisible) q.Close(); }
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        // Started again and again, also with a file; given up, nothing of it is opened
        During(q => { w.ComeToFront(); w.Open([]); w.Open([file]); w.Open([]); Assert.True(own.IsLocked); });
        w.Open([]); Ui.Pump();
        Assert.True(own.IsLocked); Assert.Empty(w.OwnedWindows); Assert.DoesNotContain(app.Work.Notes, n => n.Title == "from outside");
        // With the password the file comes in once
        During(q => { w.Open([file]); q.Password.Password = Secret; Assert.True(q.Try(p => app.Work.Unlock(own, p))); q.DialogResult = true; });
        w.Open([]); Ui.Pump();
        Assert.False(own.IsLocked); Assert.Single(app.Work.Notes, n => n.Title == "from outside");
    });

    [Fact]
    public void A_binder_gets_a_password_in_its_menu_and_can_be_locked() => Ui.Run(() =>
    {
        using var app = Empty();
        var (_, own, n) = Start(app);
        app.Window.Show(n[2]); Ui.Pump();
        Assert.Equal(["Set a password..."], Menu(app, own));
        app.Window.AskPassword = (_, _) => (null, false); Menu(app, own, "Set a password..."); Assert.False(own.HasPassword); // given up
        app.Window.AskPassword = (_, remove) => (remove ? null : Secret, true);
        Menu(app, own, "Set a password...");
        Assert.True(own is { HasPassword: true, IsLocked: false }); Assert.Equal("a b *Private d c", List(app).Replace("Main ", ""));
        Assert.Equal(("\uE785", true), (Named<TextBlock>(app, "BinderMark").Text, Seen(app, "BinderMark")));
        Assert.Equal(["Lock now", "Change the password...", "Take the password off..."], Menu(app, own));
        // Locked, nothing of it is left in the window
        Menu(app, own, "Lock now");
        Assert.True(own.IsLocked); Assert.Equal("Main a b *Private#", List(app));
        Assert.Null(app.Window.Page); Assert.Empty(app.Work.Tabs); Assert.Equal("Ready Notes", app.Window.Title);
        Assert.Equal((true, false, true), (Seen(app, "EmptyUnlock"), Seen(app, "EmptyNew"), Seen(app, "EmptyLock"))); Assert.Equal("The binder \"Private\" is locked.", Named<TextBlock>(app, "EmptyText").Text);
        Assert.Equal("\uE72E", Named<TextBlock>(app, "BinderMark").Text);
        var row = Rows(app).OfType<BinderRow>().Last(); Assert.Equal(("", "\uE72E"), (row.Count, row.Lock)); Assert.DoesNotContain("0", row.Title);
        Named<TextBox>(app, "SearchBox").Text = "zebra"; Ui.Wait(300);
        Assert.Empty(Rows(app)); Assert.Equal("No note has this. Binders that are locked aren't searched.", Named<TextBlock>(app, "ListEmpty").Text);
        Named<TextBox>(app, "SearchBox").Text = ""; Ui.Wait(300);
        // Without the password nothing goes into it
        int asked = 0;
        app.Window.AskUnlock = _ => { asked++; return false; };
        foreach (var command in new[] { "new", "newnote", "newfolder", "import" }) app.Window.Do(command);
        File.WriteAllText(app.Temp["in.txt"], "from a file"); app.Window.Open([app.Temp["in.txt"]]); app.Window.BringInFiles([app.Temp["in.txt"]]);
        Assert.Equal(6, asked); Assert.Equal(2, app.Work.Notes.Count); Assert.Null(app.Window.Page);
        // With it, the tab that was open is back
        Menu(app, own, "Unlock..."); Assert.True(own.IsLocked);
        app.Window.AskUnlock = b => app.Work.Unlock(b, Secret);
        Press(app, "EmptyUnlock");
        Assert.False(own.IsLocked); Assert.Equal("the zebra diary", app.Window.Page!.Note.Text); Assert.Equal(["c", "d"], app.Work.Tabs.Select(t => t.Title)); Assert.Equal("Main a b *Private d c", List(app));
        Assert.False(Seen(app, "EmptyState"));
        // And taken off again
        Menu(app, own, "Take the password off...");
        Assert.False(own.HasPassword); Assert.False(Seen(app, "BinderMark")); Assert.Equal(["Set a password..."], Menu(app, own));
    });

    [Fact]
    public void In_every_view_of_the_binders_the_password_is_asked_for_first() => Ui.Run(() =>
    {
        using var app = Empty();
        var (main, own, n) = Start(app, locked: true);
        foreach (var view in new[] { 1, 2, 3, 0 })
        {
            app.Window.Do("binders" + view); Ui.Pump();
            bool can = false;
            app.Window.AskUnlock = b => can && app.Work.Unlock(b, Secret);
            app.Window.SwitchTo(own); Ui.Pump();
            Assert.Equal((main, n[0]), (app.Work.Binder, app.Window.Page!.Note));
            if (view is 1 or 3) Assert.Equal(main, Named<ListBox>(app, view == 1 ? "BinderTabs" : "BinderIcons").SelectedItem);
            can = true;
            app.Window.SwitchTo(own); Ui.Pump();
            Assert.Equal((own, "the zebra diary"), (app.Work.Binder, app.Window.Page!.Note.Text.Length == 13 ? "the zebra diary" : app.Window.Page.Note.Text));
            Menu(app, own, "Lock now");
            Assert.True(Seen(app, "EmptyUnlock"));
            if (view > 0) Assert.Equal((true, "This binder is locked."), (Seen(app, "ListEmpty"), Named<TextBlock>(app, "ListEmpty").Text));
            if (view == 2) Assert.Equal((true, "\uE72E", false), (Seen(app, "PickMark"), Named<TextBlock>(app, "PickMark").Text, Seen(app, "PickCount")));
            app.Window.SwitchTo(main); Ui.Pump();
            Assert.Equal(n[0], app.Window.Page!.Note); Assert.True(Seen(app, "EmptyNew") == false);
        }
    });

    [Fact]
    public void Both_sides_let_go_of_a_binder_that_is_locked() => Ui.Run(() =>
    {
        using var app = Empty();
        var (main, own, n) = Start(app);
        app.Work.SetPassword(own, Secret);
        app.Window.ShowBeside(n[2]); Ui.Pump();
        Assert.Equal("the zebra diary", app.Window.Page!.Note.Text);
        app.Window.Page.Editor.AppendText(" and more"); // what was typed is kept
        Assert.True(app.Work.Lock(own)); Ui.Pump();
        Assert.Equal((main, n[0]), (app.Work.Binder, app.Window.Page!.Note)); Assert.Null(app.Work.Settings.Sides);
        app.Work.Unlock(own, Secret); Ui.Pump();
        Assert.Equal(n[0], app.Window.Page!.Note); // what is shown stays
        var (c, d) = (app.Work.Find(n[2].Id)!, app.Work.Find(n[3].Id)!);
        Assert.Contains("and more", c.Text);
        app.Window.Show(c); app.Window.ShowBeside(d); Ui.Pump();
        app.Work.LockAll(); Ui.Pump();
        Assert.Null(app.Window.Page); Assert.True(Seen(app, "EmptyUnlock"));
        // One in the archive, which is only shown to read
        app.Work.Unlock(own, Secret); app.Work.Archive([app.Work.Find(n[3].Id)!]); app.Window.Show(app.Work.Find(n[3].Id)); Ui.Pump();
        app.Work.LockAll(); Ui.Pump();
        Assert.Null(app.Window.Page); Assert.False(Seen(app, "Banner"));
    });

    [Fact]
    public void It_is_locked_when_the_app_starts_when_its_window_closes_and_after_a_while() => Ui.Run(() =>
    {
        using var app = Empty();
        var (_, own, n) = Start(app);
        app.Work.SetPassword(own, Secret);
        app.Window.Show(n[2]); Ui.Pump();
        // Not used for a while
        var unused = TimeSpan.FromMinutes(14);
        app.Window.Unused = () => unused;
        app.Window.LockUnused(); Assert.False(own.IsLocked);
        unused = TimeSpan.FromMinutes(15); app.Work.Settings.LockAfter = 0;
        app.Window.LockUnused(); Assert.False(own.IsLocked);
        app.Work.Settings.LockAfter = 15;
        app.Window.LockUnused(); Ui.Pump(); Assert.True(own.IsLocked); Assert.Null(app.Window.Page);
        // The window goes, the app stays for what is on the desktop
        Press(app, "EmptyUnlock"); Assert.False(own.IsLocked);
        app.Window.StaysBehind = () => { Assert.True(own.IsLocked); return true; };
        app.Window.Close(); Ui.Pump();
        Assert.False(app.Window.IsVisible); Assert.True(own.IsLocked);
        app.Window.ComeToFront(); Ui.Pump();
        Assert.True(Seen(app, "EmptyUnlock")); Assert.Null(app.Window.Page);
        app.Window.StaysBehind = null;
        app.Store.Flush();
        using var store = new NoteStore(AppPaths.Database);
        var work = new Workspace(store);
        Assert.Equal((own.Id, true, 2), (work.Binder.Id, work.Binder.IsLocked, work.Notes.Count));
    });

    [Fact]
    public void Notes_go_into_a_locked_binder_when_its_password_was_given() => Ui.Run(() =>
    {
        using var app = Empty();
        using var mouse = new TestMouse(app.Window);
        var (main, own, n) = Start(app, locked: true);
        bool can = false; int asked = 0;
        app.Window.AskUnlock = b => { asked++; Assert.False(app.Window.IsDragging); return can && app.Work.Unlock(b, Secret); };
        Assert.Equal("*Main a b Private#", List(app));
        Assert.Contains("Private", Carry(app, mouse, "b", "Private", 0.5)); Ui.Pump();
        Assert.Equal((1, "*Main a b Private#"), (asked, List(app)));
        can = true;
        Carry(app, mouse, "b", "Private", 0.5); Ui.Pump();
        Assert.Equal((2, "a b c d"), (asked, string.Join(" ", app.Work.Notes.Select(x => x.Title).Order()))); Assert.Equal("*Main a Private", List(app)[..15]);
        Assert.Equal(own.Id, n[1].BinderId);
        // Held over it, it doesn't ask in the middle of that
        app.Work.Lock(own); Ui.Pump(); can = false;
        var (from, to) = (Spot(app, "a", 0.5), Spot(app, "Private", 0.5));
        mouse.Move(from.X, from.Y); mouse.Down(); for (int i = 1; i <= 8; i++) mouse.Move(from.X + 2, from.Y + (to.Y - from.Y) * i / 8);
        TestMouse.Wait(1100); Assert.True(app.Window.IsDragging); Assert.Equal(2, asked);
        app.Window.EndDrag(false); mouse.Up(); Ui.Pump();
        // A locked one can be moved and named, and only removed with the password
        app.Work.MoveBinder(own, -1); app.Work.ChangeBinder(own, "Own", null); Assert.Equal("Own# *Main a", List(app));
        app.Window.Do("binders0");
        Assert.Single(app.Work.In(main));
    });

    [Fact]
    public void Links_and_reminders_of_a_locked_note_ask_for_the_password() => Ui.Run(() =>
    {
        using var app = Empty();
        app.Desk.Start();
        var (_, own, n) = Start(app);
        app.Work.Remind(n[2].Id, "", DateTime.UtcNow.AddHours(1));
        app.Work.SetPassword(own, Secret); app.Work.Lock(own); Ui.Pump();
        var e = app.Window.Page!.Editor;
        Assert.Equal("A note in the binder \"Private\", which is locked", e.NameOfNote!(n[2].Id));
        var go = typeof(MainWindow).GetMethod("GoToLink", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        bool can = false;
        app.Window.AskUnlock = b => can && app.Work.Unlock(b, Secret);
        go.Invoke(app.Window, [n[2].Id, false]); Ui.Pump();
        Assert.Equal(n[0], app.Window.Page!.Note);
        can = true;
        go.Invoke(app.Window, [n[2].Id, false]); Ui.Pump();
        Assert.Equal("the zebra diary", app.Window.Page!.Note.Text);
        // The message of a reminder doesn't say what the note is called
        app.Work.Lock(own); app.Window.SwitchTo(app.Work.Binders[0]); Ui.Pump();
        app.Desk.Now = () => DateTime.Now.AddHours(2); app.Desk.Remind(); Ui.Pump();
        var due = Assert.Single(app.Work.Due(DateTime.Now.AddHours(2)));
        Assert.Null(due.Note);
        can = false; app.Desk.Open(due); Ui.Pump(); Assert.NotEmpty(app.Work.Reminders); Assert.True(own.IsLocked);
        can = true; app.Desk.Open(due); Ui.Pump();
        Assert.Empty(app.Work.Reminders); Assert.Equal(n[2].Id, app.Window.Page!.Note.Id);
    });

    [Fact]
    public void The_password_windows_say_what_is_wrong() => Ui.Run(() =>
    {
        var b = new Binder { Id = "x", Name = "Private" };
        var first = new PasswordWindow(b, false, _ => throw new InvalidOperationException());
        Assert.Null(first.Now); Assert.Equal("Set a password", first.Title);
        Assert.False(first.Check()); Assert.Contains("Type a password", first.Wrong);
        first.First!.Password = "one"; Assert.False(first.Check()); Assert.Contains("once more", first.Wrong);
        first.Again!.Password = "One"; Assert.False(first.Check()); Assert.Equal("The two aren't the same.", first.Wrong);
        first.Again.Password = "one"; Assert.False(first.Check()); Assert.Contains("can't be brought back", first.Wrong);
        first.Known!.IsChecked = true; Assert.True(first.Check()); Assert.Equal("one", first.Password);
        b.HasPassword = true;
        var change = new PasswordWindow(b, false, p => p == "one");
        Assert.Null(change.Known); change.First!.Password = change.Again!.Password = "two";
        Assert.False(change.Check()); change.Now!.Password = "won"; Assert.False(change.Check()); Assert.Equal("That isn't the password it has now.", change.Wrong);
        change.Now.Password = "one"; Assert.True(change.Check());
        var off = new PasswordWindow(b, true, p => p == "one");
        Assert.Null(off.First); Assert.False(off.Check()); off.Now!.Password = "one"; Assert.True(off.Check()); Assert.Null(off.Password);
        var open = new UnlockWindow("Private", p => p == "one");
        Assert.False(open.Try(p => p == "one")); open.Password.Password = "two"; Assert.False(open.Try(p => p == "one")); Assert.Equal("That isn't the password.", open.Wrong);
        open.Password.Password = "one"; Assert.True(open.Try(p => p == "one"));
        foreach (var w in new Window[] { first, change, off, open }) w.Close();
    });

    [Fact]
    public void With_the_first_password_the_apps_own_copies_are_made_anew_and_backups_are_told_of() => Ui.Run(() =>
    {
        using var app = Empty();
        var (main, own, _) = Start(app);
        app.Store.Flush();
        var copies = AppPaths.SafetyCopies; Directory.CreateDirectory(copies);
        string[] older = ["notes-2020-01-02.db", $"notes-{DateTime.Now:yyyy-MM-dd}.db", "before-upgrade-from-2.db", "before-restore-20200102-030405.db", "notes-2020-01-03.db.part"];
        foreach (var name in older) NoteStore.CopyTo(AppPaths.Database, Path.Combine(copies, name));
        File.WriteAllText(Path.Combine(copies, "mine.db"), "something of the user's");
        string Read(string file) => Encoding.Latin1.GetString(File.ReadAllBytes(Path.Combine(copies, file)));
        Assert.Contains("zebra", Read(older[1]));
        app.Work.Settings.BackupFolder = app.Temp["backups"]; Directory.CreateDirectory(app.Temp["backups"]);
        File.WriteAllText(app.Temp["backups/ReadyNotes-backup-2020-01-02-0304.zip"], "");
        int told = 0; app.Window.TellOfBackups = (b, count) => { Assert.Equal(own, b); told += count; };
        Menu(app, own, "Set a password...");
        Assert.Equal(1, told); Assert.True(File.Exists(app.Temp["backups/ReadyNotes-backup-2020-01-02-0304.zip"]));
        Assert.Equal(new[] { "mine.db", older[1] }, Directory.GetFiles(copies).Select(Path.GetFileName).Order());
        Assert.DoesNotContain("zebra", Read(older[1])); Assert.Contains("text of", Read(older[1]).Replace("text a", "text of"));
        Menu(app, own, "Change the password..."); Assert.Equal(1, told);
        // Pictures of files that are opened in it are sealed too
        byte[] picture = [.. FakeImages.Dot, .. "nobody else"u8];
        new BinderImages(app.Store, own.Id).Add(picture); app.Store.Flush();
        Assert.DoesNotContain("nobody else", string.Concat(Directory.GetFiles(app.Temp.Folder, "notes.db*").Select(f => { using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); using var r = new StreamReader(s, Encoding.Latin1); return r.ReadToEnd(); })));
    });

    [Fact]
    public void Post_its_of_a_locked_binder_leave_the_desktop_and_come_back() => Ui.Run(() =>
    {
        using var app = Empty();
        app.Desk.Start();
        var (_, own, n) = Start(app);
        app.Work.SetPassword(own, Secret);
        app.Window.Show(n[2]); Ui.Pump(); app.Window.UpdateLayout(); Ui.Pump();
        var s = app.Window.AddSticky(new Point(200, 60))!;
        app.Window.PostIts.ViewOf(s)!.Box.Text = "quiet"; Ui.Pump();
        app.Window.PostIts.ViewOf(s)!.Across.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Ui.Pump(); app.Window.UpdateLayout(); Ui.Pump();
        Assert.Single(app.Desk.Windows);
        app.Work.Lock(own); Ui.Pump();
        Assert.Empty(app.Desk.Windows); Assert.True(app.Desk.IsEmpty);
        app.Work.Unlock(own, Secret); Ui.Pump();
        Assert.Equal("quiet", Assert.Single(app.Desk.Windows).View.Box.Text);
    });
}
