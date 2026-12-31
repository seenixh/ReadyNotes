using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ReadyNotes.Documents;
using ReadyNotes.Editing;
using ReadyNotes.Services;
using ReadyNotes.Views;

namespace ReadyNotes.Tests;

/// <summary>Where in its cell a text is: across and from top to bottom, on the screen, on paper and in other programs.</summary>
public class CellAlignTests
{
    // In each row one cell is higher than the others
    private const string High = "above\n\n| a | one<br>two<br>three<br>four | c |\n| --- | --- | --- |\n| d | e | f<br>g<br>h |\n| i | j | k |\n\nbelow";

    private static NoteEditor Editor(string markdown = High) => Editor(MarkdownParser.Parse(markdown));

    private static NoteEditor Editor(NoteDoc doc, double wide = 700, FakeImages? images = null)
    {
        var e = new NoteEditor(images ?? new FakeImages(), NoteLook.Default) { Numbered = true };
        e.Load(doc);
        new Window { Content = e, Width = wide, Height = 700, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual }.Show();
        Ui.Pump();
        Keyboard.Focus(e);
        return e;
    }

    private static Table Table(NoteEditor e) => e.Document.Blocks.OfType<Table>().Single();
    private static List<TableCell> Cells(NoteEditor e) => Table(e).RowGroups[0].Rows.SelectMany(r => r.Cells).ToList();
    private static string Words(TableCell c) => string.Join("+", Places.Paragraphs(c.Blocks).Select(p => new TextRange(p.ContentStart, p.ContentEnd).Text));
    private static TableCell Cell(NoteEditor e, string words) => Cells(e).First(c => Words(c).StartsWith(words));
    private static void In(NoteEditor e, string words) => e.CaretPosition = Cell(e, words).ContentStart.GetInsertionPosition(LogicalDirection.Forward);
    private static void Select(NoteEditor e, string from, string to) => e.Selection.Select(Cell(e, from).ContentStart.GetInsertionPosition(LogicalDirection.Forward), Cell(e, to).ContentEnd.GetInsertionPosition(LogicalDirection.Backward));
    private static string Xml(NoteEditor e) => DocXml.Write(e.Read());
    private static Rect First(TableCell c) => c.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetCharacterRect(LogicalDirection.Forward);
    private static Rect Last(TableCell c) => c.ContentEnd.GetInsertionPosition(LogicalDirection.Backward).GetCharacterRect(LogicalDirection.Backward);
    private static double Below(NoteEditor e) => e.AllParagraphs().Last().ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetCharacterRect(LogicalDirection.Forward).Top + e.VerticalOffset * e.Zoom;

    // Where every row begins: that of its cell which is at the top
    private static List<double> Tops(NoteEditor e) => Table(e).RowGroups[0].Rows.Select(r => r.Cells.Select(c => First(c).Top + e.VerticalOffset * e.Zoom - (c.Padding.Top - NoteStyles.InCells.Top) * e.Zoom).Min()).Append(Below(e)).ToList();

    // The free room above and below what a cell holds, without the usual room around text
    private static (double Above, double Below) Free(NoteEditor e, TableCell cell)
    {
        var tops = Tops(e);
        var place = TablePlaces.Of(Table(e).RowGroups[0].Rows.Select(r => (IEnumerable<TableCell>)r.Cells).ToList(), c => (c.RowSpan, c.ColumnSpan)).Single(p => p.Cell == cell);
        return (First(cell).Top + e.VerticalOffset * e.Zoom - tops[place.Row], tops[place.Below] - Last(cell).Bottom - e.VerticalOffset * e.Zoom);
    }

    // How far below a text the next row begins when there is no free room; a little less in the last row, because the text after a table stands closer
    private static double Usual(NoteEditor e, string highest) => Free(e, Cell(e, highest)).Below;

    private static void CheckPlace(NoteEditor e, string words, string highest, CellAlign align)
    {
        Ui.Pump();
        var (above, below) = Free(e, Cell(e, words));
        below -= Usual(e, highest);
        double all = above + below;
        Assert.True(all > 10, $"{words}: only {all} free");
        Assert.Equal(align switch { CellAlign.Top => 0, CellAlign.Middle => all / 2, _ => all }, above, 1.1 * e.Zoom);
    }

    private static void SameHeights(List<double> before, NoteEditor e)
    {
        Ui.Pump();
        var now = Tops(e);
        Assert.Equal(before.Count, now.Count);
        for (int i = 0; i < now.Count; i++) Assert.Equal(before[i], now[i], 0.6);
    }

    [Fact]
    public void A_text_is_put_in_its_place_and_can_be_undone() => Ui.Run(() =>
    {
        var e = Editor();
        var before = Xml(e);
        var heights = Tops(e);
        int changes = 0;
        e.TextChanged += (_, _) => changes++;
        e.AlignCells(ParaAlign.Center, CellAlign.Middle); // the caret isn't in the table
        Assert.Equal((before, false, 0), (Xml(e), e.CanUndo, changes));

        In(e, "a"); double left = First(Cell(e, "a")).Left;
        Assert.Equal((ParaAlign.Left, CellAlign.Top), (e.AcrossHere, e.DownHere));
        e.AlignCells(null, CellAlign.Middle); CheckPlace(e, "a", "one", CellAlign.Middle); SameHeights(heights, e);
        Assert.Equal((ParaAlign.Left, CellAlign.Middle), (e.AcrossHere, e.DownHere)); Assert.True(changes > 0); // so it is saved
        Assert.Equal(left, First(Cell(e, "a")).Left, 0.5);
        var middle = Xml(e); Assert.Contains("va=\"Middle\"", middle);
        e.AlignCells(null, CellAlign.Bottom); CheckPlace(e, "a", "one", CellAlign.Bottom); SameHeights(heights, e);
        // Horizontally: in the middle between the left edges of the columns
        e.AlignCells(ParaAlign.Center, null); Ui.Pump();
        double column = First(Cell(e, "one")).Left - left; // both begin at the left of their cells
        Assert.Equal(left + column / 2 - 7, First(Cell(e, "a")).Left + 4, 6.0);
        Assert.Equal((ParaAlign.Center, CellAlign.Bottom), (e.AcrossHere, e.DownHere));
        e.AlignCells(ParaAlign.Right, CellAlign.Top); Ui.Pump(); Assert.InRange(First(Cell(e, "a")).Left - left, column - 35, column - 14); CheckPlace(e, "a", "one", CellAlign.Top);
        Assert.False(NoteStyles.HasMoreRoom(Cell(e, "a")));
        SameHeights(heights, e);
        // Each step back, and nothing else to undo: the room above the text isn't one
        Assert.True(e.Undo()); CheckPlace(e, "a", "one", CellAlign.Bottom); Assert.Equal(ParaAlign.Center, DocReader.Align(Places.Paragraphs(Cell(e, "a").Blocks).Single().TextAlignment));
        Assert.True(e.Undo()); Assert.True(e.Undo()); Ui.Pump(); Assert.Equal(middle, Xml(e)); CheckPlace(e, "a", "one", CellAlign.Middle);
        Assert.True(e.Undo()); Ui.Pump(); Assert.Equal(before, Xml(e)); Assert.False(e.CanUndo); CheckPlace(e, "a", "one", CellAlign.Top);
        Assert.True(e.Redo()); Assert.Equal(middle, Xml(e)); CheckPlace(e, "a", "one", CellAlign.Middle);

        // All lines in several cells at once
        Select(e, "a", "f"); Assert.Null(e.DownHere); e.AlignCells(ParaAlign.Center, CellAlign.Middle);
        Assert.Equal((ParaAlign.Center, CellAlign.Middle), (e.AcrossHere, e.DownHere));
        foreach (var words in new[] { "a", "c" }) CheckPlace(e, words, "one", CellAlign.Middle);
        foreach (var words in new[] { "d", "e" }) CheckPlace(e, words, "f", CellAlign.Middle);
        Assert.All(Cells(e).Take(6).SelectMany(c => Places.Paragraphs(c.Blocks)), p => Assert.Equal(TextAlignment.Center, p.TextAlignment));
        Assert.All(Cells(e).Skip(6).SelectMany(c => Places.Paragraphs(c.Blocks)), p => Assert.Equal(TextAlignment.Left, p.TextAlignment));
        SameHeights(heights, e);
        // Read again it is the same, and a note that can't be written stays as it is
        var saved = Xml(e);
        var other = Editor(DocXml.Read(saved)); Assert.Equal(saved, Xml(other)); CheckPlace(other, "a", "one", CellAlign.Middle); Assert.False(other.CanUndo);
        other.IsReadOnly = true; In(other, "a"); other.AlignCells(ParaAlign.Right, CellAlign.Bottom); Assert.Equal(saved, Xml(other));
        Assert.Equal(CellAlign.Top, ((TableBlock)DocXml.Read("<note><t><tr><td va=\"Zigzag\"><p/></td></tr></t></note>").Blocks[0]).Rows[0][0].Align);
    });

    [Fact]
    public void It_stays_in_its_place_when_the_row_changes() => Ui.Run(() =>
    {
        var e = Editor();
        var window = Window.GetWindow(e);
        In(e, "a"); e.AlignCells(null, CellAlign.Middle); In(e, "c"); e.AlignCells(null, CellAlign.Bottom); In(e, "d"); e.AlignCells(ParaAlign.Center, CellAlign.Middle);
        void Check() { CheckPlace(e, "a", "one", CellAlign.Middle); CheckPlace(e, "c", "one", CellAlign.Bottom); CheckPlace(e, "d", "f", CellAlign.Middle); }
        Check();
        double first = First(Cell(e, "a")).Top;
        // Writing makes the row higher
        void More(string cell, string words = "") { var end = Cell(e, cell).ContentEnd.GetInsertionPosition(LogicalDirection.Backward); if (words.Length > 0) end.InsertTextInRun(words); else end.InsertParagraphBreak(); }
        More("one", " and more"); More("one"); More("one"); Check();
        Assert.True(First(Cell(e, "a")).Top > first + 15);
        More("f", string.Concat(Enumerable.Repeat(" many words", 20))); Check();
        // Another window, larger letters, long lines
        foreach (double wide in new[] { 420d, 1100, 700 }) { window.Width = wide; Ui.Pump(); Check(); }
        e.Zoom = 1.7; Check(); e.Zoom = 0.6; Check(); e.Zoom = 1; Check();
        e.Wrap = false; Ui.Wait(60); Check(); e.Wrap = true; Ui.Wait(60); Check();
        e.SetLook(e.Look with { Size = 17 }); Check(); Assert.False(e.CanUndo); // it was put in anew
        In(e, "a"); e.SetTableLook(l => l with { Width = 5 }); Check();
        // The highest cell goes, and with it the free room
        var before = Xml(e);
        In(e, "one"); e.DeleteColumn(); Ui.Pump(); Assert.Equal(0, First(Cell(e, "a")).Top - First(Cell(e, "c")).Top, 0.6); Assert.False(NoteStyles.HasMoreRoom(Cell(e, "a")));
        e.Undo(); Check(); Assert.Equal(before, Xml(e));
        In(e, "a"); e.DeleteTable(); Ui.Pump(); e.Undo(); Check(); Assert.Equal(before, Xml(e));
        // The last words of a cell go, and new ones come
        In(e, "a"); e.SelectAll(); e.Selection.Select(Cell(e, "a").ContentStart, Cell(e, "a").ContentEnd); e.Selection.Text = "a new"; Check();
        // While it can't be seen nothing is done, and all of it when it can
        e.Visibility = Visibility.Collapsed; Ui.Pump(); More("one"); e.Visibility = Visibility.Visible; Check();
        window.Close();
    });

    // What a cell holds is as high as looked up, so that the row stays as high as it was: with everything a cell can hold
    [Fact]
    public void A_row_stays_as_high_as_it_was_whatever_is_in_it() => Ui.Run(() =>
    {
        var images = new FakeImages();
        var draw = new DrawingVisual();
        using (var d = draw.RenderOpen()) d.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 60, 90));
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(60, 90, 96, 96, PixelFormats.Pbgra32); bitmap.Render(draw);
        var id = images.Add(DocReader.Png(bitmap));
        static Para P(string t, ParaKind k = ParaKind.Text, double size = 0) { var p = new Para { Kind = k }; p.Add(t, new TextFormat { Size = size, Bold = p.IsHeading }); return p; }
        Para Picture(string before) { var p = new Para(); p.Add(before, default); p.Inlines.Add(new ImageInline { Id = id, Width = 60 }); return p; }
        static Para Mixed() { var p = P("small and "); p.Add("LARGE", new TextFormat { Size = 30 }); p.Add(" words", default); return p; }
        static Para Broken() { var p = P("line"); p.Inlines.Add(new BreakInline()); p.Inlines.Add(new BreakInline()); return p; }
        static ListBlock List(bool end) { var l = new ListBlock { Marker = ListMarker.Decimal }; l.Items.Add([P("one")]); l.Items.Add(end ? [P("two"), P("more")] : [P("two")]); return l; }
        static TableBlock Inner() { var t = (TableBlock)MarkdownParser.Parse("| x | y<br>z |\n| --- | --- |\n| z | u |").Blocks[0]; t.Look = new TableLook(3); t.Rows[0][0].Align = CellAlign.Bottom; return t; }
        var kinds = new Func<NoteBlock[]>[] { () => [P("a")], () => [P("a"), P("b")], () => [P("a", size: 30)], () => [P("Head", ParaKind.Heading1)], () => [P("Head", ParaKind.Heading2), P("x")], () => [P("x"), P("code", ParaKind.Code)], () => [P("quote", ParaKind.Quote)],
            () => [P("x"), new Para { Kind = ParaKind.Rule }], () => [Picture("")], () => [Picture("words beside "), P("x")], () => [List(false)], () => [P("list"), List(true)], () => [Mixed()], () => [Broken()], () => [Inner(), new Para()], () => [P(string.Join(" ", Enumerable.Repeat("many words", 9)))], () => [new Para()] };
        var random = new Random(5);
        for (int round = 0; round < 14; round++)
        {
            var t = new TableBlock { Look = new TableLook(random.Next(1, 5), null, (TableLines)random.Next(5)) };
            for (int r = 0; r < 4; r++) t.Rows.Add(Enumerable.Range(0, 3).Select(_ => { var c = new TableCellBlock(); c.Blocks.AddRange(kinds[random.Next(kinds.Length)]()); return c; }).ToList());
            var e = Editor(new NoteDoc([P("above"), t, P("below")]), 760, images);
            // Some cells over several rows or columns
            var cells = Cells(e);
            void Merge(TableCell a, TableCell b) { e.Selection.Select(a.ContentStart.GetInsertionPosition(LogicalDirection.Forward), b.ContentEnd.GetInsertionPosition(LogicalDirection.Backward)); if (e.CanMerge) e.MergeCells(); }
            if (round % 3 == 1) Merge(cells[0], cells[3]);
            if (round % 3 == 2) { Merge(cells[4], cells[8]); Merge(cells[0], cells[1]); }
            Ui.Pump();
            double below = Below(e);
            foreach (var align in new[] { CellAlign.Bottom, CellAlign.Middle })
            {
                foreach (var c in Cells(e)) { e.CaretPosition = c.ContentStart.GetInsertionPosition(LogicalDirection.Forward); if (random.Next(4) > 0) e.AlignCells(null, align); }
                Ui.Pump();
                Assert.Equal(below, Below(e), 0.6);
            }
            e.CaretPosition = Cells(e)[0].ContentStart.GetInsertionPosition(LogicalDirection.Forward);
            Assert.True(CellRoom.Tables(e.Document.Blocks).SelectMany(x => x.RowGroups[0].Rows).SelectMany(r => r.Cells).Count(NoteStyles.HasMoreRoom) > 2, $"round {round}");
            Window.GetWindow(e).Close();
        }
    });

    [Fact]
    public void Cells_over_several_rows_and_new_cells() => Ui.Run(() =>
    {
        var e = Editor("above\n\n| a | b | c |\n| --- | --- | --- |\n| d | e | f |\n| g | h | i |\n\nbelow");
        In(e, "a"); e.SplitCell(1, 2); // beside it b and c reach over two rows
        In(e, "b"); e.AlignCells(ParaAlign.Center, CellAlign.Middle); CheckPlace(e, "b", "a", CellAlign.Middle);
        In(e, "c"); e.AlignCells(ParaAlign.Right, CellAlign.Bottom); CheckPlace(e, "c", "a", CellAlign.Bottom);
        // The rows a cell reached over are apart when it goes away
        e = Editor("| a | b |\n| --- | --- |\n| c | d |\n");
        Select(e, "b", "d"); e.AlignCells(null, CellAlign.Middle); Select(e, "a", "c"); e.MergeCells(); for (int i = 0; i < 4; i++) e.CaretPosition = e.CaretPosition.InsertParagraphBreak();
        Ui.Pump(); Assert.True(Cell(e, "d").Padding.Top > 20); e.DeleteColumn(); Ui.Pump(); Assert.Equal(NoteStyles.InCells, Cell(e, "d").Padding);
        e = Editor("above\n\n| a | b | c |\n| --- | --- | --- |\n| d | e | f |\n| g | h | i |\n\nbelow");
        In(e, "a"); e.SplitCell(1, 2); In(e, "b"); e.AlignCells(ParaAlign.Center, CellAlign.Middle);
        // Parts of a cell are like it was
        In(e, "b"); e.SplitCell(2, 1);
        var parts = e.Read().Blocks.OfType<TableBlock>().Single().Rows[0];
        Assert.Equal((CellAlign.Middle, ParaAlign.Center, CellAlign.Middle, ParaAlign.Center), (parts[1].Align, ((Para)parts[1].Blocks[0]).Align, parts[2].Align, ((Para)parts[2].Blocks[0]).Align));

        // A centered column goes on in a new row, and a centered first row in a new column; one centered row isn't repeated
        e = Editor("| a | b |\n| --- | --- |\n| c | d |\n");
        In(e, "b"); e.AlignCells(ParaAlign.Center, CellAlign.Middle); In(e, "d"); e.AlignCells(ParaAlign.Center, CellAlign.Middle); e.AddRow();
        string Aligned() => string.Join("/", e.Read().Blocks.OfType<TableBlock>().Single().Rows.Select(r => string.Concat(r.Select(c => (c.Align, NoteDoc.Paras(c.Blocks).All(p => p.Align == ParaAlign.Center)) switch { (CellAlign.Middle, true) => 'x', (CellAlign.Top, false) => '-', _ => '?' }))));
        Assert.Equal("-x/-x/-x", Aligned());
        e = Editor("| a | b |\n| --- | --- |\n| c | d |\n");
        Select(e, "a", "b"); e.AlignCells(ParaAlign.Center, CellAlign.Middle); In(e, "b"); e.AddColumn(); Assert.Equal("xxx/---", Aligned());
        In(e, "a"); e.AddRow(); Assert.Equal("xxx/---/---", Aligned());
    });

    [Fact]
    public void The_numbers_beside_the_note_stay_right() => Ui.Run(() =>
    {
        var e = Editor();
        void Numbers()
        {
            for (int tries = 0; ; tries++)
            {
                Ui.Pump(); Ui.Wait(40);
                var shown = e.Numbers!.Shown;
                bool right = shown.Count == 11 && shown.Select(s => s.Number).SequenceEqual(Enumerable.Range(1, 11)) && Enumerable.Range(1, 10).All(i => shown[i].Top >= shown[i - 1].Bottom - 2.1)
                    && Places.Paragraphs(Cell(e, "one").Blocks).Select((p, i) => Math.Abs(p.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetCharacterRect(LogicalDirection.Forward).Top - shown[i + 1].Top) < 1.5).All(x => x);
                if (right) return;
                Assert.True(tries < 20, string.Join(", ", shown.Select(s => $"{s.Number} at {s.Top:0}")));
            }
        }
        Numbers();
        In(e, "a"); e.AlignCells(null, CellAlign.Bottom); Numbers();
        Select(e, "a", "f"); e.AlignCells(ParaAlign.Center, CellAlign.Middle); Numbers();
        // A mark stays with its line
        In(e, "a"); e.ToggleMark(e.RowHere); e.AlignCells(null, CellAlign.Top); Numbers(); Assert.Single(e.Marks());
    });

    [Fact]
    public void Paper_and_other_programs_get_it_too() => Ui.Run(() =>
    {
        var e = Editor();
        Select(e, "a", "one"); e.AlignCells(ParaAlign.Center, null); In(e, "a"); e.AlignCells(null, CellAlign.Middle); In(e, "c"); e.AlignCells(ParaAlign.Right, CellAlign.Bottom);
        var doc = e.Read();

        var html = HtmlWriter.Fragment(doc, new FakeImages());
        Assert.Contains("vertical-align:middle;", html); Assert.Contains("vertical-align:bottom;", html);
        var back = HtmlParser.Parse(html, new FakeImages()).Blocks.OfType<TableBlock>().Single();
        Assert.Equal([CellAlign.Middle, CellAlign.Top, CellAlign.Bottom], back.Rows[0].Select(c => c.Align));
        Assert.Equal([ParaAlign.Center, ParaAlign.Center, ParaAlign.Right], back.Rows[0].Select(c => ((Para)c.Blocks[0]).Align));
        Assert.Equal([CellAlign.Middle, CellAlign.Bottom], HtmlParser.Parse("<table><tr valign='middle'><td>x</td><td style='vertical-align: bottom'>y</td></tr></table>", new FakeImages()).Blocks.OfType<TableBlock>().Single().Rows[0].Select(c => c.Align));

        using (var zip = new System.IO.Compression.ZipArchive(new MemoryStream(WordWriter.Write(doc, "x", NoteLook.Default, new FakeImages(), PageSetup.Original))))
        using (var reader = new StreamReader(zip.GetEntry("word/document.xml")!.Open()))
        {
            var word = reader.ReadToEnd();
            Assert.Contains("<w:vAlign w:val=\"center\"", word); Assert.Contains("<w:vAlign w:val=\"bottom\"", word); Assert.Equal(2, word.Split("<w:vAlign").Length - 1);
        }

        var rich = System.Text.Encoding.Latin1.GetString(Exporter.Rtf(doc, NoteLook.Default, new FakeImages()));
        Assert.Equal((2, 2), (rich.Split(@"\clvertalc").Length - 1, rich.Split(@"\clvertalb").Length - 1));
        Assert.True(rich.IndexOf(@"\clvertalc", StringComparison.Ordinal) < rich.IndexOf(@"\clvertalb", StringComparison.Ordinal));

        // Also with merged cells and when the words look like signs, and it can still be read
        In(e, "d"); e.CaretPosition.InsertTextInRun(@"\clvertalt \trowd "); Select(e, "a", @"\clv"); e.MergeCells(); e.AlignCells(null, CellAlign.Bottom);
        var joined = Exporter.Rtf(e.Read(), NoteLook.Default, new FakeImages()); rich = System.Text.Encoding.Latin1.GetString(joined);
        Assert.Equal(2 * 2 + 2, rich.Split(@"\clvertalb").Length - 1);
        Assert.Contains(@"\clvertalt \trowd d", PlainText.Write(Exporter.FromRtf(joined, NoteLook.Default, new FakeImages())));
        // With a table in a cell it stays readable too
        var inner = new TableCellBlock { Align = CellAlign.Middle }; inner.Blocks.AddRange([MarkdownParser.Parse("| x | y |\n| --- | --- |\n| z | u |").Blocks[0], new Para()]);
        var outer = new TableBlock(); outer.Rows.Add([inner, new TableCellBlock { Blocks = { Para.Of("beside") } }]);
        Assert.Contains("beside", PlainText.Write(Exporter.FromRtf(Exporter.Rtf(new NoteDoc([outer, new Para()]), NoteLook.Default, new FakeImages()), NoteLook.Default, new FakeImages())));

        // In Markdown whole columns are aligned
        var marked = MarkdownParser.Parse("| a | b | c |\n|:---|:---:|---:|\n| d | e | f |");
        Assert.Equal([ParaAlign.Left, ParaAlign.Center, ParaAlign.Right], ((TableBlock)marked.Blocks[0]).Rows[1].Select(c => ((Para)c.Blocks[0]).Align));
        Assert.Contains("| --- | :---: | ---: |", MarkdownWriter.Write(marked));
        Assert.Contains("| --- | --- | --- |", MarkdownWriter.Write(MarkdownParser.Parse(High)));

        // On a page the words are at the same places as in the window
        var pages = new NotePages(doc, "x", NoteLook.Default, new FakeImages(), PageSetup.Original, new Size(816, 1056), new PrintSetup());
        using var page = pages.GetPage(0);
        var table = ((FlowDocument)pages.Source).Blocks.OfType<Table>().Single().RowGroups[0].Rows[0];
        var on = (IContentHost)typeof(NotePages).GetField("_pages", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(pages)!.GetType().GetMethod("GetPage", [typeof(int)])!.Invoke(((IDocumentPaginatorSource)pages.Source).DocumentPaginator, [0])!;
        double Top(int cell, bool last = false) { var p = Places.Paragraphs(table.Cells[cell].Blocks).ToList(); return on.GetRectangles((last ? p[^1] : p[0]).Inlines.FirstInline)[0].Top; }
        Assert.Equal((Top(1) + Top(1, true)) / 2, Top(0), 1.1); Assert.Equal(Top(1, true), Top(2), 1.1);
    });

    // Rows that begin near the end of a page: every word is on paper once, wherever the page ends
    [Fact]
    public void Nothing_is_lost_where_a_page_ends() => Ui.Run(() =>
    {
        foreach (var align in new[] { CellAlign.Middle, CellAlign.Bottom })
            for (int lines = 28; lines <= 48; lines += 2)
            {
                var doc = MarkdownParser.Parse(string.Concat(Enumerable.Range(0, lines).Select(i => $"line{i}\n\n")) + "\n" + High.Replace("d | e", "delta | echo") + "\n\n| tall | " + string.Join("<br>", Enumerable.Range(0, 60).Select(i => "t" + i)) + " |\n| --- | --- |\n| z | y |\n\nend");
                foreach (var c in NoteDoc.Cells(doc.Blocks)) c.Align = align;
                var pages = new NotePages(doc, "x", NoteLook.Default, new FakeImages(), PageSetup.Original, new Size(816, 1056), new PrintSetup(), draws: false);
                var flow = (FlowDocument)pages.Source;
                var paginator = ((IDocumentPaginatorSource)flow).DocumentPaginator;
                var hosts = Enumerable.Range(0, pages.PageCount).Select(i => (IContentHost)paginator.GetPage(i)).ToList();
                foreach (var p in Places.Paragraphs(flow.Blocks).Where(p => p.Inlines.FirstInline is Run { Text.Length: > 0 }))
                {
                    var boxes = hosts.SelectMany((h, i) => h.GetRectangles(p.Inlines.FirstInline).Select(b => (Page: i, b))).Where(x => x.b.Width > 0).ToList();
                    Assert.True(boxes.Count == 1 && boxes[0].b.Top > 20 && boxes[0].b.Bottom < 1040, $"{align}, {lines} lines: {((Run)p.Inlines.FirstInline).Text} at {string.Join(" and ", boxes)}");
                }
            }
    });

    [Fact]
    public void The_menus_have_it() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("new");
        var e = app.Window.Page!.Editor;
        e.Insert(MarkdownParser.Parse(High)); Ui.Pump();
        static string Name(MenuItem m) => m.Header as string is { } text ? text.Replace("_", "") : System.Windows.Automation.AutomationProperties.GetName(m);
        // The right-click menu has it at hand, and the Table menu at the top too
        MenuItem Right()
        {
            var opening = (ContextMenuEventArgs)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(ContextMenuEventArgs));
            foreach (var f in typeof(ContextMenuEventArgs).GetFields(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Where(f => f.FieldType == typeof(double))) f.SetValue(opening, -1.0); // by keyboard
            typeof(MainWindow).GetMethod("EditorMenuOpening", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(app.Window, [e, opening]);
            return e.ContextMenu.Items.OfType<MenuItem>().FirstOrDefault(m => Name(m) == "Cell alignment")!;
        }
        MenuItem Top()
        {
            var menu = (MenuItem)app.Window.FindName("TableMenu");
            menu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent, menu));
            return menu.Items.OfType<MenuItem>().Single(m => Name(m) == "Cell alignment");
        }
        foreach (var open in new Func<MenuItem>[] { Right, Top })
        {
            void Pick(string choice) { In(e, "a"); var item = open().Items.OfType<MenuItem>().Single(m => Name(m) == choice); item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item)); Ui.Pump(); }
            string On() { In(e, "a"); return string.Join(", ", open().Items.OfType<MenuItem>().Where(m => m.IsChecked).Select(Name)); }
            Assert.Equal("Left, Top", On());
            Pick("Center horizontally"); Assert.Equal("Center horizontally, Top", On());
            Assert.True(((System.Windows.Controls.Primitives.ToggleButton)app.Window.FindName("CenterButton")).IsChecked);
            Pick("Center vertically"); Assert.Equal("Center horizontally, Center vertically, Center both ways", On()); CheckPlace(e, "a", "one", CellAlign.Middle);
            Pick("Right"); Pick("Bottom"); Assert.Equal("Right, Bottom", On()); CheckPlace(e, "a", "one", CellAlign.Bottom);
            Pick("Center both ways"); Assert.Equal((ParaAlign.Center, CellAlign.Middle), (e.AcrossHere, e.DownHere));
            app.Window.SaveEverything(); Assert.Equal(Xml(e), DocXml.Write(app.Work.Read(app.Window.Page.Note)));
            Pick("Left"); Pick("Top");
        }
        // Outside a table it isn't there
        e.CaretPosition = e.AllParagraphs().First().ContentStart; Assert.Null(Right()); Assert.False(Top().IsEnabled);
    });
}
