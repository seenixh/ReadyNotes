using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Editing;
using ReadyNotes.Services;
using ReadyNotes.Views;
using static ReadyNotes.Tests.FolderTests;

namespace ReadyNotes.Tests;

/// <summary>Post-its on the desktop.</summary>
public class DeskTests
{
    private static void Settle(TestApp app) { Ui.Pump(); app.Window.UpdateLayout(); Ui.Pump(); }
    private static void Press(Button b) { b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, b)); Ui.Pump(); }
    private static Point Away(double x = 0, double y = 0) => new(TestApp.AwayX + 1300 + x, TestApp.AwayY + y);

    private static (Note Note, StuckNote Sticky) Make(TestApp app, string text, string on)
    {
        var n = app.Work.NewNote(NoteDoc.FromText(text)); app.Window.Show(n); Settle(app);
        var s = app.Window.AddSticky(new Point(200, 60))!;
        app.Window.PostIts.ViewOf(s)!.Box.Text = on;
        Settle(app);
        return (n, s);
    }

    [Fact]
    public void A_post_it_goes_to_the_desktop_and_back() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Desk.Start();
        var (n, s) = Make(app, "text\nbelow", "words");
        var e = app.Window.Page!.Editor;
        var where = e.BoxOf(s)!.Value;
        Press(app.Window.PostIts.ViewOf(s)!.Across); Settle(app);
        var w = Assert.Single(app.Desk.Windows);
        Assert.True(w.IsVisible); Assert.False(w.ShowInTaskbar); Assert.Empty(app.Window.PostIts.Views); Assert.Null(app.Window.PostIts.ViewOf(s));
        Assert.Equal("words", w.View.Box.Text); Assert.Equal(new Size(s.Width, s.Height), new Size(w.View.ActualWidth, w.View.ActualHeight));
        // What is written on it is saved with the note, and found
        w.View.Box.Text = "words and more"; Settle(app); app.Work.SaveAll();
        Assert.Equal("text\nbelow\nwords and more", n.Text);
        app.Store.Flush();
        Assert.Contains("desk=", app.Work.DocOf(n)); Assert.Equal([n.Id], app.Store.NotesOnDesktop());
        // The note is closed, and the post-it stays and works
        app.Window.Show(app.Work.NewNote()); app.Work.CloseTab(n); Settle(app);
        Assert.Same(w, Assert.Single(app.Desk.Windows));
        w.View.Box.Text = "later"; Ui.Wait(400);
        Assert.Equal("text\nbelow\nlater", n.Text);
        // Back where it was
        app.Window.Show(n); Settle(app);
        Press(w.View.Across); Settle(app);
        Assert.Empty(app.Desk.Windows); Assert.False(w.IsVisible); Assert.True(app.Desk.IsEmpty);
        var back = app.Window.PostIts.Views.Single();
        Assert.Equal("later", back.Box.Text); Assert.Equal(where, app.Window.Page!.Editor.BoxOf(back.Note)!.Value);
        app.Work.SaveAll(); app.Store.Flush(); Assert.Empty(app.Store.NotesOnDesktop());
    });

    [Fact]
    public void They_are_there_again_the_next_time() => Ui.Run(() =>
    {
        using var temp = new TempFolder();
        AppPaths.Use(temp.Folder);
        string id;
        using (var store = new NoteStore(AppPaths.Database, AppPaths.SafetyCopies))
        {
            var work = new Workspace(store);
            var desk = new Desk(work) { AnyPlace = true, Ring = () => { } };
            desk.Start();
            var page = work.PageOf(work.NewNote(NoteDoc.FromText("text")));
            id = page.Note.Id;
            var s = page.Editor.AddSticky("Blue")!;
            page.Editor.Say(s, "on the desktop");
            var w = desk.Put(page, s, Away(40, 30))!;
            page.Editor.SetSize(s, new Size(300, 200));
            page.Editor.SetDesk(s, s.Desk!.Value with { OnTop = true });
            desk.Leave(); work.SaveAll();
            Assert.False(w.IsVisible);
        }
        using (var store = new NoteStore(AppPaths.Database, AppPaths.SafetyCopies))
        {
            var work = new Workspace(store);
            var desk = new Desk(work) { AnyPlace = true, Ring = () => { } };
            desk.Start(); Ui.Pump();
            var w = Assert.Single(desk.Windows);
            Assert.Equal((id, "on the desktop", "Blue", true), (w.Page.Note.Id, w.View.Box.Text, w.Sticky.Color, w.Topmost));
            Assert.Equal(new Point(Away(40, 30).X, Away(40, 30).Y), w.View.TranslatePoint(new Point(w.Left, w.Top), w));
            Assert.Equal(new Size(300, 200), new Size(w.View.ActualWidth, w.View.ActualHeight));
            // In the archive and the recycle bin a note has nothing on the desktop, out of them it does
            var n = work.Find(id)!;
            work.Archive([n]); Assert.Empty(desk.Windows);
            work.Restore([n]); Assert.Equal("on the desktop", Assert.Single(desk.Windows).View.Box.Text);
            work.ToBin([n]); Assert.Empty(desk.Windows);
            work.Restore([n]); Assert.Single(desk.Windows);
            // A copy of the note has the post-it on it, not twice on the desktop
            var copy = work.Duplicate(n); work.PageOf(copy);
            Assert.Single(desk.Windows); Assert.Null(work.PageOf(copy).Editor.Stickies.Single().Desk);
            work.ToBin([n]); work.DeleteForGood([n]); Assert.Empty(desk.Windows); Assert.True(desk.IsEmpty);
            desk.Leave();
        }
    });

    [Fact]
    public void From_the_desktop_into_the_note_and_undone() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Desk.Start();
        var (n, s) = Make(app, "first line", "words");
        var w = app.Desk.Put(app.Window.Page!, s, Away())!;
        Press(w.View.TakeIn); Settle(app);
        Assert.Empty(app.Desk.Windows);
        Assert.Equal(("words\n\nfirst line", "first line"), (n.Text, n.Title));
        app.Window.Page!.Editor.Undo(); Settle(app);
        Assert.Equal("words", Assert.Single(app.Desk.Windows).View.Box.Text); Assert.Equal("first line\nwords", n.Text);
        app.Window.Page.Editor.Redo(); Settle(app);
        Assert.Empty(app.Desk.Windows);
        app.Window.Page.Editor.Undo(); Settle(app);
        // Thrown away, after a question
        var asked = 0;
        w = app.Desk.Windows.Single();
        app.Desk.Sure = (_, _, _, _) => ++asked > 1;
        MenuItem Pick(string name) { var menu = app.Desk.MenuOf(w, w.Page, w.View, w.View.More, () => { }, () => app.Desk.ThrowAway(w.Page, w.Sticky, (a, b, c) => app.Desk.Sure(w, a, b, c))); var item = menu.Items.OfType<MenuItem>().First(m => ((string)m.Header).StartsWith(name)); item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item)); Settle(app); return item; }
        Pick("Keep it on top"); Assert.True(w.Topmost); Assert.True(w.Sticky.Desk!.Value.OnTop);
        Pick("Keep it on top"); Assert.False(w.Topmost);
        app.Window.Show(app.Work.NewNote()); Pick("Open its note"); Assert.Equal(n, app.Window.Page!.Note);
        Pick("Throw away"); Assert.Single(app.Desk.Windows);
        Pick("Throw away"); Assert.Empty(app.Desk.Windows); Assert.Equal("first line", n.Text);
    });

    [Fact]
    public void Dragged_out_of_the_window_it_comes_off() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Desk.Start();
        var (n, s) = Make(app, "text", "words");
        var view = app.Window.PostIts.ViewOf(s)!;
        using var mouse = new TestMouse(app.Window);
        var list = (ListBox)app.Window.FindName("NoteList");
        void To(Point at) { var p = app.Window.PostIts.TranslatePoint(at, list); mouse.Move(p.X, p.Y); }
        var grip = view.TranslatePoint(new Point(30, 8), app.Window.PostIts);
        To(grip); mouse.Down(); To(grip + new Vector(30, 30)); Assert.True(app.Window.PostIts.IsMoving);
        var right = app.Window.TranslatePoint(new Point(app.Window.ActualWidth, 300), app.Window.PostIts);
        To(right - new Vector(30, 0)); Assert.Empty(app.Desk.Windows);
        To(right + new Vector(40, 0)); mouse.Up(); Settle(app);
        var w = Assert.Single(app.Desk.Windows);
        Assert.False(app.Window.PostIts.IsMoving); Assert.Null(System.Windows.Input.Mouse.Captured);
        // The mouse holds it at the same spot
        var spot = app.Window.PointToScreen(new Point(app.Window.ActualWidth + 40, 300)); var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(w);
        Assert.InRange(w.Left + DeskWindow.Room + 30 - spot.X / dpi.DpiScaleX, -2, 2); Assert.InRange(w.Top + DeskWindow.Room + 8 - spot.Y / dpi.DpiScaleY, -2, 2);
    });

    [Fact]
    public void A_locked_binder_has_none_and_the_window_can_go() => Ui.Run(() =>
    {
        BinderLock.UsualRounds = 1000;
        using var app = new TestApp();
        app.Desk.Start();
        int changed = 0; app.Desk.Changed += () => changed++;
        var own = app.Work.NewBinder("Own", null); app.Work.Switch(own);
        var (n, s) = Make(app, "text", "secret");
        app.Desk.Put(app.Window.Page!, s, Away()); Settle(app);
        Assert.Equal(1, changed);
        // Closed, the window only hides while something is on the desktop
        app.Window.StaysBehind = () => !app.Desk.IsEmpty;
        app.Window.Close(); Assert.False(app.Window.IsVisible); Assert.Single(app.Desk.Windows);
        app.Desk.Windows.Single().View.Box.Text = "secret 2"; Ui.Wait(300);
        app.Window.ComeToFront(); Assert.True(app.Window.IsVisible);
        app.Window.Show(app.Work.NewNote()); Settle(app);
        app.Work.SetPassword(own, "p"); Assert.Single(app.Desk.Windows);
        Assert.True(app.Work.Lock(own)); Assert.Empty(app.Desk.Windows);
        Assert.True(app.Work.Unlock(own, "p")); Assert.Equal("secret 2", Assert.Single(app.Desk.Windows).View.Box.Text);
    });
}
