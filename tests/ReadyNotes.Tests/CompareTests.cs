using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ReadyNotes.Documents;
using ReadyNotes.Services;
using ReadyNotes.Views;

namespace ReadyNotes.Tests;

/// <summary>Finding what is different between two notes.</summary>
public class DiffTests
{
    private static List<DiffRow> Rows(string left, string right, DiffOptions? o = null) => NoteDiff.Compare(NoteDiff.Lines(NoteDoc.FromText(left)), NoteDiff.Lines(NoteDoc.FromText(right)), o);
    private static string Signs(IEnumerable<DiffRow> rows) => string.Concat(rows.Select(r => r.Kind switch { DiffKind.Same => '=', DiffKind.Look => 'f', DiffKind.Changed => '~', DiffKind.Left => '<', _ => '>' }));

    [Fact]
    public void Lines_are_found_again()
    {
        Assert.Equal("===", Signs(Rows("a\nb\nc", "a\nb\nc")));
        Assert.Equal("=<=", Signs(Rows("a\nmilk\nc", "a\nc")));
        Assert.Equal("=>=", Signs(Rows("a\nc", "a\nmilk\nc")));
        Assert.Equal("=<>=", Signs(Rows("a\nmilk and bread\nc", "a\n12345\nc")));
        Assert.Equal("=~=", Signs(Rows("a\nmilk and bread\nc", "a\nmilk and butter\nc")));
        Assert.Equal("=~>=", Signs(Rows("a\nmilk and bread\nc", "a\nmilk and butter\nsomething new\nc")));
        Assert.Equal("=>~=", Signs(Rows("a\nmilk and bread\nc", "a\nsomething new\nmilk and butter\nc")));
        Assert.Equal("=", Signs(Rows("", "")));
        Assert.Equal(">", Signs(Rows("x", "x\ny").Skip(1)));
        // Which line is which
        var rows = Rows("a\nb\nc\nd", "a\nc\nnew\nd");
        Assert.Equal([(0, 0), (1, -1), (2, 1), (-1, 2), (3, 3)], rows.Select(r => (r.Left, r.Right)));
    }

    [Theory, InlineData(1), InlineData(2), InlineData(3), InlineData(4)]
    public void Nothing_is_left_out_or_said_wrongly(int seed)
    {
        var random = new Random(seed);
        for (int round = 0; round < 150; round++)
        {
            string Some(int most) => string.Join("\n", Enumerable.Range(0, random.Next(0, most)).Select(_ => string.Join(" ", Enumerable.Range(0, random.Next(0, 4)).Select(_ => "word" + random.Next(6)))));
            int most = round % 10 == 0 ? 900 : 14;
            var (a, b) = (NoteDiff.Lines(NoteDoc.FromText(Some(most))), NoteDiff.Lines(NoteDoc.FromText(Some(most))));
            var rows = NoteDiff.Compare(a, b);
            Assert.Equal(Enumerable.Range(0, a.Count), rows.Where(r => r.Left >= 0).Select(r => r.Left));
            Assert.Equal(Enumerable.Range(0, b.Count), rows.Where(r => r.Right >= 0).Select(r => r.Right));
            foreach (var r in rows)
                switch (r.Kind)
                {
                    case DiffKind.Same: Assert.Equal(a[r.Left].Text, b[r.Right].Text); break;
                    case DiffKind.Left: Assert.Equal(-1, r.Right); break;
                    case DiffKind.Right: Assert.Equal(-1, r.Left); break;
                    case DiffKind.Changed:
                        // Without the marked parts both say the same
                        string Rest(string text, IReadOnlyList<(int At, int Length)> marks) { foreach (var (at, length) in marks.Reverse()) text = text.Remove(at, length); return text.Replace(" ", ""); }
                        Assert.NotEqual(a[r.Left].Text, b[r.Right].Text);
                        Assert.Equal(Rest(a[r.Left].Text, r.LeftMarks), Rest(b[r.Right].Text, r.RightMarks));
                        break;
                }
        }
    }

    [Fact]
    public void The_words_that_are_different_are_marked()
    {
        string[] Marked(string text, IReadOnlyList<(int At, int Length)> marks) => [.. marks.Select(m => text.Substring(m.At, m.Length))];
        void Is(string left, string right, string[] onLeft, string[] onRight, DiffOptions? o = null) { var (l, r) = NoteDiff.Words(left, right, o); Assert.Equal(onLeft, Marked(left, l)); Assert.Equal(onRight, Marked(right, r)); }
        Is("The quick brown fox", "The slow brown fox", ["quick"], ["slow"]);
        Is("one two three", "one three", ["two "], []);
        Is("pay 12.50 now", "pay 12.75 now", ["50"], ["75"]);
        Is("a big red box", "a tiny old box", ["big red"], ["tiny old"]); // the space between them is part of it
        Is("Milk", "milk", ["Milk"], ["milk"]);
        Is("Milk  and", "milk and", [], [], new DiffOptions(true, true));
        Is("今天天气好", "今天天气坏", ["好"], ["坏"]);
        Is("fine 🙂", "fine 🙁", ["🙂"], ["🙁"]);
    }

    [Fact]
    public void Capitals_spaces_and_formatting_can_be_ignored()
    {
        Assert.Equal("~", Signs(Rows("Buy Milk", "buy milk")));
        Assert.Equal("=", Signs(Rows("Buy Milk", "buy milk", new DiffOptions(IgnoreCase: true))));
        Assert.Equal("~", Signs(Rows("buy  milk ", "buy milk")));
        Assert.Equal("=", Signs(Rows("  buy \t milk ", "buy milk", new DiffOptions(IgnoreSpaces: true))));
        var (plain, bold) = (new Para(), new Para());
        plain.Add("buy milk", default); bold.Add("buy ", default); bold.Add("milk", new TextFormat { Bold = true });
        List<DiffRow> Both(Para a, Para b, DiffOptions? o = null) => NoteDiff.Compare(NoteDiff.Lines(new NoteDoc([a])), NoteDiff.Lines(new NoteDoc([b])), o);
        Assert.Equal("f", Signs(Both(plain, bold)));
        Assert.Equal("=", Signs(Both(plain, bold, new DiffOptions(IgnoreLook: true))));
        // The same look in more pieces is the same
        var pieces = new Para(); pieces.Inlines.Add(new TextInline { Text = "buy " }); pieces.Inlines.Add(new TextInline { Text = "milk" });
        Assert.Equal("=", Signs(Both(plain, pieces)));
        Assert.Equal("f", Signs(Both(plain, new Para { Kind = ParaKind.Heading1, Inlines = { new TextInline { Text = "buy milk" } } })));
    }

    [Fact]
    public void Everything_in_a_note_is_compared()
    {
        const string text = "# Trip\n\n- tent\n- map\n\n1. first\n2. second\n\n| What | Who |\n| --- | --- |\n| tent | me |\n\n---\n\nend";
        var (a, b) = (MarkdownParser.Parse(text), MarkdownParser.Parse(text.Replace("map", "maps").Replace("| me", "| you")));
        Assert.DoesNotContain(NoteDiff.Compare(NoteDiff.Lines(a), NoteDiff.Lines(MarkdownParser.Parse(text))), r => r.Kind != DiffKind.Same);
        Assert.Equal(["• map>• maps", "tent  |  me>tent  |  you"], NoteDiff.Compare(NoteDiff.Lines(a), NoteDiff.Lines(b)).Where(r => r.Kind != DiffKind.Same).Select(r => NoteDiff.Lines(a)[r.Left].Text + ">" + NoteDiff.Lines(b)[r.Right].Text));
        // Post-its, pictures and what is in picture spaces
        SpaceItem picture = new() { Kind = SpaceKind.Picture, Id = "aa", Width = 100, Height = 50 }, words = new() { Kind = SpaceKind.Text, Width = 80, Height = 20, Text = "see here" };
        NoteDoc With(SpaceItem one, string post) { var d = new NoteDoc([Para.Of("x"), new SpaceBlock { Space = new Space { Height = 60, Items = [one, words] } }]); d.Stickies.Add(new Sticky { Text = post }); d.Stamps.Add(new Stamp { Pieces = [picture], Width = 100, Height = 50 }); return d; }
        Assert.Equal(["x", "[Picture space with a picture]", "see here", "[Picture]", "Post-it: call\nthem".Split('\n')[0], "them"], NoteDiff.Lines(With(picture, "call\nthem")).Select(l => l.Text));
        Assert.Equal("=====", Signs(NoteDiff.Compare(NoteDiff.Lines(With(picture, "call")), NoteDiff.Lines(With(picture, "call")))));
        Assert.Equal("=f==~", Signs(NoteDiff.Compare(NoteDiff.Lines(With(picture, "call now")), NoteDiff.Lines(With(picture with { Id = "bb" }, "call later")))));
    }

    [Fact]
    public void Long_ones_take_no_time()
    {
        var random = new Random(5);
        var lines = Enumerable.Range(0, 60_000).Select(i => i % 3 == 0 ? "" : $"line {random.Next(20_000)} of it").ToList();
        var other = lines.ToList();
        for (int i = 0; i < 300; i++) { int at = random.Next(other.Count); if (i % 3 == 0) other.RemoveAt(at); else if (i % 3 == 1) other.Insert(at, "new " + i); else other[at] += " changed"; }
        var watch = Stopwatch.StartNew();
        var rows = Rows(string.Join("\n", lines), string.Join("\n", other));
        Assert.InRange(rows.Count(r => r.Kind != DiffKind.Same), 250, 420);
        // Nothing in common
        rows = Rows(string.Join("\n", lines.Select(l => "a" + l)), string.Join("\n", lines.Select(l => "b" + l)));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(12), watch.Elapsed.ToString());
        Rows(string.Join(" ", lines), string.Join(" ", other)); // one line of a megabyte
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), watch.Elapsed.ToString());
    }
}

/// <summary>The window in which two notes stand side by side with what is different between them.</summary>
public class CompareTests
{
    private const string One = "Plan\nbuy milk\nbuy bread\ncall them\nthe end", Two = "Plan\nbuy milk\nbuy butter\nthe end\nor not";

    private static void Click(ButtonBase b) { if (b is ToggleButton t) t.IsChecked = t.IsChecked != true; b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Ui.Pump(); }
    private static string Signs(CompareWindow w) => string.Concat(w.Items.Select(r => r.Row?.Kind switch { null => '.', DiffKind.Same => '=', DiffKind.Look => 'f', DiffKind.Changed => '~', DiffKind.Left => '<', _ => '>' }));

    [Fact]
    public void Two_notes_side_by_side_are_compared() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var (a, b) = (app.Work.NewNote(NoteDoc.FromText(One), "First"), app.Work.NewNote(NoteDoc.FromText(Two), "Second"));
        app.Window.Show(a); app.Window.ShowBeside(b); Ui.Pump();
        app.Window.Do("compare"); Ui.Pump();
        var w = app.Window.Comparing!;
        Assert.Equal(("First", "Second"), (w.First!.Title, w.Second!.Title));
        Assert.Equal("==~<=>", Signs(w));
        Assert.Equal(("2 differences", "Changed: 1, Only on the left: 1, Only on the right: 1, Same text, different formatting: 0"), (w.Says, w.LegendNow));
        // From one to the next, and round
        w.Go(1); Assert.Equal((2, "Difference 1 of 2"), (w.List.SelectedIndex, w.Says));
        w.Go(1); Assert.Equal(5, w.List.SelectedIndex);
        w.Go(1); Assert.Equal(2, w.List.SelectedIndex);
        w.Go(-1); Assert.Equal(5, w.List.SelectedIndex);
        w.List.SelectedIndex = 4; w.Go(-1); Assert.Equal(2, w.List.SelectedIndex);
        // The words of the selected lines
        w.List.SelectedItems.Add(w.Items[3]); w.List.SelectedItems.Add(w.Items[5]);
        Assert.Equal("buy bread\r\ncall them", w.TextOf(false));
        Assert.Equal("buy butter\r\nor not", w.TextOf(true));
        // It goes along while the note is written in
        app.Window.WriteIn(app.Window.Sides[1]); app.Window.Page!.Editor.SelectAll(); app.Window.Page.Editor.Selection.Text = One; Ui.Wait(900);
        Assert.Equal("No differences", w.Says);
        // Asked again, it is the same window
        app.Window.Do("compare"); Ui.Pump();
        Assert.Same(w, app.Window.Comparing);
        w.Close(); Ui.Pump();
        Assert.Null(app.Window.Comparing);
    });

    [Fact]
    public void Another_note_or_a_file_can_be_chosen() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var (a, b) = (app.Work.NewNote(NoteDoc.FromText(One), "First"), app.Work.NewNote(NoteDoc.FromText(Two), "Second"));
        app.Window.Show(a);
        app.Window.Do("compare"); Ui.Pump();
        var w = app.Window.Comparing!;
        Assert.Equal(("First", null, ""), (w.First!.Title, w.Second?.Title, w.Says));
        var buttons = Named(w);
        Assert.False(buttons["Edit side by side"].IsEnabled);
        ReadyNotes.Data.Note? other = null;
        w.Ask = n => { other = n; return (b, false); };
        Click(buttons["Choose note..."]);
        Assert.Same(a, other); // which isn't offered again
        Assert.Equal("==~<=>", Signs(w));
        Click(buttons["Swap sides"]);
        Assert.Equal(("Second", "==~>=<"), (w.First!.Title, Signs(w)));
        // A file stays a file
        int notes = app.Work.Notes.Count();
        File.WriteAllText(app.Temp["plan.txt"], One.Replace("\n", "\r\n") + "\r\nand more");
        w.Open(app.Temp["plan.txt"], 0); Ui.Pump();
        Assert.Equal(("plan.txt", "File", notes), (w.First!.Title, w.First.Where, app.Work.Notes.Count()));
        Assert.Equal("=====<", Signs(w));
        Assert.False(buttons["Edit side by side"].IsEnabled);
        w.Open(app.Temp["plan.txt"], 1); Ui.Pump();
        Assert.Equal("No differences", w.Says);
        // Both notes beside each other, to write in them
        w.Show(a, b); Ui.Pump();
        Assert.True(buttons["Edit side by side"].IsEnabled);
        Click(buttons["Edit side by side"]);
        Assert.Null(app.Window.Comparing);
        Assert.Equal([a, b], app.Window.Sides.Select(s => s.Page!.Note));
    });

    [Fact]
    public void The_boxes_choose_what_is_shown() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var many = Enumerable.Range(1, 200).Select(i => $"This is line {i}").ToList();
        var a = app.Work.NewNote(NoteDoc.FromText(string.Join("\n", many)), "a");
        many[49] = "THIS is line 50"; many[119] = "This  is line 120"; many[179] = "quite another one";
        var doc = NoteDoc.FromText(string.Join("\n", many));
        ((TextInline)((Para)doc.Blocks[9]).Inlines[0]).Format = new TextFormat { Bold = true };
        var b = app.Work.NewNote(doc, "b");
        app.Window.Show(a); app.Window.ShowBeside(b);
        app.Window.Do("compare"); Ui.Pump();
        var w = app.Window.Comparing!;
        Assert.Equal(4, w.Differences);
        Click(w.Boxes.Look); Assert.Equal(3, w.Differences);
        Click(w.Boxes.Case); Assert.Equal(2, w.Differences);
        Click(w.Boxes.Spaces); Assert.Equal(1, w.Differences);
        foreach (var box in new[] { w.Boxes.Look, w.Boxes.Case, w.Boxes.Spaces }) Click(box);
        Assert.Equal((4, 201), (w.Differences, w.Items.Count));
        // Only the differences, with two lines on each side of them
        Click(w.Boxes.Only);
        Assert.Equal(".==f==.==~==.==~==.==<>==.", Signs(w));
        Assert.Equal([7, 35, 65, 55, 18], w.Items.Where(i => i.Row == null).Select(i => i.Hidden));
        Assert.Equal("7 equal lines", w.Items[0].ToString());
        // The last one is brought into sight
        Click(w.Boxes.Only);
        w.Go(-1); Ui.Pump();
        var row = (ListBoxItem)w.List.ItemContainerGenerator.ContainerFromIndex(w.List.SelectedIndex);
        var at = row.TranslatePoint(default, w.List).Y;
        Assert.InRange(at, 20, w.List.ActualHeight - 40);
        Assert.StartsWith("Only on the left, line 180", w.Items[w.List.SelectedIndex].ToString());
    });

    [Fact]
    public void What_is_behind_a_password_goes_away() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var (a, b) = (app.Work.NewNote(NoteDoc.FromText(One), "First"), app.Work.NewNote(NoteDoc.FromText(Two), "Second"));
        app.Window.Show(a); app.Window.ShowBeside(b); app.Window.Do("compare"); Ui.Pump();
        var w = app.Window.Comparing!;
        app.Work.SetPassword(app.Work.Binder, "secret for a test"); Ui.Pump();
        Assert.NotEmpty(w.Items);
        app.Work.Lock(app.Work.Binder); Ui.Pump();
        Assert.Empty(w.Items); Assert.Null(w.First); Assert.Null(w.Second);
        Assert.True(w.List.Items.IsEmpty);
        // One that is deleted for good too
        app.Work.Unlock(app.Work.Binder, "secret for a test"); Ui.Pump();
        (a, b) = (app.Work.Find(a.Id)!, app.Work.Find(b.Id)!);
        w.Show(a, b); Assert.NotEmpty(w.Items);
        app.Work.ToBin([b]); Ui.Wait(700); Assert.EndsWith("Recycle Bin", w.Second!.Where);
        app.Work.DeleteForGood([b]); Ui.Wait(700); Assert.Null(w.Second); Assert.Empty(w.Items); Assert.NotNull(w.First);
    });

    [Fact]
    public void The_menus_of_notes_have_it() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var (a, b) = (app.Work.NewNote(NoteDoc.FromText(One), "First"), app.Work.NewNote(NoteDoc.FromText(Two), "Second"));
        app.Window.Show(a); Ui.Pump();
        var list = (ListBox)app.Window.FindName("NoteList");
        MenuItem Item(string name, params ReadyNotes.Data.Note[] notes)
        {
            list.SelectedItems.Clear();
            foreach (var row in list.Items.OfType<NoteRow>().Where(r => notes.Contains(r.Note)).ToList()) list.SelectedItems.Add(row);
            ContextMenu? menu = null;
            RoutedEventHandler opened = (s, _) => menu = s as ContextMenu;
            var before = PresentationSource.CurrentSources.OfType<PresentationSource>().ToList();
            typeof(MainWindow).GetMethod("RowMenu", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(app.Window, null);
            Ui.Pump();
            menu = PresentationSource.CurrentSources.OfType<PresentationSource>().Except(before).Select(s => s.RootVisual).OfType<FrameworkElement>().Select(FindMenu).OfType<ContextMenu>().First();
            menu.IsOpen = false;
            return menu.Items.OfType<MenuItem>().Single(m => (string)m.Header == name);
        }
        void Pick(MenuItem item) { item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item)); Ui.Pump(); }
        Pick(Item("Compare the two notes", a, b)); Assert.Equal([a, b], new[] { app.Window.Comparing!.First!.Note, app.Window.Comparing.Second!.Note }.OrderBy(n => n!.Title));
        app.Window.Comparing.Close(); Ui.Pump();
        Pick(Item("Compare with open note", b)); Assert.Equal((a, b), (app.Window.Comparing!.First!.Note, app.Window.Comparing.Second!.Note));
        app.Window.Comparing.Close(); Ui.Pump();
        Pick(Item("Compare with...", a)); Assert.Equal((a, null), (app.Window.Comparing!.First!.Note, app.Window.Comparing.Second));
        app.Window.Comparing.Close();
    });

    private static ContextMenu? FindMenu(DependencyObject e)
    {
        if (e is ContextMenu m) return m;
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(e); i++) if (FindMenu(System.Windows.Media.VisualTreeHelper.GetChild(e, i)) is { } found) return found;
        return null;
    }

    private static Dictionary<string, Button> Named(DependencyObject from)
    {
        var all = new Dictionary<string, Button>();
        void Look(DependencyObject e)
        {
            if (e is Button b) all[b.Content is string s && s.Length > 2 ? s : b.ToolTip as string ?? ""] = b;
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(e); i++) Look(System.Windows.Media.VisualTreeHelper.GetChild(e, i));
        }
        Look(from);
        return all;
    }
}
