using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Editing;
using ReadyNotes.Services;
using ReadyNotes.Views;
using static ReadyNotes.Tests.FolderTests;

namespace ReadyNotes.Tests;

/// <summary>Post-its on a note.</summary>
public class StickyTests
{
    private static NoteEditor Editor(TestApp app) => app.Window.Page!.Editor;
    private static StickyView View(TestApp app, StuckNote s) => app.Window.PostIts.ViewOf(s)!;
    private static T Named<T>(TestApp app, string name) where T : class => (T)app.Window.FindName(name);

    private static Note Open(TestApp app, string text, string? title = null)
    {
        var n = app.Work.NewNote(NoteDoc.FromText(text), title);
        app.Window.Show(n); Settle(app);
        return n;
    }

    private static string Lines(int count) => string.Join("\n", Enumerable.Range(1, count).Select(i => $"line {i} with some words"));

    private static void Settle(TestApp app) { Ui.Pump(); app.Window.UpdateLayout(); Ui.Pump(); }

    private static StuckNote Add(TestApp app, string text, Point? at = null)
    {
        var s = app.Window.AddSticky(at)!;
        View(app, s).Box.Text = text;
        Settle(app);
        return s;
    }

    private static void Press(Button b) { b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, b)); Ui.Pump(); }

    // How far below the words of a line the post-it starts, on the screen
    private static double Under(TestApp app, StuckNote s, string line)
    {
        var p = Editor(app).AllParagraphs().First(p => new TextRange(p.ContentStart, p.ContentEnd).Text == line);
        return View(app, s).Corner.Y - p.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetCharacterRect(LogicalDirection.Forward).Top;
    }

    private static void Near(double expected, double actual, double by = 1.6) => Assert.True(Math.Abs(expected - actual) <= by, $"{actual} instead of {expected}");

    // ---- What is kept ---------------------------------------------------------------------------------------------------

    [Fact]
    public void Post_its_are_kept_with_the_note()
    {
        var doc = NoteDoc.FromText("a\nb");
        Assert.DoesNotContain("<st", DocXml.Write(doc));
        doc.Stickies.Add(new Sticky { Text = "one\n  two & <three>\ttab\n\nlast \u0001", X = 300.25, Below = -4, Paragraph = 1, At = 1, Color = "Pink", Width = 300, Height = 120 });
        doc.Stickies.Add(new Sticky());
        var again = DocXml.Read(DocXml.Write(doc));
        Assert.Equal(doc.Stickies[0] with { Text = "one\n  two & <three>\ttab\n\nlast " }, again.Stickies[0]);
        Assert.Equal(doc.Stickies[1], again.Stickies[1]);
        Assert.Equal("a\nb", PlainText.Write(again));
        // Whatever a file says, they can be shown
        var odd = DocXml.Read("<note v=\"1\"><p><r>a</r></p><st id=\"x\" p=\"-3\" x=\"-9\" y=\"1e99\" w=\"5\" h=\"99999\" c=\"Plaid\">t</st><st id=\"x\"/><st p=\"q\">u</st></note>").Stickies;
        Assert.Equal(2, odd.Count);
        Assert.Equal((0, 0.0, 100_000.0, Sticky.LeastWidth, Sticky.Most, "Yellow"), (odd[0].Paragraph, odd[0].X, odd[0].Below, odd[0].Width, odd[0].Height, odd[0].Color));
        Assert.Equal((Sticky.UsualWidth, Sticky.UsualHeight), (odd[1].Width, odd[1].Height));
        Assert.True(odd[1].Id.Length > 0);
    }

    [Fact]
    public void What_is_on_them_goes_into_files_below_the_text() => Ui.Run(() =>
    {
        using var temp = new TempFolder();
        var doc = NoteDoc.FromText("echo hello");
        Assert.Same(doc, doc.WithStickiesBelow());
        doc.Stickies.Add(new Sticky { Text = "second", Paragraph = 0, Below = 50 });
        doc.Stickies.Add(new Sticky { Text = "first\nof two lines", Paragraph = 0, Below = 10 });
        doc.Stickies.Add(new Sticky { Text = " " });
        Assert.Equal("echo hello\n\n---\n\n**Post-its**\n\n> first  \n> of two lines\n\n> second", MarkdownWriter.Write(doc.WithStickiesBelow()));
        Assert.Equal("echo hello\nfirst\nof two lines\nsecond", PlainText.OfNote(doc));
        foreach (var ext in new[] { ".txt", ".md", ".html", ".rtf" })
        {
            Exporter.Save(doc, "t", temp["n" + ext], NoteLook.Default, new FakeImages());
            var text = File.ReadAllText(temp["n" + ext]);
            Assert.Contains("echo hello", text); Assert.Contains("second", text); Assert.Contains("of two lines", text);
        }
        // Not in a batch file, where they would be commands
        Exporter.Save(doc, "t", temp["n.bat"], NoteLook.Default, new FakeImages());
        Assert.Equal("echo hello", File.ReadAllText(temp["n.bat"]));
        Assert.False(Exporter.TakesStickies("n.ps1"));
        // Only a post-it, on an empty note
        var bare = NoteDoc.FromText(""); bare.Stickies.Add(new Sticky { Text = "x" });
        Assert.DoesNotContain("---", MarkdownWriter.Write(bare.WithStickiesBelow()));
        Assert.Equal("x", PlainText.TitleOf(PlainText.OfNote(bare)));
    });

    [Fact]
    public void They_are_saved_as_they_are_written_and_there_again_later() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var n = Open(app, Lines(30));
        Press(Named<Button>(app, "PostItButton")); // the button in the toolbar
        var s = Assert.Single(Editor(app).Stickies);
        var box = View(app, s).Box;
        Assert.True(box.IsKeyboardFocusWithin || !app.Window.IsActive, "it can't be written on at once");
        box.Text = "remember the milk"; Ui.Pump();
        Assert.True(app.Window.SaveEverything());
        Assert.Equal("remember the milk", Assert.Single(DocXml.Read(app.Store.LoadDoc(n.Id)).Stickies).Text);
        Assert.Contains("remember the milk", n.Text);
        Assert.Equal("line 1 with some words", n.Title);
        // Put beside line 12, in another color and size
        var e = Editor(app);
        e.Stick(s, new Point(300, 240)); e.SetColor(s, "Green"); e.SetSize(s, new Size(260, 140)); Settle(app);
        var (corner, width, height) = (View(app, s).Corner, View(app, s).Width, View(app, s).Height);
        Near(300, corner.X); Near(240, corner.Y); Assert.Equal((260, 140), (width, height));
        // Another tab and back
        Open(app, "other"); Assert.Empty(app.Window.PostIts.Views);
        app.Window.Show(n); Settle(app);
        Assert.Equal(corner, View(app, Assert.Single(Editor(app).Stickies)).Corner);
        // A restart
        app.Window.SaveEverything();
        using var again = new NoteStore(AppPaths.Database);
        var page = new NotePage(new Workspace(again).Find(n.Id)!, again, NoteLook.Default);
        var kept = Assert.Single(page.Editor.Stickies);
        Assert.Equal(("remember the milk", "Green", 260, 140), (kept.Text, kept.Color, kept.Width, kept.Height));
        Assert.Equal(s.X, kept.X, 1); Assert.Equal(s.Below, kept.Below, 1);
        // A copy of the note has a copy of it
        app.Window.Show(app.Work.Duplicate(n)); Settle(app);
        Assert.Equal("remember the milk", Assert.Single(Editor(app).Stickies).Text);
        // With a new format for all notes it stays
        app.Work.SetFormat(app.Work.AppFormat with { Size = 14, Font = "Georgia" }, null); Settle(app);
        Assert.Equal("remember the milk", View(app, Assert.Single(Editor(app).Stickies)).Box.Text);
        Assert.Contains("Georgia", View(app, Editor(app).Stickies[0]).Box.FontFamily.Source);
    });

    [Fact]
    public void Moving_one_does_not_count_as_writing() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var n = Open(app, Lines(10));
        var s = Add(app, "x"); app.Window.SaveEverything();
        var before = n.Modified; Ui.Wait(30);
        Editor(app).Stick(s, new Point(100, 100)); Editor(app).SetColor(s, "Blue"); Settle(app); app.Window.SaveEverything();
        Assert.Equal(before, n.Modified);
        Assert.Equal("Blue", DocXml.Read(app.Store.LoadDoc(n.Id)).Stickies[0].Color);
        View(app, s).Box.Text = "xy"; Ui.Pump();
        Assert.True(n.Modified > before);
    });

    // ---- The button that adds it to the note ----------------------------------------------------------------------------

    [Fact]
    public void The_button_adds_it_to_the_top_of_the_note() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var n = Open(app, "Groceries\nbread");
        var other = Add(app, "stays", new Point(120, 200));
        var s = Add(app, "\ncall Bob\n\n  on Friday \n\n", new Point(400, 60));
        var corner = View(app, s).Corner;
        var stays = View(app, other).Corner;
        Press(View(app, s).TakeIn); Settle(app);
        Assert.Equal("call Bob\n\n  on Friday\n\nGroceries\nbread\nstays", n.Text); // with an empty line below it
        Assert.Equal([other], Editor(app).Stickies); Assert.Single(app.Window.PostIts.Views);
        Assert.Equal("Groceries", n.Title); // the tab keeps its name
        app.Window.SaveEverything();
        Assert.Equal("stays", Assert.Single(DocXml.Read(app.Store.LoadDoc(n.Id)).Stickies).Text);
        Assert.True(View(app, other).Corner.Y > stays.Y + 20, "it didn't go along with its words");

        // Undoing brings the post-it back, and what was done to the other one since stays
        View(app, other).Box.Text = "stays, changed";
        Editor(app).Undo(); Settle(app);
        Assert.Equal("Groceries\nbread", PlainText.Write(Editor(app).Read()));
        Assert.Equal([other, s], Editor(app).Stickies);
        Assert.Equal(corner, View(app, s).Corner); Assert.Equal(stays, View(app, other).Corner);
        Assert.Equal("\ncall Bob\n\n  on Friday \n\n", s.Text); Assert.Equal("stays, changed", other.Text);
        Assert.Equal("Groceries", n.Title); Assert.Null(n.CustomTitle);
        Editor(app).Redo(); Settle(app);
        Assert.Equal("call Bob\n\n  on Friday\n\nGroceries\nbread", PlainText.Write(Editor(app).Read()));
        Assert.Equal([other], Editor(app).Stickies); Assert.Equal("Groceries", n.Title);

        // Deleted from the text by hand it doesn't come back, nor when something else is undone then
        var e = Editor(app);
        foreach (var _ in Enumerable.Range(0, 3)) e.Selection.Select(e.Document.ContentStart, e.AllParagraphs().ElementAt(4).ContentStart);
        e.Selection.Text = ""; Settle(app);
        e.CaretPosition = e.Document.ContentEnd; e.InsertText("!"); Settle(app);
        e.Undo(); Settle(app);
        Assert.Equal([other], e.Stickies);
        e.Undo(); Settle(app); Assert.Equal([other], e.Stickies); // the text is there again
        Assert.StartsWith("call Bob", PlainText.Write(e.Read()));
        e.Undo(); Settle(app); Assert.Equal([other, s], e.Stickies);
        Assert.Equal("Groceries\nbread", PlainText.Write(e.Read()));
    });

    [Fact]
    public void Adding_it_works_on_any_note() => Ui.Run(() =>
    {
        using var app = new TestApp();
        // An empty one: nothing but the words, and the note goes by them
        app.Window.Do("new"); Settle(app);
        var n = app.Window.Page!.Note;
        Press(View(app, Add(app, "first words\nmore")).TakeIn); Settle(app);
        Assert.Equal("first words\nmore", n.Text); Assert.Equal("first words", n.Title); Assert.Null(n.CustomTitle);
        Editor(app).Undo(); Settle(app); Assert.Equal("first words\nmore", Assert.Single(Editor(app).Stickies).Text);
        // One with a name keeps it, and undoing leaves it alone
        n = Open(app, "text", "My name");
        Press(View(app, Add(app, "w")).TakeIn); Assert.Equal("My name", n.CustomTitle);
        Editor(app).Undo(); Settle(app); Assert.Equal("My name", n.CustomTitle);
        // Nothing on it: it only goes
        n = Open(app, "text");
        var blank = Add(app, "  \n ");
        Press(View(app, blank).TakeIn);
        Assert.Empty(Editor(app).Stickies); Assert.Equal("text", n.Text); Assert.False(Editor(app).CanUndo);
        // A note that starts with a table, and one with a heading
        foreach (var md in new[] { "| A | B |\n| --- | --- |\n| 1 | 2 |", "# Head\n\n- item" })
        {
            app.Window.Show(app.Work.NewNote(MarkdownParser.Parse(md))); Settle(app);
            var before = MarkdownWriter.Write(Editor(app).Read());
            Press(View(app, Add(app, "on top")).TakeIn); Settle(app);
            Assert.StartsWith("on top\n\n", MarkdownWriter.Write(Editor(app).Read())); Assert.EndsWith(before, MarkdownWriter.Write(Editor(app).Read()));
            Assert.Equal(ParaKind.Text, ((Para)Editor(app).Read().Blocks[0]).Kind);
            Editor(app).Undo(); Settle(app);
            Assert.Equal(before, MarkdownWriter.Write(Editor(app).Read())); Assert.Single(Editor(app).Stickies);
        }
        // One that starts with an empty line gets no second one
        n = Open(app, "\ntext");
        Press(View(app, Add(app, "a")).TakeIn); Assert.Equal("a\n\ntext", n.Text);
        // Several, one after the other, and all of them undone
        n = Open(app, "text");
        foreach (var word in new[] { "a", "b", "c" }) Press(View(app, Add(app, word)).TakeIn);
        Assert.Equal("c\n\nb\n\na\n\ntext", n.Text);
        for (int i = 0; i < 3; i++) Editor(app).Undo();
        Settle(app);
        Assert.Equal(["a", "b", "c"], Editor(app).Stickies.Select(s => s.Text).Order()); Assert.Equal("text", PlainText.Write(Editor(app).Read()));
    });

    [Fact]
    public void Further_down_what_is_seen_stays_in_place() => Ui.Run(() =>
    {
        using var app = new TestApp();
        Open(app, Lines(200));
        var e = Editor(app);
        e.ScrollToVerticalOffset(1500); Settle(app);
        var s = Add(app, "one\ntwo\nthree\nfour");
        var seen = e.GetPositionFromPoint(new Point(100, 300), true);
        double top = seen.GetCharacterRect(LogicalDirection.Forward).Top;
        Press(View(app, s).TakeIn); Settle(app);
        Near(top, seen.GetCharacterRect(LogicalDirection.Forward).Top);
        Assert.True(e.VerticalOffset > 1550);
        Assert.StartsWith("one\ntwo\nthree\nfour\n\nline 1 ", app.Window.Page!.Note.Text);
    });

    // ---- Where they stick -----------------------------------------------------------------------------------------------

    [Fact]
    public void One_stays_with_its_words() => Ui.Run(() =>
    {
        using var app = new TestApp();
        Open(app, Lines(60));
        var e = Editor(app);
        var s = Add(app, "here", new Point(260, 220));
        const string line = "line 9 with some words";
        double under = Under(app, s, line);
        Assert.InRange(under, -60, 60);
        double y = View(app, s).Corner.Y;
        // Text above it, scrolling, the zoom, line numbers and page breaks
        e.CaretPosition = e.Document.ContentStart; e.InsertText("new\nlines\nabove\n"); Settle(app);
        Near(under, Under(app, s, line)); Assert.True(View(app, s).Corner.Y > y + 40);
        e.ScrollToVerticalOffset(90); Settle(app); Near(under, Under(app, s, line));
        app.Work.Settings.Zoom = 1.4; app.Window.Do("zoomin"); Settle(app);
        Near(under * 1.5, Under(app, s, line)); Assert.Equal(1.5, ((System.Windows.Media.ScaleTransform)View(app, s).LayoutTransform).ScaleX);
        app.Window.Do("zoom0"); Settle(app); Near(under, Under(app, s, line));
        double x = View(app, s).Corner.X;
        app.Window.Do("linenumbers"); Settle(app); Near(under, Under(app, s, line)); Assert.True(View(app, s).Corner.X < x); app.Window.Do("linenumbers");
        app.Window.Do("pages"); Settle(app); Near(under, Under(app, s, line)); app.Window.Do("pages"); Settle(app);
        // All of the text deleted, and back
        app.Window.Page!.SaveNow();
        e.SelectAll(); e.Selection.Text = ""; Settle(app);
        Assert.Single(e.Stickies); Assert.InRange(View(app, s).Corner.Y, 0, 700);
        e.Undo(); Settle(app); Near(under, Under(app, s, line));
        // Moved after something was written, it isn't moved back by undoing that
        e.CaretPosition = e.Document.ContentStart; e.InsertText("again\n"); Settle(app);
        e.ScrollToVerticalOffset(0); Settle(app);
        e.Stick(s, new Point(300, 400)); Settle(app);
        const string other = "line 13 with some words";
        under = Under(app, s, other);
        e.Undo(); Settle(app); Near(under, Under(app, s, other));
    });

    [Fact]
    public void It_can_be_seen_in_a_smaller_window_too() => Ui.Run(() =>
    {
        using var app = new TestApp();
        Open(app, "a few\nwords");
        var s = Add(app, "corner", new Point(5000, 5000)); // as far as it goes
        var e = Editor(app);
        var (corner, view) = (View(app, s).Corner, e.View);
        Near(view.Right, corner.X + s.Width); Near(view.Bottom, corner.Y + s.Height);
        app.Window.Width = 760; app.Window.Height = 480; Settle(app);
        view = e.View;
        Near(view.Right, View(app, s).Corner.X + s.Width, 3); Near(view.Bottom, View(app, s).Corner.Y + s.Height, 3);
        app.Window.Width = 1180; app.Window.Height = 780; Settle(app);
        Near(corner.X, View(app, s).Corner.X); Near(corner.Y, View(app, s).Corner.Y);
        // New ones don't lie right on top of each other
        var more = Enumerable.Range(0, 4).Select(i => Add(app, $"{i}")).ToList();
        Assert.Equal(4, more.Select(m => View(app, m).Corner).Distinct().Count());
    });

    // ---- The mouse ------------------------------------------------------------------------------------------------------

    private static void To(TestApp app, TestMouse mouse, double x, double y)
    {
        var at = app.Window.PostIts.TranslatePoint(new Point(x, y), Named<ListBox>(app, "NoteList"));
        mouse.Move(at.X, at.Y);
    }

    private static void Drag(TestApp app, TestMouse mouse, Point from, Point to, bool drop = true)
    {
        To(app, mouse, from.X, from.Y); mouse.Down();
        for (int i = 1; i <= 6; i++) To(app, mouse, from.X + (to.X - from.X) * i / 6, from.Y + (to.Y - from.Y) * i / 6);
        if (drop) { mouse.Up(); Settle(app); }
    }

    [Fact]
    public void One_can_be_dragged_about() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var n = Open(app, Lines(100));
        var (a, b) = (Add(app, "lower one", new Point(200, 100)), Add(app, "upper one", new Point(500, 300)));
        var e = Editor(app); e.Focus(); Settle(app);
        using var mouse = new TestMouse(app.Window);
        var layer = app.Window.PostIts;
        // By its strip
        Drag(app, mouse, new Point(230, 110), new Point(330, 180), drop: false);
        Assert.True(layer.IsMoving);
        Near(300, View(app, a).Corner.X); Near(170, View(app, a).Corner.Y);
        mouse.Up(); Settle(app);
        Assert.False(layer.IsMoving); Assert.Null(Mouse.Captured);
        Near(300, View(app, a).Corner.X); Near(170, View(app, a).Corner.Y);
        Assert.Equal([b, a], e.Stickies); // it lies on top now
        Assert.Equal(1, Panel.GetZIndex(View(app, a)));
        // By its paper, where it isn't being written on
        Drag(app, mouse, new Point(400, 270), new Point(360, 300));
        Near(260, View(app, a).Corner.X); Near(200, View(app, a).Corner.Y);
        Assert.False(View(app, a).Box.IsKeyboardFocusWithin);
        app.Window.SaveEverything();
        Assert.Equal(["upper one", "lower one"], DocXml.Read(app.Store.LoadDoc(n.Id)).Stickies.Select(s => s.Text));
        // It can't leave what is seen of the note
        Drag(app, mouse, new Point(300, 210), new Point(-200, 160));
        Near(e.View.Left, View(app, a).Corner.X);
        // Esc puts it back
        var was = View(app, a).Corner;
        Drag(app, mouse, new Point(was.X + 30, was.Y + 10), new Point(500, 400), drop: false);
        Assert.True(View(app, a).Corner.X > 300);
        app.Window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(app.Window)!, 0, Key.Escape) { RoutedEvent = UIElement.PreviewKeyDownEvent });
        mouse.Up(); Settle(app);
        Assert.Equal(was, View(app, a).Corner);
        // Larger, by its corner
        Drag(app, mouse, new Point(was.X + a.Width - 5, was.Y + a.Height - 5), new Point(was.X + a.Width + 65, was.Y + a.Height + 35));
        Near(Sticky.UsualWidth + 70, a.Width); Near(Sticky.UsualHeight + 40, a.Height); Assert.Equal(was, View(app, a).Corner);
        Drag(app, mouse, new Point(was.X + a.Width - 5, was.Y + a.Height - 5), new Point(was.X, was.Y));
        Assert.Equal((Sticky.LeastWidth, Sticky.LeastHeight), (a.Width, a.Height));
        // Held at the lower edge the note scrolls, and it is left further down
        Assert.Equal(0, e.VerticalOffset);
        Drag(app, mouse, new Point(was.X + 30, was.Y + 10), new Point(300, e.View.Bottom - 6), drop: false);
        TestMouse.Wait(500);
        double down = e.VerticalOffset;
        Assert.True(down > 60, $"scrolled {down}");
        if (Mouse.Captured != null) mouse.Up();
        Settle(app);
        Assert.True(View(app, a).Corner.Y > 300); Assert.InRange(app.Window.Page!.Editor.Read().Stickies[^1].Paragraph, 15, 60);
    });

    [Fact]
    public void A_click_starts_writing_and_the_buttons_can_be_clicked() => Ui.Run(() =>
    {
        using var app = new TestApp();
        Open(app, "some text\nbelow");
        var s = Add(app, "abc def", new Point(300, 200));
        var e = Editor(app); e.Focus(); Settle(app);
        var view = View(app, s);
        using var mouse = new TestMouse(app.Window);
        Point In(FrameworkElement what, double x, double y) => what.TranslatePoint(new Point(x, y), app.Window.PostIts);
        void Click(Point at) { To(app, mouse, at.X, at.Y); mouse.Down(); mouse.Up(); Settle(app); }
        var r = view.Box.GetRectFromCharacterIndex(4);
        Click(In(view.Box, r.X + 1, r.Y + 8));
        Assert.Equal(4, view.Box.CaretIndex);
        Assert.Same(view, app.Window.PostIts.Focused);
        // While it is written on, the toolbar for the note's text rests, and undo is its own
        Assert.False(Named<ToggleButton>(app, "BoldButton").IsEnabled); Assert.Same(view.Box, Named<Button>(app, "UndoButton").CommandTarget);
        Click(In(view.Box, 60, 90)); Assert.Equal(7, view.Box.CaretIndex);
        // Beside it the mouse reaches the note
        Assert.Null(app.Window.PostIts.InputHitTest(new Point(100, 100)));
        e.Focus(); Settle(app);
        Assert.True(Named<ToggleButton>(app, "BoldButton").IsEnabled); Assert.Same(e, Named<Button>(app, "UndoButton").CommandTarget);
        // The two buttons
        Click(In(view.More, 13, 10));
        var menu = OpenMenu(app)!;
        Assert.Contains(menu.Items.OfType<MenuItem>(), m => m.Header as string == "Color");
        menu.IsOpen = false; Settle(app);
        Click(In(view.TakeIn, 13, 10));
        Assert.Empty(e.Stickies);
        Assert.Equal("abc def\n\nsome text\nbelow", app.Window.Page!.Note.Text);
    });

    private static ContextMenu? OpenMenu(TestApp app) =>
        PresentationSource.CurrentSources.OfType<System.Windows.Interop.HwndSource>().Select(s => s.RootVisual).OfType<FrameworkElement>().SelectMany(Inside).OfType<ContextMenu>().FirstOrDefault(m => m.IsOpen);

    private static IEnumerable<DependencyObject> Inside(DependencyObject e)
    {
        yield return e;
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(e); i++) foreach (var c in Inside(System.Windows.Media.VisualTreeHelper.GetChild(e, i))) yield return c;
    }

    // ---- The rest of the app --------------------------------------------------------------------------------------------

    [Fact]
    public void The_menu_colors_it_and_throws_it_away() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var n = Open(app, "text");
        var s = Add(app, "words");
        MenuItem Pick(string name, string? below = null)
        {
            Press(View(app, s).More);
            var menu = OpenMenu(app)!;
            var item = menu.Items.OfType<MenuItem>().First(m => (m.Header as string)!.StartsWith(name));
            if (below != null) item = item.Items.OfType<MenuItem>().First(m => m.Header as string == below);
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item)); menu.IsOpen = false; Settle(app);
            return item;
        }
        Pick("Color", "Purple");
        Assert.Equal("Purple", s.Color);
        Assert.Equal("Purple", Add(app, "next").Color); // new ones have the color that was picked last
        Assert.Equal("Purple", AppSettings.Parse(app.Work.Settings.ToJson()).StickyColor);
        var asked = new List<string>();
        app.Window.Sure = (_, text, _) => { asked.Add(text); return asked.Count > 1; };
        Pick("Throw away"); Assert.Equal(2, Editor(app).Stickies.Count);
        Pick("Throw away"); Assert.Equal(["next"], Editor(app).Stickies.Select(x => x.Text));
        Assert.Equal(2, asked.Count);
        Assert.Equal("text\nnext", n.Text);
        // An empty one goes without a question
        s = Add(app, ""); Pick("Throw away"); Assert.Equal(2, asked.Count); Assert.Single(Editor(app).Stickies);
    });

    [Fact]
    public void Keys_are_about_the_post_it_while_it_is_written_on() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var n = Open(app, "plain");
        var e = Editor(app); e.SelectAll();
        Assert.Equal("postit", MainWindow.Command(Key.F6, ModifierKeys.None));
        app.Window.Do("postit"); Settle(app);
        var s = Assert.Single(e.Stickies);
        var box = View(app, s).Box; box.Focus();
        Assert.Same(View(app, s), app.Window.PostIts.Focused);
        void Send(Key key) { app.Window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(app.Window)!, 0, key) { RoutedEvent = UIElement.PreviewKeyDownEvent }); Settle(app); }
        Send(Key.F5); // date and time
        Assert.Contains(DateTime.Now.Year.ToString()[2..], s.Text);
        Assert.Equal("plain", PlainText.Write(e.Read()));
        app.Window.Do("bold"); app.Window.Do("kind1"); // nothing in the note changes by what is meant for the post-it
        Assert.Equal("plain", MarkdownWriter.Write(e.Read()));
        box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(app.Window)!, 0, Key.Escape) { RoutedEvent = UIElement.PreviewKeyDownEvent }); Settle(app);
        Assert.Null(app.Window.PostIts.Focused);
        app.Window.Do("kind1"); Assert.Equal("# plain", MarkdownWriter.Write(e.Read()));
        Assert.Equal("plain\n" + s.Text, n.Text);
    });

    [Fact]
    public void Searching_finds_what_is_on_them() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var n = Open(app, "red apple\n" + Lines(80));
        var (a, b) = (Add(app, "a red car, a red bike", new Point(300, 100)), Add(app, "blue"));
        Open(app, "nothing");
        Named<TextBox>(app, "SearchBox").Text = "bike"; Ui.Pump();
        Assert.Equal(n, Assert.Single(Named<ListBox>(app, "NoteList").Items.OfType<NoteRow>()).Note);
        Named<TextBox>(app, "SearchBox").Text = "";
        app.Window.Show(n); Settle(app);
        (a, b) = (Editor(app).Stickies[0], Editor(app).Stickies[1]);
        var e = Editor(app); e.ScrollToVerticalOffset(900); Settle(app);
        app.Window.Do("replace");
        var count = Named<TextBlock>(app, "FindCount");
        Named<TextBox>(app, "FindBox").Text = "bike";
        Assert.Equal("1 of 1", count.Text); Assert.True(View(app, a).Found); Assert.False(View(app, b).Found);
        Settle(app); Assert.InRange(View(app, a).Corner.Y, 0, 500); // it was scrolled to
        Assert.Equal("bike", View(app, a).Box.SelectedText);
        Named<TextBox>(app, "FindBox").Text = "red";
        Assert.EndsWith("of 3", count.Text);
        e.CaretPosition = e.Document.ContentStart; app.Window.Do("findnext"); app.Window.Do("findnext");
        Named<TextBox>(app, "ReplaceBox").Text = "green";
        app.Window.Do("replaceone"); Ui.Pump();
        Assert.EndsWith("of 2", count.Text);
        app.Window.Do("replaceall"); Ui.Pump();
        Assert.StartsWith("green apple\n", n.Text); Assert.Equal("a green car, a green bike", a.Text); Assert.Contains("a green car, a green bike", n.Text);
        app.Window.Do("findclose"); Assert.False(View(app, a).Found);
    });

    [Fact]
    public void Older_versions_the_archive_and_the_bin_have_them() => Ui.Run(() =>
    {
        using var app = new TestApp();
        // A note with nothing but a post-it isn't an empty one
        app.Window.Do("new"); Settle(app);
        var n = app.Window.Page!.Note;
        Add(app, "only this"); Assert.False(app.Work.IsEmpty(n));
        app.Window.CloseTab(n); Assert.NotNull(app.Work.Find(n.Id));
        Assert.Equal("only this", n.Title);

        app.Window.Show(n); Settle(app);
        var page = app.Window.Page!;
        page.Editor.InsertText("body"); Settle(app); app.Window.SaveEverything();
        var old = DocXml.Read(app.Store.LoadDoc(n.Id));
        page.Editor.RemoveSticky(page.Editor.Stickies[0]); Add(app, "newer one"); Settle(app);
        page.Replace(old); Settle(app);
        Assert.Equal("only this", Assert.Single(page.Editor.Stickies).Text); Assert.Single(app.Window.PostIts.Views);
        page.Editor.Undo(); Settle(app); Assert.Equal("newer one", Assert.Single(page.Editor.Stickies).Text);
        page.Editor.Redo(); Settle(app); Assert.Equal("only this", Assert.Single(page.Editor.Stickies).Text);
        app.Window.SaveEverything();
        Assert.Contains(app.Store.Versions(n.Id), v => v.Text.Contains("newer one"));

        // Only to read
        app.Window.Show(app.Work.Tabs[0]); app.Work.Archive([n]); app.Window.Show(n); Settle(app);
        var s = Assert.Single(Editor(app).Stickies);
        var view = View(app, s);
        Assert.True(view.Box.IsReadOnly); Assert.Equal(Visibility.Visible, view.Visibility); Assert.False(view.TakeIn.IsVisible);
        Assert.Null(app.Window.AddSticky()); Assert.False(Editor(app).TakeIn(s));
        app.Window.Do("restoreshown"); Settle(app);
        Assert.True(View(app, Editor(app).Stickies[0]).TakeIn.IsVisible);

        // A backup brings them back
        var made = Backup.Make(AppPaths.Database, app.Temp["backups"], true, DateTime.Now);
        using (var zip = System.IO.Compression.ZipFile.OpenRead(Path.Combine(app.Temp["backups"], Path.GetFileName(made.File!))))
        using (var text = new StreamReader(zip.Entries.First(x => x.FullName.EndsWith(".md") && x.FullName.Contains("body")).Open()))
            Assert.Contains("> only this", text.ReadToEnd());
        Editor(app).RemoveSticky(Editor(app).Stickies[0]); Ui.Pump(); app.Window.SaveEverything();
        using (var inside = Backup.Look(Path.Combine(app.Temp["backups"], Path.GetFileName(made.File!)), app.Work.Notes.Select(x => x.Id).ToHashSet())) app.Window.RestoreFrom(inside, true);
        app.Window.Show(app.Work.Find(n.Id)); Settle(app);
        Assert.Equal("only this", Assert.Single(Editor(app).Stickies).Text);
    });

    [Fact]
    public void They_do_not_slow_a_long_note_down() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var doc = NoteDoc.FromText(Lines(6000));
        doc.Stickies.Add(new Sticky { Text = "near the end", Paragraph = 5900, X = 200 });
        for (int i = 0; i < 6; i++) doc.Stickies.Add(new Sticky { Text = "x", Paragraph = i * 3, X = 300 });
        var clock = System.Diagnostics.Stopwatch.StartNew();
        app.Window.Show(app.Work.NewNote(doc)); Settle(app);
        double open = clock.Elapsed.TotalMilliseconds;
        var bare = NoteDoc.FromText(Lines(6000));
        clock.Restart(); var plain = app.Work.NewNote(bare); app.Window.Show(plain); Settle(app);
        double usual = clock.Elapsed.TotalMilliseconds;
        double Typing()
        {
            var e = Editor(app); e.CaretPosition = e.AllParagraphs().ElementAt(20).ContentEnd; Settle(app);
            // Until all of it is laid out, or that would be measured
            double height = -1;
            for (int i = 0, same = 0; i < 60 && same < 3; i++) { Ui.Wait(150); same = e.ExtentHeight == height ? same + 1 : 0; height = e.ExtentHeight; }
            var each = new List<double>();
            for (int i = 0; i < 15; i++) { clock.Restart(); e.InsertText("a"); app.Window.UpdateLayout(); each.Add(clock.Elapsed.TotalMilliseconds); Ui.Wait(20); }
            return each.Order().ElementAt(7);
        }
        double without = Typing();
        app.Window.Show(app.Work.Tabs[^2]); Settle(app);
        double with = Typing();
        Console.WriteLine($"opening {open:0} ms, without post-its {usual:0} ms; a key {with:0.0} ms, without {without:0.0} ms");
        Assert.True(with < without + 25, $"a key takes {with:0.0} ms instead of {without:0.0}");
        Assert.True(open < usual + 1500, $"opening takes {open:0} ms instead of {usual:0}");
    });
}
