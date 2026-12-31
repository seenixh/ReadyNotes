using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using ReadyNotes.Documents;
using ReadyNotes.Editing;

namespace ReadyNotes.Tests;

public class EditorTests
{
    private readonly FakeImages _images = new();

    private NoteEditor Editor(string markdown = "")
    {
        var e = new NoteEditor(_images, NoteLook.Default);
        e.Load(markdown.Length == 0 ? new NoteDoc() : MarkdownParser.Parse(markdown));
        var w = new Window { Content = e, Width = 700, Height = 500, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        w.Show();
        Ui.Pump();
        // Focus within the test's own thread only: Enter and Backspace are commands that need it
        System.Windows.Input.Keyboard.Focus(e);
        Assert.True(e.IsKeyboardFocused);
        return e;
    }

    private static string Md(NoteEditor e) => MarkdownWriter.Write(e.Read()).Replace("  \n", "\n");
    private static string Text(NoteEditor e) => PlainText.Write(e.Read());

    // Types as the keyboard does: keys that mean something go through the editor's own handling first
    private static void Type(NoteEditor e, string text)
    {
        foreach (var c in text)
        {
            if (c == '\n') { if (!e.Enter(false)) EditingCommands.EnterParagraphBreak.Execute(null, e); }
            else if (c == '\b') { if (!e.Back()) EditingCommands.Backspace.Execute(null, e); }
            else if (c != ' ' || !e.Space()) { e.Selection.Text = c.ToString(); e.CaretPosition = e.Selection.End; }
        }
    }

    private static void At(NoteEditor e, string after)
    {
        var map = new TextMap(e.Document);
        e.CaretPosition = map.At(map.Text.IndexOf(after, StringComparison.Ordinal) + after.Length, true)!;
    }

    private static void Select(NoteEditor e, string text)
    {
        var map = new TextMap(e.Document);
        int at = map.Text.IndexOf(text.Replace("|", ""), StringComparison.Ordinal);
        Assert.True(at >= 0);
        e.Selection.Select(map.At(at, false)!, map.At(at + text.Length, true)!);
    }

    [Fact]
    public void With_long_lines_that_do_not_wrap_centered_text_stays_in_sight() => Ui.Run(() =>
    {
        var e = Editor("x");
        var w = Window.GetWindow(e)!;
        string longer = string.Join(" ", Enumerable.Repeat("goes on", 40)), longest = string.Join(" ", Enumerable.Repeat("some words", 90));
        static Para Of(string text, ParaAlign align, ParaKind kind = ParaKind.Text, double indent = 0) { var p = Para.Of(text); (p.Align, p.Kind, p.Indent) = (align, kind, indent); return p; }
        var cell = new TableCellBlock(); cell.Blocks.Add(Of("cell", ParaAlign.Center));
        var side = new TableCellBlock(); side.Blocks.Add(Of("side", ParaAlign.Right));
        var item = new ListBlock { Marker = ListMarker.Disc }; item.Items.Add([Of("item", ParaAlign.Center)]);
        var doc = new NoteDoc([Of("title", ParaAlign.Center, ParaKind.Heading1), Of("middle", ParaAlign.Center), Of("right", ParaAlign.Right), Of("quoted", ParaAlign.Center, ParaKind.Quote), Of("qright", ParaAlign.Right, ParaKind.Quote), Of("code", ParaAlign.Right, ParaKind.Code),
            Of("indented", ParaAlign.Center, indent: 72), item, new TableBlock { Rows = { new() { cell, side } } }, Of("plain", ParaAlign.Left), Of(longest, ParaAlign.Left), Of(longer + " end", ParaAlign.Center), Of("last", ParaAlign.Center)]);
        string[] short_ = ["title", "middle", "right", "quoted", "qright", "code", "indented", "item", "cell", "side", "plain", "last"];
        e.Load(doc);
        void Settle() { Ui.Pump(); Ui.Wait(40); Ui.Pump(); }
        Paragraph Line(string text) => e.AllParagraphs().First(p => string.Concat(p.Inlines.OfType<Run>().Select(r => r.Text)) == text);
        (Rect From, Rect To) Ends(Paragraph p) => (p.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetCharacterRect(LogicalDirection.Forward), p.ContentEnd.GetInsertionPosition(LogicalDirection.Backward).GetCharacterRect(LogicalDirection.Backward));
        void Near(double expected, double actual, double by, string of) => Assert.True(Math.Abs(expected - actual) <= by, $"{of}: {actual} instead of {expected}, window {e.ActualWidth}, page {e.Document.PageWidth}, zoom {e.Zoom}");
        // Each is where it is with lines that wrap, but for the room that is kept free for the scroll bar
        void Same(string why)
        {
            e.Wrap = true; Settle();
            var before = short_.Select(t => Ends(Line(t)).From.X).ToList();
            e.Wrap = false; Settle();
            Assert.True(e.ExtentWidth > 3 * e.ViewportWidth, why);
            Assert.Equal(0, e.HorizontalOffset);
            for (int i = 0; i < before.Count; i++) Near(before[i], Ends(Line(short_[i])).From.X, 22, $"{short_[i]} ({why})");
            // The long one doesn't wrap, and begins where it can be seen
            var (from, to) = Ends(Line(longer + " end"));
            Near(from.Y, to.Y, 1, "long"); Assert.InRange(from.X, 0, 80 * e.Zoom); Assert.True(to.X > e.ActualWidth);
        }
        Same("at first");
        var xml = DocXml.Write(e.Read());
        Assert.False(e.CanUndo);
        foreach (double wide in new[] { 520d, 980, 700 }) { w.Width = wide; Same($"{wide} wide"); }
        e.Zoom = 1.5; Same("larger"); e.Zoom = 1;
        // Made narrower or wider while lines don't wrap
        Settle(); double gap = e.ActualWidth - Ends(Line("right")).To.X; Assert.InRange(gap, 20, 60);
        foreach (double wide in new[] { 900d, 480, 700 }) { w.Width = wide; Settle(); Near(gap, e.ActualWidth - Ends(Line("right")).To.X, 1, $"right edge, {wide} wide"); }
        Assert.Equal(xml, DocXml.Write(e.Read())); Assert.False(e.CanUndo);
        // Set in the middle it goes there at once, and so does the line below it; the note doesn't jump sideways for that
        double middle = Ends(Line("middle")).From.X, start = Ends(Line("plain")).From.X;
        e.CaretPosition = Line("plain").ContentStart; EditingCommands.AlignCenter.Execute(null, e); e.UpdateLayout();
        Assert.InRange(Ends(Line("plain")).From.X, middle - 30, middle + 30); Assert.Equal(0, e.HorizontalOffset);
        Settle(); Assert.InRange(Ends(Line("plain")).From.X, middle - 30, middle + 30);
        System.Windows.Input.Keyboard.Focus(e); e.CaretPosition = Line("plain").ContentEnd; Type(e, "\nnew"); e.UpdateLayout();
        Assert.InRange(Ends(Line("new")).From.X, middle - 30, middle + 60); Settle(); Assert.Equal(0, e.HorizontalOffset);
        int steps = 0; while (e.CanUndo && steps++ < 20) e.Undo();
        Settle(); Assert.Equal(xml, DocXml.Write(e.Read())); Near(start, Ends(Line("plain")).From.X, 1, "plain again");
        // A short one that gets long goes on at the right, with the window after it, and comes back
        e.CaretPosition = Line("middle").ContentEnd; Type(e, " " + longer[..50]); Settle(); Assert.Equal(0, e.HorizontalOffset);
        e.Selection.Text = longer; e.CaretPosition = e.Selection.End; Settle();
        var grown = Ends(Line("middle " + longer[..50] + longer)); Near(grown.From.Y, grown.To.Y, 1, "grown"); Assert.InRange(grown.From.X + e.HorizontalOffset, 0, 80);
        Assert.True(e.HorizontalOffset > 500); Assert.InRange(grown.To.X, 0, e.ActualWidth);
        while (e.CanUndo && steps++ < 200) e.Undo();
        Settle(); Assert.Equal(0, e.HorizontalOffset); Near(middle, Ends(Line("middle")).From.X, 1, "middle again");
        // Without long lines nothing can be scrolled sideways
        e.Load(new NoteDoc([Of("middle", ParaAlign.Center), Of("right", ParaAlign.Right)])); Settle();
        Near(middle, Ends(Line("middle")).From.X, 1, "alone"); Assert.InRange(e.ExtentWidth, e.ViewportWidth - 25, e.ViewportWidth + 1);
        w.Close();
    });

    [Fact]
    public void Markdown_signs_turn_into_formatting_while_typing() => Ui.Run(() =>
    {
        var e = Editor();
        Type(e, "# Title\nText\n- one\ntwo\n\nafter\n[] milk\nbread\n\n> said\n\nend\n```\ncode # 1\nmore\n\n\nout\n3. three\nfour");
        Assert.Equal("# Title\n\nText\n\n- one\n- two\n\nafter\n\n- [ ] milk\n- [ ] bread\n\n> said\n\nend\n\n```\ncode # 1\nmore\n```\n\nout\n\n3. three\n4. four", Md(e));
    });

    [Fact]
    public void Turned_off_the_signs_stay() => Ui.Run(() =>
    {
        var e = Editor();
        e.FormatAsTyped = false;
        Type(e, "# a\n- b");
        Assert.Equal("# a\n- b", Text(e));
    });

    [Fact]
    public void Undo_takes_formatting_back_in_one_step() => Ui.Run(() =>
    {
        var e = Editor();
        Type(e, "#");
        Type(e, " ");
        Assert.Equal(ParaKind.Heading1, e.KindHere);
        e.Undo();
        Assert.Equal("#", Text(e));
        Assert.Equal(ParaKind.Text, e.KindHere);
    });

    [Fact]
    public void Enter_in_the_middle_and_at_the_start_of_a_heading() => Ui.Run(() =>
    {
        var e = Editor("## One Two\n\nx");
        At(e, "One ");
        e.Enter(false);
        Assert.Equal("## One \n\n## Two\n\nx", Md(e));
        e = Editor("## One\n\nx");
        e.CaretPosition = e.Document.ContentStart;
        e.Enter(false);
        Assert.Equal([ParaKind.Text, ParaKind.Heading2, ParaKind.Text], e.Read().Blocks.Cast<Para>().Select(p => p.Kind));
    });

    [Fact]
    public void Backspace_first_takes_the_kind() => Ui.Run(() =>
    {
        var e = Editor("x\n# One");
        e.CaretPosition = e.AllParagraphs().Last().ContentStart;
        Assert.True(e.Back());
        Assert.Equal("x\nOne", Text(e));
        Assert.Equal(ParaKind.Text, e.KindHere);
        Assert.False(e.Back());
    });

    [Fact]
    public void Kinds_go_on_and_off() => Ui.Run(() =>
    {
        var e = Editor();
        e.Load(NoteDoc.FromText("a\nb\nc"));
        e.SelectAll();
        e.SetKind(ParaKind.Code);
        Assert.Equal("```\na\nb\nc\n```", Md(e));
        At(e, "b");
        e.SetKind(ParaKind.Text);
        Assert.Equal("a\nb\nc", Text(e).TrimEnd());
        Assert.DoesNotContain("code", DocXml.Write(e.Read()));
        e.Undo();
        Assert.Equal("```\na\nb\nc\n```", Md(e));
        e.Undo();
        Assert.Equal("a\nb\nc", Text(e));
        At(e, "a");
        e.SetKind(ParaKind.Heading1);
        e.SetKind(ParaKind.Text);
        Assert.Equal(DocXml.Write(NoteDoc.FromText("a\nb\nc")), DocXml.Write(e.Read()));
    });

    [Fact]
    public void Looks_go_on_and_off() => Ui.Run(() =>
    {
        var e = Editor();
        e.Load(NoteDoc.FromText("one two three"));
        var plain = DocXml.Write(e.Read());
        Select(e, "two");
        e.ToggleUnderline(); e.ToggleStrike(); e.SetInk("#E5484D"); e.SetHighlight("#66FFD600"); e.ToggleScript(true); e.ToggleCodeText();
        Assert.True(e.IsUnderlined && e.IsStruck);
        Assert.Contains("<r u=\"1\" s=\"1\" sc=\"1\" f=\"Consolas\" c=\"#E5484D\" h=\"#66FFD600\">two</r>", DocXml.Write(e.Read()));
        e.ToggleUnderline(); e.ToggleStrike(); e.SetInk(null); e.SetHighlight(null); e.ToggleScript(true); e.ToggleCodeText();
        Assert.Equal(plain, DocXml.Write(e.Read()));
        EditingCommands.ToggleBold.Execute(null, e);
        EditingCommands.ToggleItalic.Execute(null, e);
        Assert.Contains("***two***", Md(e));
        e.ClearFormatting();
        Assert.Equal(plain, DocXml.Write(e.Read()));
    });

    [Fact]
    public void Checklist_goes_on_and_off() => Ui.Run(() =>
    {
        var e = Editor();
        e.Load(NoteDoc.FromText("a\nb"));
        e.SelectAll();
        e.ToggleChecklist();
        Assert.Equal("☐ a\n☐ b", Text(e));
        e.SelectAll();
        e.ToggleChecklist();
        Assert.Equal("a\nb", Text(e));
    });

    [Theory]
    [InlineData("in|side", "X **y**", "inX **y**side")]
    [InlineData("in|side", "p1\n\np2", "inp1\n\np2\nside")]
    [InlineData("|", "# H\n\nt", "# H\n\nt")]
    [InlineData("|", "- a\n- b", "- a\n- b")]
    [InlineData("a|", "- x\n  1. y\n- z", "a\n\n- x\n  1. y\n- z")]
    [InlineData("a|b", "```\nc1\nc2\n```", "a\n\n```\nc1\nc2\n```\n\nb")]
    [InlineData("|b", "# H\n\nt", "# H\n\nt\nb")]
    [InlineData("a|b", "| A |\n| --- |\n| 1 |", "a\n\n| **A** |\n| --- |\n| 1 |\n\nb")]
    public void Pieces_go_in_where_the_caret_is(string at, string piece, string expected) => Ui.Run(() =>
    {
        var e = Editor();
        e.Load(NoteDoc.FromText(at.Replace("|", "")));
        e.CaretPosition = at.IndexOf('|') == 0 ? e.Document.ContentStart : new TextMap(e.Document).At(at.IndexOf('|'), true)!;
        var before = DocXml.Write(e.Read());
        e.Insert(MarkdownParser.Parse(piece));
        Assert.Equal(expected, Md(e).Trim());
        e.Undo();
        Assert.Equal(before, DocXml.Write(e.Read()));
    });

    [Fact]
    public void Everything_copied_can_be_pasted() => Ui.Run(() =>
    {
        var a = Editor(DocumentTests.Sample);
        var all = DocXml.Write(a.Read());
        a.SelectAll();
        var data = new DataObject();
        // What the clipboard would hold, without touching the user's
        data.SetData(NoteEditor.ClipboardFormat, DocXml.Write(DocReader.Read(a.Selection, a.Document, a.Look)));
        var b = Editor();
        b.Paste(data);
        Assert.Equal(all, DocXml.Write(b.Read()));

        var part = new TextRange(new TextMap(a.Document).At(10, false), new TextMap(a.Document).At(20, true));
        Assert.Equal(part.Text.Replace("\r\n", "\n"), PlainText.Write(DocReader.Read(part, a.Document, a.Look)));

        var html = new DataObject();
        html.SetData(DataFormats.Html, HtmlWriter.ForClipboard("<h2>É</h2><ul><li>x</li></ul>"));
        html.SetData(DataFormats.UnicodeText, "plain");
        var c = Editor();
        c.Paste(html);
        Assert.Equal("## É\n\n- x", Md(c).Trim());

        var text = new DataObject();
        text.SetData(DataFormats.UnicodeText, "l1\r\n\r\nl3\r\n");
        c = Editor();
        c.Paste(text);
        Assert.Equal("l1\n\nl3\n", Text(c));

        var code = Editor("```\nab\n```");
        At(code, "a");
        code.Paste(text);
        Assert.Equal("```\nal1\n\nl3\nb\n```", Md(code));
    });

    [Fact]
    public void Pictures_can_be_put_in_sized_deleted_and_undone() => Ui.Run(() =>
    {
        var e = Editor("text");
        At(e, "te");
        var para = new Para();
        para.Inlines.Add(new ImageInline { Id = e.ItemOf(FakeImages.Dot)!.Id });
        e.Insert(new NoteDoc([para])); // as they come with text from a web page
        Assert.Single(e.Read().Images());
        var image = (Image)e.AllParagraphs().SelectMany(p => p.Inlines).OfType<InlineUIContainer>().Single().Child;
        e.SizeImage(image, 40);
        Assert.Equal(40, Assert.Single(e.Read().Images()).Width);
        e.SelectAll();
        e.Selection.Text = "";
        Assert.Empty(e.Read().Images());
        e.Undo();
        Assert.Equal(40, Assert.Single(e.Read().Images()).Width);
        Assert.NotNull(((Image)e.AllParagraphs().SelectMany(p => p.Inlines).OfType<InlineUIContainer>().Single().Child).Source);
        e.Undo();
        Assert.Equal(16, Math.Max(16, Assert.Single(e.Read().Images()).Width));
        e.Undo();
        Assert.Equal("text", Text(e));
    });

    [Fact]
    public void Tables_can_be_changed() => Ui.Run(() =>
    {
        var e = Editor("a");
        At(e, "a");
        e.InsertTable(2, 2);
        Assert.NotNull(e.CellHere);
        Type(e, "one");
        e.AddRow(); e.AddColumn();
        var t = e.Read().Blocks.OfType<TableBlock>().Single();
        Assert.Equal((3, 3), (t.Rows.Count, t.Rows[0].Count));
        Assert.Equal("one", PlainText.Text((Para)t.Rows[0][0].Blocks[0]));
        e.DeleteColumn();
        Assert.Equal(2, e.Read().Blocks.OfType<TableBlock>().Single().Rows[0].Count);
        e.CaretPosition = ((Table)e.Document.Blocks.First(b => b is Table)).RowGroups[0].Rows[1].Cells[0].ContentStart;
        e.DeleteRow();
        Assert.Equal(2, e.Read().Blocks.OfType<TableBlock>().Single().Rows.Count);
    });

    [Fact]
    public void Links_can_be_made_changed_and_removed() => Ui.Run(() =>
    {
        var e = Editor("see this page");
        Select(e, "this");
        e.SetLink("https://example.com");
        Assert.Equal("see [this](https://example.com) page", Md(e));
        At(e, "thi");
        e.SetLink("https://example.org");
        Assert.Equal("see [this](https://example.org) page", Md(e));
        e.SetLink(null);
        Assert.Equal("see this page", Md(e));
        Assert.Equal("https://example.com", Views.LinkWindow.Whole("example.com"));
        Assert.Equal("mailto:a@example.com", Views.LinkWindow.Whole("a@example.com"));
        Assert.Null(Views.LinkWindow.Whole("javascript:alert(1)"));
        Assert.Null(Views.LinkWindow.Whole(@"file://c/windows"));
    });

    [Fact]
    public void Search_finds_across_formatting() => Ui.Run(() =>
    {
        var e = Editor("One **tw**o one\n\n- lone one");
        var map = new TextMap(e.Document);
        Assert.Equal(4, TextMap.Find(map.Text, "one", false, false).Count);
        Assert.Equal(3, TextMap.Find(map.Text, "one", false, true).Count);
        Assert.Equal(3, TextMap.Find(map.Text, "one", true, false).Count);
        var (at, length) = TextMap.Find(map.Text, "two", false, false).Single();
        Assert.Equal("two", new TextRange(map.At(at, false), map.At(at + length, true)).Text);
    });

    [Fact]
    public void Zoom_and_wrapping() => Ui.Run(() =>
    {
        var e = Editor("alpha\n\n" + string.Join(" ", Enumerable.Repeat("word", 200)) + " last");
        var plain = new TextMap(e.Document).At(3, false)!.GetCharacterRect(LogicalDirection.Forward);
        e.Zoom = 2;
        Ui.Pump();
        var zoomed = new TextMap(e.Document).At(3, false)!.GetCharacterRect(LogicalDirection.Forward);
        Assert.InRange(zoomed.X, plain.X * 2 - 2, plain.X * 2 + 2);
        Assert.InRange(zoomed.Height, plain.Height * 2 - 2, plain.Height * 2 + 2);
        // The place under a point is the place that is drawn there
        var hit = e.GetPositionFromPoint(new Point(zoomed.X + 1, zoomed.Y + zoomed.Height / 2), false);
        Assert.Equal(3, new TextRange(e.Document.ContentStart, hit).Text.Length);
        e.Zoom = 1;
        e.Wrap = false;
        Ui.Pump();
        double top = new TextMap(e.Document).At(8, false)!.GetCharacterRect(LogicalDirection.Forward).Top, end = e.Document.ContentEnd.GetCharacterRect(LogicalDirection.Backward).Top;
        Assert.Equal(top, end, 1);
        Assert.InRange(e.ExtentWidth, 3000, 12000);
        e.Wrap = true;
        Ui.Pump();
        Assert.True(e.ExtentWidth < 720);
    });

    [Fact]
    public void Another_font_changes_only_text_without_its_own() => Ui.Run(() =>
    {
        var e = Editor("# H\n\nplain");
        var before = DocXml.Write(e.Read());
        e.SetLook(new NoteLook("Georgia", 14));
        Assert.Equal(before, DocXml.Write(e.Read()));
        Assert.Equal("Georgia", NoteStyles.NameOf(e.AllParagraphs().Last().FontFamily));
    });
}
