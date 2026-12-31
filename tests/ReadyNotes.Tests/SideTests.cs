using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Editing;
using ReadyNotes.Services;
using ReadyNotes.Views;

namespace ReadyNotes.Tests;

/// <summary>Two notes side by side, the list of headings, and links between notes.</summary>
public class SideTests
{
    private static void Settle(TestApp app) { Ui.Pump(); app.Window.UpdateLayout(); Ui.Pump(); }

    private static Note Make(TestApp app, string markdown, string? title = null)
    {
        var n = app.Work.NewNote(MarkdownParser.Parse(markdown), title);
        app.Window.Show(n); Settle(app);
        return n;
    }

    private static T Named<T>(TestApp app, string name) where T : class => (T)app.Window.FindName(name);
    private static string[] Heads(TestApp app) => [.. app.Window.Sides.Select(s => s.Head)];
    private static string[] Notes(TestApp app) => [.. app.Window.Sides.Select(s => s.Page?.Note.Title ?? "nothing")];

    [Fact]
    public void Two_notes_stand_side_by_side() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var (a, b, c) = (Make(app, "alpha"), Make(app, "beta"), Make(app, "gamma"));
        var w = app.Window;
        w.Show(a); w.Show(b); Settle(app);
        Assert.Equal([""], Heads(app));
        w.Do("beside"); Settle(app);
        Assert.True(w.Two);
        Assert.Equal(["beta", "alpha"], Heads(app)); // the one before it comes beside it
        Assert.Same(a, w.Page!.Note); Assert.Same(a, Named<ListBox>(app, "TabList").SelectedItem);
        Assert.True(w.Sides[0].ActualWidth > 200 && Math.Abs(w.Sides[0].ActualWidth - w.Sides[1].ActualWidth) < 2, $"{w.Sides[0].ActualWidth} and {w.Sides[1].ActualWidth}");

        // What is written goes to the side that is written in, and everything around is about that one
        w.Page.Editor.CaretPosition = w.Page.Editor.Document.ContentEnd; w.Page.Editor.InsertText(" one"); Settle(app);
        w.WriteIn(w.Sides[0]); Settle(app);
        Assert.Same(b, w.Page!.Note); Assert.Same(b, Named<ListBox>(app, "TabList").SelectedItem); Assert.StartsWith("beta", w.Title);
        w.Page.Editor.CaretPosition = w.Page.Editor.Document.ContentEnd; w.Page.Editor.InsertText(" two"); Settle(app);
        Assert.Equal(("alpha one", "beta two"), (a.Text, b.Text));
        Assert.Equal(["beta two", "alpha one"], Heads(app));
        Assert.Same(w.Page.Editor, Named<Button>(app, "UndoButton").CommandTarget);

        // Another tab comes to the side that is written in; one that is on the other side is gone to there
        w.Show(c); Settle(app);
        Assert.Equal(["gamma", "alpha one"], Notes(app));
        w.Show(a); Settle(app);
        Assert.Equal(["gamma", "alpha one"], Notes(app)); Assert.Same(a, w.Page!.Note);

        // A post-it belongs to the note it is stuck on
        w.AddSticky()!.ToString(); Settle(app);
        Assert.Single(w.Sides[1].PostIts.Views); Assert.Empty(w.Sides[0].PostIts.Views);

        w.Do("beside"); Settle(app);
        Assert.False(w.Two); Assert.Same(a, w.Page!.Note); Assert.Equal([""], Heads(app));
        Assert.True(w.Side.ActualWidth > 700); Assert.Single(w.PostIts.Views);
        // And again: the one that stayed is on the left
        w.ShowBeside(b); Settle(app);
        Assert.Equal(["alpha one", "beta two"], Notes(app));
        Assert.Contains(app.Work.Tabs, t => t == c);
    });

    [Fact]
    public void A_side_closes_when_its_note_goes() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var (a, b, c) = (Make(app, "alpha"), Make(app, "beta"), Make(app, "gamma"));
        var w = app.Window;
        w.Sure = (_, _, _) => true;
        // The tab beside takes the place of a closed one, but never the one that is on the other side
        w.Show(a); w.ShowBeside(b); Settle(app);
        w.CloseTab(b); Settle(app);
        Assert.Equal(["alpha", "gamma"], Notes(app)); Assert.Same(c, w.Page!.Note);
        // The one on the other side: that side closes
        w.CloseTab(a); Settle(app);
        Assert.False(w.Two); Assert.Same(c, w.Page!.Note);
        // With nothing else left to show, too
        app.Work.OpenTab(a); w.ShowBeside(a); Settle(app);
        Assert.Equal(["gamma", "alpha"], Notes(app));
        w.CloseTab(a); foreach (var t in app.Work.Tabs.Where(t => t != c).ToList()) w.CloseTab(t);
        Settle(app);
        Assert.False(w.Two); Assert.Same(c, w.Page!.Note);
        // Deleted while it is read on the other side
        w.ShowBeside(b); w.WriteIn(w.Sides[0]); Settle(app);
        Assert.Same(c, w.Page!.Note);
        var row = Named<ListBox>(app, "NoteList"); row.SelectedItems.Clear(); row.SelectedItem = row.Items.OfType<NoteRow>().First(r => r.Note == b);
        row.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(row)!, 0, Key.Delete) { RoutedEvent = UIElement.PreviewKeyDownEvent }); Settle(app);
        Assert.Equal(NotePlace.Bin, b.Place); Assert.False(w.Two); Assert.Same(c, w.Page!.Note);
        // One note only, or none at all
        w.CloseTab(c); Settle(app);
        w.Do("beside"); Settle(app);
        Assert.False(w.Two); Assert.Null(w.Page);
    });

    [Fact]
    public void Notes_of_two_binders_stand_side_by_side() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var a = Make(app, "alpha");
        var other = app.Work.NewBinder("Other", null);
        var b = app.Work.NewNote(NoteDoc.FromText("beta"), binder: other);
        var w = app.Window;
        w.ShowBeside(b); Settle(app);
        Assert.Equal(["alpha", "beta"], Notes(app)); Assert.Same(other, app.Work.Binder); Assert.Equal([b], app.Work.Tabs);
        w.WriteIn(w.Sides[0]); Settle(app);
        Assert.NotSame(other, app.Work.Binder); Assert.Contains(a, app.Work.Tabs); Assert.Same(a, Named<ListBox>(app, "TabList").SelectedItem);
        // The binder of the other note is gone to where its note is
        w.SwitchTo(other); Settle(app);
        Assert.Equal(["alpha", "beta"], Notes(app)); Assert.Same(b, w.Page!.Note);
        // An empty binder has nothing for this side, and the other one stays
        var empty = app.Work.NewBinder("Empty", null);
        w.SwitchTo(empty); Settle(app);
        Assert.True(w.Two); Assert.Null(w.Page); Assert.Equal(["alpha", "nothing"], Notes(app));
        w.WriteIn(w.Sides[0]); Settle(app); Assert.Same(a, w.Page!.Note);
        w.ShowBeside(b); Settle(app); Assert.Equal(["alpha", "beta"], Notes(app));
        w.SaveEverything();
        Assert.Equal(("alpha", "beta"), (PlainText.Write(app.Work.Read(a)), PlainText.Write(app.Work.Read(b))));
    });

    [Fact]
    public void Both_notes_are_there_again_at_the_next_start() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var (a, b) = (Make(app, "alpha"), Make(app, "beta"));
        app.Window.ShowBeside(a); app.Window.WriteIn(app.Window.Sides[0]); Settle(app);
        app.Window.SaveEverything();
        MainWindow Again() { var w = new MainWindow(new Workspace(app.Store)) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = app.Window.Left, Top = app.Window.Top, Width = 1180, Height = 780 }; w.Show(); Ui.Pump(); return w; }
        var again = Again();
        Assert.True(again.Two); Assert.Equal(["beta", "alpha"], again.Sides.Select(s => s.Page!.Note.Title)); Assert.Equal("beta", again.Page!.Note.Title);
        again.Do("beside"); Ui.Pump(); again.Close();
        var last = Again();
        Assert.False(last.Two); Assert.Equal("beta", last.Page!.Note.Title);
        last.Close();
    });

    // ---- Headings -------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_headings_are_listed_and_gone_to() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var w = app.Window;
        string Part(int from) => string.Join("\n\n", Enumerable.Range(from, 25).Select(i => $"line {i} with words"));
        Make(app, $"# One\n\n{Part(1)}\n\n## Two\n\n{Part(100)}\n\n### Three\n\n{Part(200)}\n\n# Four\n\nend");
        var list = Named<HeadingsView>(app, "Headings");
        Assert.False(list.IsVisible); Assert.Empty(list.Headings); // nothing is done for it while it is hidden
        w.Do("headings"); Settle(app);
        Assert.True(list.IsVisible && list.ActualWidth > 150);
        Assert.Equal([(1, "One"), (2, "Two"), (3, "Three"), (1, "Four")], list.Headings.Select(h => (h.Level, h.Text)));
        var e = w.Page!.Editor;
        double Top(int at) => list.Headings[at].At.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetCharacterRect(LogicalDirection.Forward).Top;
        list.GoTo(list.Headings[2]); Settle(app);
        Assert.InRange(Top(2), 5, 25); Assert.Same(list.Headings[2], list.Now); Assert.Same(list.Headings[2].At, e.CaretPosition.Paragraph);
        // The last one can't come to the top, and is marked all the same
        list.GoTo(list.Headings[3]); Settle(app);
        Assert.Same(list.Headings[3], list.Now);
        // It follows the scrolling
        e.ScrollToVerticalOffset(0); Settle(app); Assert.Same(list.Headings[0], list.Now);
        e.ScrollToVerticalOffset(e.VerticalOffset + Top(1) / e.Zoom + 60); Settle(app); Assert.Same(list.Headings[1], list.Now);
        // And what is written
        e.CaretPosition = list.Headings[1].At.ContentEnd; e.InsertText(" and a half"); Ui.Wait(400); Settle(app);
        Assert.Equal("Two and a half", list.Headings[1].Text);
        e.CaretPosition = list.Headings[1].At.ContentEnd; e.SetKind(ParaKind.Text); Ui.Wait(400); Settle(app);
        Assert.Equal(["One", "Three", "Four"], list.Headings.Select(h => h.Text));
        // Another note has others, or none
        Make(app, "no headings"); Assert.Empty(list.Headings);
        Make(app, "## Only"); Assert.Equal("Only", Assert.Single(list.Headings).Text);
        w.ShowBeside(app.Work.Tabs[0]); Settle(app); w.WriteIn(w.Sides[0]); Settle(app); Assert.Equal("Only", Assert.Single(list.Headings).Text);
        w.Do("headings"); Settle(app); Assert.False(list.IsVisible);
    });

    [Fact]
    public void A_long_note_stays_quick_with_its_headings_beside_it() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("headings");
        Make(app, string.Join("\n\n", Enumerable.Range(1, 400).Select(i => $"## Heading {i}\n\nSome words below it.\n\nAnd a second line.")));
        Ui.Wait(1500); Settle(app);
        var (e, list) = (app.Window.Page!.Editor, Named<HeadingsView>(app, "Headings"));
        Assert.Equal(400, list.Headings.Count);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 20; i++) { e.ScrollToVerticalOffset(500 + i * 40); e.UpdateLayout(); }
        double scroll = watch.Elapsed.TotalMilliseconds / 20;
        watch.Restart();
        for (int i = 0; i < 5; i++) list.Fill();
        double fill = watch.Elapsed.TotalMilliseconds / 5;
        Assert.True(scroll < 40 && fill < 200, $"scroll {scroll:0.0} ms, list {fill:0} ms");
    });

    // ---- Links ----------------------------------------------------------------------------------------------------------

    [Fact]
    public void Links_go_from_note_to_note() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var w = app.Window;
        var target = Make(app, "Shopping list\n\nmilk");
        var from = Make(app, "see  and more");
        var e = w.Page!.Editor;
        string? asked = null;
        w.AskNote = words => { asked = words; return target; };

        // At the caret it is the note's name
        e.CaretPosition = e.AllParagraphs().First().ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetPositionAtOffset(4)!;
        w.Do("notelink"); Settle(app);
        Assert.Equal("", asked); Assert.Equal("see Shopping list and more", from.Text.Replace("  ", " "));
        var link = NoteDoc.Paras(app.Work.Read(from).Blocks).SelectMany(p => p.Inlines).OfType<TextInline>().Single(t => t.Link != null);
        Assert.Equal((NoteLink.To(target.Id), "Shopping list"), (link.Link, link.Text));
        // It is kept, and read again
        Assert.Contains("note:" + target.Id, app.Work.DocOf(from));

        // Followed, it shows the note, beside this one when that is asked for
        e.Follow(link.Link, false); Settle(app);
        Assert.Same(target, w.Page!.Note); Assert.False(w.Two);
        w.Show(from); Settle(app); w.Page!.Editor.Follow(link.Link, true); Settle(app);
        Assert.True(w.Two); Assert.Same(target, w.Page!.Note); Assert.Same(from, w.Sides[0].Page!.Note);
        w.CloseSide(w.Sides[1]); Settle(app);

        // Words that are selected stay
        w.AskNote = words => { asked = words; return target; };
        e = w.Page!.Editor; e.CaretPosition = e.Document.ContentEnd; e.InsertText("\nmy words"); Ui.Pump();
        var last = e.AllParagraphs().Last(); e.Selection.Select(last.ContentStart, last.ContentEnd);
        w.Do("notelink"); Settle(app);
        Assert.Equal("my words", asked); Assert.EndsWith("my words", from.Text.TrimEnd());
        Assert.Equal(2, NoteDoc.Paras(app.Work.Read(from).Blocks).SelectMany(p => p.Inlines).OfType<TextInline>().Count(t => NoteLink.IdOf(t.Link) == target.Id));

        // Given up, nothing changes. A note that is gone is said to be, and nothing breaks.
        var before = app.Work.DocOf(from);
        w.AskNote = _ => null; e.CaretPosition = e.Document.ContentStart; w.Do("notelink"); Settle(app);
        Assert.Equal(before, app.Work.DocOf(from));
        app.Work.DeleteForGood([target]); Settle(app);
        w.Page!.Editor.Follow(link.Link, false); Settle(app); Assert.Same(from, w.Page!.Note);
        // In the recycle bin it can still be read
        var binned = Make(app, "old thing"); app.Work.ToBin([binned]); w.Show(from); Settle(app);
        w.Page!.Editor.Follow(NoteLink.To(binned.Id), false); Settle(app);
        Assert.Same(binned, w.Page!.Note); Assert.True(w.Page.Editor.IsReadOnly);
    });

    [Fact]
    public void Two_brackets_make_a_link() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var w = app.Window;
        var target = Make(app, "Target");
        var from = Make(app, "go to ");
        var e = w.Page!.Editor;
        int asked = 0;
        w.AskNote = _ => { asked++; return target; };
        void Type(string text)
        {
            foreach (var c in text) { e.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, e, c.ToString())) { RoutedEvent = TextCompositionManager.TextInputEvent }); Settle(app); }
        }
        e.CaretPosition = e.Document.ContentEnd;
        Type("[x");
        Assert.Equal(0, asked);
        e.Selection.Select(e.Document.ContentStart, e.Document.ContentEnd); e.Selection.Text = "go "; e.CaretPosition = e.AllParagraphs().First().ContentEnd;
        Type("[[");
        Assert.Equal(1, asked); Assert.Equal("go Target", from.Text);
        // What is written after it isn't part of the link
        Type(" now");
        Assert.Equal("go Target now", from.Text);
        var parts = NoteDoc.Paras(app.Work.Read(from).Blocks).SelectMany(p => p.Inlines).OfType<TextInline>().ToList();
        Assert.Equal("Target", string.Concat(parts.Where(t => t.Link != null).Select(t => t.Text)));
        // Given up, the brackets stay; and in code they are only brackets
        w.AskNote = _ => { asked++; return null; };
        Type(" [["); Assert.Equal(2, asked); Assert.EndsWith("now [[", from.Text);
        e.SetKind(ParaKind.Code); e.CaretPosition = e.AllParagraphs().First().ContentEnd; Type("[["); Assert.Equal(2, asked);
    });

    [Fact]
    public void Outside_the_app_a_link_to_a_note_is_only_its_words() => Ui.Run(() =>
    {
        using var temp = new TempFolder();
        var p = new Para(); p.Add("see ", default); p.Add("Shopping", default, NoteLink.To("abc123")); p.Add(" and ", default); p.Add("the web", default, "https://example.com/x");
        var doc = new NoteDoc([p]);
        Assert.Equal("see Shopping and [the web](https://example.com/x)", MarkdownWriter.Write(doc, _ => ""));
        var images = new FakeImages(); var look = new NoteLook("Segoe UI", 11);
        foreach (var type in new[] { "a.html", "a.rtf", "a.md", "a.txt" })
        {
            Exporter.Save(doc, "t", temp[type], look, images);
            var text = File.ReadAllText(temp[type]);
            Assert.Contains("Shopping", text); Assert.DoesNotContain("note:abc", text);
        }
        Assert.Contains("example.com", File.ReadAllText(temp["a.html"]));
        Assert.Equal("abc123", NoteLink.IdOf(((TextInline)((Para)DocXml.Read(DocXml.Write(doc)).Blocks[0]).Inlines[1]).Link));
        Assert.Null(NoteLink.IdOf("note:")); Assert.Null(NoteLink.IdOf(null)); Assert.Null(NoteLink.IdOf("https://note:1"));
    });

    [Fact]
    public void The_window_to_pick_a_note_finds_it_by_some_letters() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var (a, b, c) = (Make(app, "Garden plan"), Make(app, "Plan for May"), Make(app, "Other"));
        var w = new NotePickWindow(app.Work, "", c) { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = app.Window.Left, Top = app.Window.Top };
        w.Show(); Ui.Pump();
        var box = Find<TextBox>(w); var list = Find<ListBox>(w);
        string[] Names() => [.. list.Items.OfType<ListBoxItem>().Select(i => (i.Tag as Note)?.Title ?? "new: " + i.Tag)];
        Assert.DoesNotContain("Other", Names()); Assert.Contains("Garden plan", Names());
        box.Text = "plan"; Assert.Equal(["Plan for May", "Garden plan", "new: plan"], Names());
        box.Text = "plan gar"; Assert.Equal(["Garden plan", "new: plan gar"], Names());
        box.Text = "garden plan"; Assert.Equal(["Garden plan"], Names());
        box.Text = "zebra"; Assert.Equal(["new: zebra"], Names());
        w.Close();
        static T Find<T>(DependencyObject at) where T : DependencyObject
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(at); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(at, i);
                if (child is T t) return t;
                if (Find<T>(child) is { } found) return found;
            }
            return null!;
        }
    });
}
