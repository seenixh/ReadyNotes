using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using ReadyNotes.Core;
using ReadyNotes.Documents;
using ReadyNotes.Editing;
using ReadyNotes.Services;
using ReadyNotes.Views;

namespace ReadyNotes.Tests;

/// <summary>The numbers beside the rows, and the marks on them.</summary>
public class LineTests
{
    private static NoteEditor Editor(string markdown, bool wrap = true, double width = 700)
    {
        var e = new NoteEditor(new FakeImages(), NoteLook.Default) { Numbered = true, Wrap = wrap };
        e.Load(MarkdownParser.Parse(markdown));
        new Window { Content = e, Width = width, Height = 500, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual }.Show();
        Ui.Pump();
        Keyboard.Focus(e);
        return e;
    }

    private static void At(NoteEditor e, string before)
    {
        var map = new TextMap(e.Document);
        e.CaretPosition = map.At(map.Text.IndexOf(before, StringComparison.Ordinal), false)!;
    }

    // What stands in the row that a place is in
    private static string RowText(NoteEditor e, TextPointer place)
    {
        var start = place.GetLineStartPosition(0) ?? place;
        var next = start.GetLineStartPosition(1, out int moved);
        var text = new TextRange(start, moved == 1 && next != null ? next : e.Document.ContentEnd).Text.Trim().Split('\n')[0].Trim();
        return System.Text.RegularExpressions.Regex.Replace(text, @"^(•|\d+\.)\t", ""); // the range adds the sign of a list
    }

    private static string Marked(NoteEditor e) => string.Join("|", e.Marks().Select(m => RowText(e, m.Place)));

    // These are commands that need the keyboard, which another window may have taken meanwhile
    private static void Focus(NoteEditor e) { if (!e.IsKeyboardFocused) Keyboard.Focus(e); Assert.True(e.IsKeyboardFocused); }
    private static void Enter(NoteEditor e) { Focus(e); if (!e.Enter(false)) EditingCommands.EnterParagraphBreak.Execute(null, e); }
    private static void Back(NoteEditor e) { Focus(e); if (!e.Back()) EditingCommands.Backspace.Execute(null, e); }
    private static void Type(NoteEditor e, string text) { e.Selection.Text = text; e.CaretPosition = e.Selection.End; }
    private static void MarkLine(NoteEditor e, string text) { At(e, text); e.ToggleMark(e.RowHere); }

    // Every row there is on the screen, by where its text is
    private static List<double> RowsSeen(NoteEditor e)
    {
        var tops = new List<double>();
        foreach (var p in e.AllParagraphs())
            for (TextPointer? at = p.ContentStart.GetInsertionPosition(LogicalDirection.Forward); at != null;)
            {
                var box = at.GetCharacterRect(LogicalDirection.Forward);
                if (!box.IsEmpty && box.Bottom > 1 && box.Top < e.Numbers!.ActualHeight - 1) tops.Add(box.Top);
                at = at.GetLineStartPosition(1, out int moved);
                if (moved != 1 || at != null && at.CompareTo(p.ContentEnd) > 0) break;
            }
        return tops;
    }

    private static void Check(NoteEditor e)
    {
        Ui.Pump(); Ui.Wait(60);
        var shown = e.Numbers!.Shown;
        Assert.NotEmpty(shown);
        for (int i = 1; i < shown.Count; i++) { Assert.Equal(shown[i - 1].Number + 1, shown[i].Number); Assert.True(shown[i].Top > shown[i - 1].Top); }
        // No row without its number, and no number without a row
        foreach (var top in RowsSeen(e)) Assert.Contains(shown, s => Math.Abs(s.Top - top) < 1);
        foreach (var s in shown.Where(s => s.Bottom > 1 && s.Top < e.Numbers.ActualHeight - 1)) Assert.Contains(RowsSeen(e), top => Math.Abs(s.Top - top) < 1);
    }

    [Fact]
    public void Each_row_has_one_number_however_it_looks() => Ui.Run(() =>
    {
        var e = Editor("# Title\n\nplain\n\n- a\n- b\n\n> said\n\n```\nc1\nc2\nc3\n```\n\n---\n\n| A | B |\n| --- | --- |\n| 1 | 2 |\n\nlast");
        Check(e);
        Assert.Equal(Enumerable.Range(1, 13), e.Numbers!.Shown.Select(s => s.Number)); // title, plain, a, b, said, c1, c2, c3, the divider, two rows of the table, the line there always is below one, last
        Assert.True(e.Document.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetCharacterRect(LogicalDirection.Forward).Left >= e.Numbers.ActualWidth);
        e.Numbered = false; Ui.Pump();
        Assert.False(e.Numbers.IsVisible);
        Window.GetWindow(e).Close();
    });

    [Fact]
    public void Wrapped_zoomed_and_scrolled_every_row_has_its_number() => Ui.Run(() =>
    {
        var e = Editor("first\n\n" + string.Concat(Enumerable.Repeat("a long line that wraps ", 40)) + "\n\n" + string.Join("\n\n", Enumerable.Range(3, 200).Select(i => "line " + i)));
        Check(e);
        Assert.Equal(1, e.Numbers!.Shown[0].Number);
        // The long line has more than one: line 3 comes well after 3
        At(e, "line 3");
        double third = e.CaretPosition.GetCharacterRect(LogicalDirection.Forward).Top;
        int third_ = e.Numbers.Shown.First(s => Math.Abs(s.Top - third) < 1).Number;
        Assert.InRange(third_, 6, 30);
        e.Zoom = 1.7; Check(e);
        e.ScrollToVerticalOffset(900); Check(e);
        Assert.True(e.Numbers.Shown[0].Number > 1);
        e.ScrollToEnd(); Check(e);
        e.Zoom = 0.6; e.Wrap = false; Check(e);
        e.ScrollToEnd(); Check(e);
        int count = e.AllParagraphs().Count();
        Assert.Equal(count, e.Numbers.Shown[^1].Number); // without wrapping, one each
        e.ScrollToHome(); Check(e);
        e.CaretPosition = e.Document.ContentStart; Enter(e); Ui.Wait(700); Check(e); // a long note is counted after a pause
        e.ScrollToEnd(); Check(e);
        Assert.Equal(count + 1, e.Numbers.Shown[^1].Number);
        // Another width, other rows
        e.Zoom = 1; e.Wrap = true; e.ScrollToHome(); Check(e);
        int before = e.Numbers.Shown.Count;
        Window.GetWindow(e).Width = 400; Check(e);
        e.ScrollToEnd(); Check(e);
        Assert.InRange(e.Numbers.Shown[^1].Number, count + 10, count + 30);
        Window.GetWindow(e).Close();
    });

    [Fact]
    public void Rows_of_all_kinds_wrap_without_a_gap() => Ui.Run(() =>
    {
        string many = string.Concat(Enumerable.Repeat("some words that go on ", 14)).Trim();
        var e = Editor($"# {many}\n\n- {many}\n- short\n\n> {many}\n\n{many} **{many}** `{many}`\n\n```\n{many}\nx\n\n```\n\n| A | B |\n| --- | --- |\n| {many} | b |\n| c | {many} {many} |\n\nlast", width: 620);
        Window.GetWindow(e).Height = 1500; Check(e);
        // Mixed sizes in one paragraph, and an empty row in the middle of one
        At(e, "last");
        e.InsertText("big "); e.Selection.Select(e.CaretPosition.GetPositionAtOffset(-3), e.CaretPosition);
        e.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, 40.0);
        Check(e);
        e.CaretPosition = e.CaretPosition.InsertLineBreak(); e.CaretPosition = e.CaretPosition.InsertLineBreak(); Check(e);
        Enter(e); e.InsertText(many); Check(e);
        for (int i = 0; i < 30; i++) e.InsertText("typing " ); Check(e);
        e.Undo(); e.Undo(); Check(e);
        Window.GetWindow(e).Close();
    });

    [Fact]
    public void A_mark_is_on_the_very_row_that_was_clicked_and_goes_with_its_words() => Ui.Run(() =>
    {
        var e = Editor("top\n\n" + string.Join(" ", Enumerable.Range(1, 200).Select(i => "w" + i)) + "\n\nend");
        Check(e);
        string Now() => string.Concat(e.Numbers!.Shown.Select(s => s.Marked ? 'x' : '-'));
        var row = e.Numbers!.Shown[4];
        e.Numbers.ToggleAt((row.Top + row.Bottom) / 2); Ui.Pump(); Ui.Wait(60);
        Assert.Equal("----x", Now().TrimEnd('-'));
        var words = Marked(e).Split(' ')[0];
        Assert.StartsWith("w", words);
        // Two in one paragraph
        row = e.Numbers.Shown[2];
        e.Numbers.ToggleAt((row.Top + row.Bottom) / 2); Ui.Pump(); Ui.Wait(60);
        Assert.Equal("--x-x", Now().TrimEnd('-'));
        // Kept as it is
        var xml = DocXml.Write(e.Read());
        var again = Editor(""); again.Load(DocXml.Read(xml)); Ui.Pump(); Ui.Wait(60);
        Assert.Equal(Marked(e), Marked(again));
        Assert.Equal(xml, DocXml.Write(again.Read()));
        Window.GetWindow(again).Close();
        // Three rows of text above it in the paragraph: the mark is still at its words
        At(e, "w1 "); e.InsertText(string.Concat(Enumerable.Repeat("new words before ", 15))); Ui.Pump(); Ui.Wait(60);
        Assert.Contains(words + " ", Marked(e).Split('|')[1] + " ");
        // Split before those words: only the second part has it
        At(e, words + " "); Enter(e); Ui.Pump(); Ui.Wait(60);
        Assert.Equal(2, e.Marks().Count);
        Assert.StartsWith(words + " ", Marked(e).Split('|')[1]);
        Assert.Equal(1, e.AllParagraphs().Where(p => p.ContentStart.CompareTo(e.Marks()[1].Place) <= 0).Reverse().Take(1).Count(p => NoteStyles.GetLineMark(p) is { } m && LineMark.Read(m).Count == 1));
        // And together again
        At(e, words + " "); Back(e); Ui.Pump(); Ui.Wait(60);
        Assert.Equal(2, e.Marks().Count);
        Assert.Contains(words + " ", Marked(e).Split('|')[1] + " ");
        // Deleted with the words around it and undone, it is back on its row
        var there = Marked(e);
        var place = e.Marks()[1].Place;
        e.Selection.Select(place.GetPositionAtOffset(-30), place.GetPositionAtOffset(400)); e.Selection.Text = ""; Ui.Pump(); Ui.Wait(60);
        e.Undo(); Ui.Pump(); Ui.Wait(60);
        Assert.Equal(there, Marked(e));
        e.Redo(); e.Undo(); Assert.Equal(there, Marked(e));
        // Clicked again, both are gone
        foreach (int i in new[] { 0, 1 }) { var first = e.Numbers.Shown.First(s => s.Marked); e.Numbers.ToggleAt((first.Top + first.Bottom) / 2); Ui.Pump(); Ui.Wait(60); }
        Assert.False(e.HasMarks);
        e.Undo(); Assert.Single(e.Marks()); e.Undo(); Assert.Equal(2, e.Marks().Count);
        Window.GetWindow(e).Close();
    });

    [Fact]
    public void Marks_from_version_1_3_are_where_they_were() => Ui.Run(() =>
    {
        var doc = DocXml.Read("<note v=\"1\"><p mk=\"aaaa1111\"><r>one</r></p><p k=\"code\"><r>c1</r><br /><r>c2</r><br mk=\"bbbb2222\" /><r>c3</r></p><p><r>end</r></p></note>");
        var e = Editor(""); e.Load(doc); Ui.Pump(); Ui.Wait(60);
        Assert.Equal("one|c3", Marked(e));
        Window.GetWindow(e).Close();
    });

    [Fact]
    public void A_mark_goes_on_and_off_can_be_undone_and_is_kept() => Ui.Run(() =>
    {
        var e = Editor("one\n\ntwo\n\n```\nc1\nc2\n```\n\n- item\n\nend");
        foreach (var line in new[] { "two", "c2", "item" }) MarkLine(e, line);
        Assert.Equal("two|c2|item", Marked(e));
        var xml = DocXml.Write(e.Read());
        MarkLine(e, "c2");
        Assert.Equal("two|item", Marked(e));
        e.Undo(); Assert.Equal("two|c2|item", Marked(e));
        e.Undo(); Assert.Equal("two|c2", Marked(e));
        e.Redo(); Assert.Equal(xml, DocXml.Write(e.Read()));

        e.Load(DocXml.Read(xml));
        Assert.Equal("two|c2|item", Marked(e));
        e.SetLook(new NoteLook("Georgia", 14));
        Assert.Equal("two|c2|item", Marked(e));
        // They are not part of the text that goes elsewhere
        Assert.DoesNotContain("mk", MarkdownWriter.Write(e.Read()) + PlainText.Write(e.Read()));

        e.CaretPosition = e.Document.ContentStart;
        var order = new List<string>();
        for (int i = 0; i < 4; i++) { Assert.True(e.GoToNextMark()); order.Add(RowText(e, e.CaretPosition)); }
        Assert.Equal(["two", "c2", "item", "two"], order);
        e.ClearMarks(); Assert.False(e.HasMarks); Assert.False(e.GoToNextMark());
        e.Undo(); Assert.Equal("two|c2|item", Marked(e));
        e.IsReadOnly = true; MarkLine(e, "one"); Assert.Equal("two|c2|item", Marked(e));
        Window.GetWindow(e).Close();
    });

    [Theory]
    [InlineData("one\n\ntwo\n\nthree")]
    [InlineData("- one\n- two\n- three")]
    [InlineData("- [ ] one\n- [ ] two\n- [ ] three")]
    [InlineData("## one\n\n## two\n\n## three")]
    [InlineData("> one\n\n> two\n\n> three")]
    [InlineData("```\none\ntwo\nthree\n```")]
    public void The_mark_stays_with_its_words_while_writing(string note) => Ui.Run(() =>
    {
        void Try(Action<NoteEditor> change)
        {
            var e = Editor(note);
            MarkLine(e, "two");
            change(e);
            Assert.Contains("two", Marked(e));
            Assert.DoesNotContain("|", Marked(e));
            // As it is after closing and opening
            var again = Editor("");
            again.Load(DocXml.Read(DocXml.Write(e.Read())));
            Assert.Equal(Marked(e), Marked(again));
            // Undone, all is as before
            while (e.CanUndo && e.HasMarks) e.Undo();
            while (e.CanRedo) e.Redo();
            Assert.Contains("two", Marked(e));
            Window.GetWindow(e).Close(); Window.GetWindow(again).Close();
        }
        bool box = note.Contains("[ ]");
        void End(NoteEditor e, string word) { At(e, word); for (int i = 0; i < word.Length; i++) e.CaretPosition = e.CaretPosition.GetNextInsertionPosition(LogicalDirection.Forward)!; }
        Try(e => { End(e, "two"); Enter(e); Type(e, "below"); });
        Try(e => { At(e, box ? "\u2610 two" : "two"); Enter(e); });
        if (!box) Try(e => { At(e, "two"); Enter(e); e.CaretPosition = e.CaretPosition.GetNextInsertionPosition(LogicalDirection.Backward)!; Type(e, "above"); });
        Try(e => { End(e, "one"); Enter(e); Type(e, "between"); });
        if (!note.StartsWith("```")) Try(e => { At(e, "two"); for (int i = 0; i < 4 && Text(e).Contains("one\n"); i++) Back(e); });
        Try(e => { e.SelectAll(); e.SetKind(ParaKind.Code); });
        Try(e => { e.SelectAll(); e.SetKind(ParaKind.Text); });
        Try(e => { e.SelectAll(); e.ClearFormatting(); });
        Try(e => { e.SelectAll(); EditingCommands.ToggleBullets.Execute(null, e); });
    });

    private static string Text(NoteEditor e) => PlainText.Write(e.Read());

    [Fact]
    public void A_copied_line_leaves_the_mark_where_it_was_and_a_cut_one_takes_it_along() => Ui.Run(() =>
    {
        var e = Editor("one\n\ntwo\n\nthree");
        MarkLine(e, "two");
        var two = e.CaretPosition.Paragraph!;
        e.Selection.Select(two.ContentStart, two.ContentEnd);
        var copy = DocXml.Write(e.ReadSelection());
        var piece = new NoteDoc([.. DocXml.Read(copy).Blocks, new Para()]);
        e.CaretPosition = e.Document.ContentStart;
        e.Insert(piece);
        Assert.Equal("two", Marked(e));
        Assert.Equal(e.AllParagraphs().Last(p => new TextRange(p.ContentStart, p.ContentEnd).Text == "two"), e.Marks().Single().Place.Paragraph);
        // Cut and pasted elsewhere, it comes along
        var line = e.Marks().Single().Place.Paragraph!;
        e.Selection.Select(line.ContentStart, line.ContentEnd);
        copy = DocXml.Write(e.ReadSelection());
        e.Selection.Text = "";
        NoteStyles.SetLineMark(line, null);
        e.CaretPosition = e.Document.ContentEnd; Enter(e);
        e.Insert(DocXml.Read(copy));
        Assert.Equal("two", Marked(e));
        Assert.Equal(e.AllParagraphs().Last(), e.Marks().Single().Place.Paragraph);
        Window.GetWindow(e).Close();
    });

    [Fact]
    public void Numbers_dont_slow_a_long_note_down() => Ui.Run(() =>
    {
        var e = Editor("x");
        e.Load(NoteDoc.FromText(string.Join("\n", Enumerable.Range(1, 6000).Select(i => "line number " + i))));
        Ui.Pump(); Ui.Wait(800);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 20; i++) e.ReadBlocks();
        double count = watch.Elapsed.TotalMilliseconds / 20;
        // Lines that are deleted before they are counted again do no harm
        e.Selection.Select(e.ReadBlocks()[3].Element.ContentStart, e.ReadBlocks()[5000].Element.ContentStart);
        e.Selection.Text = "";
        Ui.Pump(); Ui.Wait(900);
        e.ScrollToEnd(); Ui.Pump(); Ui.Wait(300);
        Assert.Equal(e.ReadBlocks().Count, e.Numbers!.Shown[^1].Number);
        Assert.True(count < 60, $"counting took {count:0.0} ms");
        // A long note of long paragraphs: the window is never held up for long, and in the end all is counted
        e.Load(NoteDoc.FromText(string.Join("\n", Enumerable.Range(1, 1500).Select(i => string.Concat(Enumerable.Repeat("words of paragraph " + i + " ", 9)))))); Ui.Pump(); Ui.Wait(2500);
        e.ScrollToEnd(); Ui.Pump(); Ui.Wait(500);
        int rows = e.Numbers.Shown[^1].Number;
        Assert.InRange(rows, 3000, 9000);
        e.CaretPosition = e.Document.ContentStart;
        for (int i = 0; i < 3; i++) Enter(e);
        Ui.Pump(); Ui.Wait(1000);
        e.ScrollToEnd(); Ui.Pump(); Ui.Wait(300);
        Assert.Equal(rows + 3, e.Numbers.Shown[^1].Number);
        e.ScrollToHome(); Ui.Pump();
        watch.Restart();
        for (int i = 0; i < 20; i++) { e.InsertText("a"); Ui.Pump(); }
        Assert.True(watch.Elapsed.TotalMilliseconds / 20 < 150, $"a key took {watch.Elapsed.TotalMilliseconds / 20:0.0} ms");
        Window.GetWindow(e).Close();
    });

    private static T Named<T>(TestApp app, string name) => (T)app.Window.FindName(name);

    [Fact]
    public void A_click_beside_a_number_marks_the_line_and_it_is_on_the_disk() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("new");
        var e = app.Window.Page!.Editor;
        e.InsertText("alpha\nbeta\ngamma"); Ui.Pump(); Ui.Wait(100);
        Assert.True(app.Work.Settings.LineNumbers);
        Assert.True(Named<MenuItem>(app, "LinesItem").IsChecked);
        var row = e.Numbers!.Shown[1];
        int caret = e.CaretOffset;
        void Click(double y, double x)
        {
            Assert.IsType<LineGutter>(e.InputHitTest(e.Numbers.TranslatePoint(new Point(x, y), e)));
            e.Numbers.ToggleAt(y); Ui.Pump();
        }
        Click((row.Top + row.Bottom) / 2, e.Numbers.ActualWidth - 6);
        Assert.Equal([false, true, false], e.Numbers.Shown.Select(s => s.Marked));
        Assert.Equal(caret, e.CaretOffset);
        app.Store.Flush();
        Assert.Contains("mk=", app.Store.LoadDoc(app.Window.Page.Note.Id));
        app.Window.Do("linenumbers"); Ui.Pump();
        Assert.False(e.Numbers.IsVisible); Assert.False(app.Work.Settings.LineNumbers); Assert.False(Named<MenuItem>(app, "LinesItem").IsChecked);
        app.Window.Do("nextmark"); Ui.Pump(); // marks show with the numbers
        Assert.True(e.Numbers.IsVisible); Assert.True(app.Work.Settings.LineNumbers);
        Assert.Equal("beta", RowText(e, e.CaretPosition));
        app.Window.Do("mark"); Ui.Pump();
        Assert.DoesNotContain(e.Numbers.Shown, s => s.Marked);
        // Below the last line there is nothing to mark
        e.Numbers.ToggleAt(e.Numbers.ActualHeight - 10); Ui.Pump();
        Assert.DoesNotContain(e.Numbers.Shown, s => s.Marked);
    });

    [Fact]
    public void The_dots_can_be_switched_off() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("new");
        var e = app.Window.Page!.Editor;
        e.InsertText("alpha\nbeta\ngamma"); Ui.Pump(); Ui.Wait(100);
        double Middle(int row) => (e.Numbers!.Shown[row].Top + e.Numbers.Shown[row].Bottom) / 2;
        e.Numbers!.ToggleAt(Middle(1)); Ui.Pump();
        double wide = e.Numbers.ActualWidth;
        var item = Named<MenuItem>(app, "DotsItem");
        Assert.True(item.IsChecked); Assert.True(Named<MenuItem>(app, "MarkItem").Visibility == Visibility.Visible);
        app.Window.Do("linedots"); Ui.Pump(); Ui.Wait(60);
        Assert.False(app.Work.Settings.LineDots); Assert.False(item.IsChecked); Assert.False(Named<MenuItem>(app, "MarkItem").Visibility == Visibility.Visible);
        Assert.True(e.Numbers.IsVisible); Assert.Equal(3, e.Numbers.Shown.Count); Assert.True(e.Numbers.ActualWidth < wide - 8);
        Assert.DoesNotContain(e.Numbers.Shown, s => s.Marked);
        // Neither the mouse nor the keys mark anything then
        e.Numbers.ToggleAt(Middle(0)); app.Window.Do("mark"); app.Window.Do("nextmark"); Ui.Pump();
        Assert.Single(e.Marks());
        // Back on, the mark is where it was
        app.Window.Do("linedots"); Ui.Pump(); Ui.Wait(60);
        Assert.Equal([false, true, false], e.Numbers.Shown.Select(s => s.Marked)); Assert.Equal(wide, e.Numbers.ActualWidth);
        // Without numbers there are no dots either, and that is how it stays for the next note
        app.Window.Do("linenumbers"); Ui.Pump(); Assert.False(e.Numbers.IsVisible); Assert.False(item.IsEnabled);
        app.Window.Do("new"); Ui.Pump(); Assert.False(app.Window.Page!.Editor.Numbers!.IsVisible);
    });

    [Fact]
    public void The_mouse_marks_a_line_and_the_right_button_has_a_menu() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("new");
        var e = app.Window.Page!.Editor;
        e.InsertText("alpha\nbeta\ngamma"); Ui.Pump(); FolderTests.TestMouse.Wait(700);
        using var mouse = new FolderTests.TestMouse(app.Window);
        int caret = e.CaretOffset, asked = 0;
        TextPointer? about = null;
        e.GutterMenu += (_, line) => { asked++; about = line; };
        bool usual = false;
        e.ContextMenuOpening += (_, _) => usual = true;
        void Go(int line, double fromRight)
        {
            var row = e.Numbers!.Shown[line];
            var at = e.Numbers.TranslatePoint(new Point(e.Numbers.ActualWidth - fromRight, (row.Top + row.Bottom) / 2), Named<ListBox>(app, "NoteList"));
            mouse.Move(at.X, at.Y);
        }
        string Now() { Ui.Pump(); return string.Concat(e.Numbers!.Shown.Select(s => s.Marked ? 'x' : '-')); }
        Go(2, 7); mouse.Down(); mouse.Up(); Assert.Equal("--x", Now());
        Go(0, 7); mouse.Down(); mouse.Up(); Assert.Equal("x-x", Now());
        Go(2, 7); mouse.Down(); mouse.Up(); Assert.Equal("x--", Now());
        Assert.Equal(caret, e.CaretOffset);
        Assert.True(e.Selection.IsEmpty);
        Go(1, 7); mouse.RightClick(); Ui.Pump();
        Assert.Equal(1, asked); Assert.Equal("beta", RowText(e, about!)); Assert.False(usual); Assert.Equal("x--", Now());
    });

    [Fact]
    public void The_list_has_a_button_for_a_new_note_and_rows_close_together() => Ui.Run(() =>
    {
        using var app = new TestApp();
        foreach (var name in new[] { "a", "b", "c" }) { app.Window.Do("new"); app.Window.Page!.Editor.InsertText(name); }
        Ui.Pump(); Ui.Wait(700);
        int before = app.Work.Tabs.Count;
        app.Window.Do("search"); Named<TextBox>(app, "SearchBox").Text = "zzz"; Ui.Pump(); Ui.Wait(400);
        Named<Button>(app, "NewNoteButton").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Ui.Pump(); Ui.Wait(700);
        Assert.Equal(before + 1, app.Work.Tabs.Count);
        Assert.Equal("", Named<TextBox>(app, "SearchBox").Text);
        var list = Named<ListBox>(app, "NoteList");
        list.UpdateLayout();
        Assert.True(list.Items.Count >= 4);
        for (int i = 0; i < 4; i++) Assert.InRange(((FrameworkElement)list.ItemContainerGenerator.ContainerFromIndex(i)).ActualHeight, 18, 26);
    });
}
