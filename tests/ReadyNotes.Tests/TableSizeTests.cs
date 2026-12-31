using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using ReadyNotes.Documents;
using ReadyNotes.Editing;
using ReadyNotes.Services;

namespace ReadyNotes.Tests;

/// <summary>Columns and rows made wider and higher by dragging the lines of a table.</summary>
public class TableSizeTests
{
    private const string Three = "above\n\n| a | b | c |\n| --- | --- | --- |\n| d | e | f |\n| g | h | i |\n\nbelow";

    private static NoteEditor Editor(string markdown = Three, double wide = 700) => Editor(MarkdownParser.Parse(markdown), wide);

    private static NoteEditor Editor(NoteDoc doc, double wide = 700)
    {
        var e = new NoteEditor(new FakeImages(), NoteLook.Default) { Numbered = true };
        e.Load(doc);
        new Window { Content = e, Width = wide, Height = 700, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual }.Show();
        Ui.Pump();
        Keyboard.Focus(e);
        return e;
    }

    private static Table Table(NoteEditor e) => CellRoom.Tables(e.Document.Blocks).First();
    private static List<TableRow> Rows(NoteEditor e) => [.. Table(e).RowGroups[0].Rows];
    private static List<TableCell> Cells(NoteEditor e) => CellRoom.Tables(e.Document.Blocks).SelectMany(t => t.RowGroups[0].Rows).SelectMany(r => r.Cells).ToList();
    private static string Words(TableCell c) => string.Join("+", Places.Paragraphs(c.Blocks).Select(p => new TextRange(p.ContentStart, p.ContentEnd).Text));
    private static TableCell Cell(NoteEditor e, string words) => Cells(e).First(c => Words(c) == words);
    private static void In(NoteEditor e, string words) => e.CaretPosition = Cell(e, words).ContentStart.GetInsertionPosition(LogicalDirection.Forward);
    private static void Select(NoteEditor e, string from, string to) => e.Selection.Select(Cell(e, from).ContentStart.GetInsertionPosition(LogicalDirection.Forward), Cell(e, to).ContentEnd.GetInsertionPosition(LogicalDirection.Backward));
    private static string Xml(NoteEditor e) => DocXml.Write(e.Read());
    private static TableBlock Block(NoteEditor e) => NoteDoc.Tables(e.Read().Blocks).First();
    private static void Settle(NoteEditor e) { Ui.Pump(); e.UpdateLayout(); Ui.Pump(); }
    private static void Near(double expected, double actual, double by = 1.1) => Assert.True(Math.Abs(expected - actual) <= by, $"{actual} instead of {expected}");

    // Where cells begin, by where their words are
    private static Rect Text(TableCell c) => c.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetCharacterRect(LogicalDirection.Forward);
    private static double Left(NoteEditor e, string words) => Text(Cell(e, words)).Left - (7 + Cell(e, words).BorderThickness.Left) * e.Zoom;
    private static double Top(NoteEditor e, string words) => Text(Cell(e, words)).Top - (Cell(e, words).Padding.Top + Cell(e, words).BorderThickness.Top) * e.Zoom;
    private static Point Middle(NoteEditor e, string words) => new(Text(Cell(e, words)).Left + 4 * e.Zoom, (Text(Cell(e, words)).Top + Text(Cell(e, words)).Bottom) / 2);

    private static void Drag(NoteEditor e, Point from, Vector by, bool alone = false, bool keep = true)
    {
        Assert.True(e.PressLine(from, 1, alone), $"no line at {from}");
        e.DragLine(from + by / 3); e.DragLine(from + by);
        e.EndSizing(keep);
        Assert.False(e.IsSizing); Assert.Null(e.Sizes!.Line);
        Settle(e);
    }

    // The line left of this cell, at its height, and the one above it
    private static void DragLeftOf(NoteEditor e, string cell, double by, bool alone = false, bool keep = true) => Drag(e, new Point(Left(e, cell), Middle(e, cell).Y), new Vector(by, 0), alone, keep);
    private static void DragAbove(NoteEditor e, string cell, double by, bool keep = true) => Drag(e, new Point(Middle(e, cell).X, Top(e, cell)), new Vector(0, by), false, keep);

    // The right edge of the table, found by looking for it
    private static double Edge(NoteEditor e, string beside)
    {
        double y = Middle(e, beside).Y, from = -1, to = -1;
        int columns = Block(e).Rows.Count == 0 ? 0 : TablePlaces.Of(Block(e)).Max(p => p.Right);
        for (double x = Middle(e, beside).X; x < e.ActualWidth; x += 0.25)
            if (e.TableLineAt(new Point(x, y)) is { IsColumn: true } line && line.At == columns) { if (from < 0) from = x; to = x; }
        Assert.True(from > 0, "no right edge");
        return (from + to) / 2;
    }

    [Fact]
    public void A_line_between_columns_can_be_dragged() => Ui.Run(() =>
    {
        var e = Editor();
        var before = Xml(e);
        int changes = 0;
        e.TextChanged += (_, _) => changes++;
        double b = Left(e, "b"), c = Left(e, "c"), edge = Edge(e, "f"), below = e.AllParagraphs().Last().ContentStart.GetCharacterRect(LogicalDirection.Forward).Top;
        In(e, "h");
        // While it is dragged the table already shows it, but nothing is written
        var at = new Point(b, Middle(e, "e").Y);
        Assert.True(e.PressLine(at)); Assert.True(e.IsSizing);
        e.DragLine(at + new Vector(-70, 5)); Settle(e);
        Near(b - 70, Left(e, "b")); Near(c, Left(e, "c")); Near(b - 70, (e.Sizes!.Line!.Value.Left + e.Sizes.Line.Value.Right) / 2); Assert.Equal(before, Xml(e)); Assert.False(e.CanUndo);
        e.DragLine(at + new Vector(50, 90)); Near(b + 50, Left(e, "b"));
        changes = 0;
        e.EndSizing(true); Settle(e);
        Assert.True(changes > 0);
        Near(b + 50, Left(e, "b")); Near(b + 50, Left(e, "h")); Near(c, Left(e, "c")); Near(edge, Edge(e, "f"));
        var widths = Block(e).Widths!; Assert.Equal(3, widths.Sum(), 0.001); Assert.Equal(1, widths[2]); Assert.Equal(1, Block(e).Share); Assert.Equal(1 + 50 / (edge - c), widths[0], 0.01);
        Assert.Equal("h", Words(e.CellHere!)); // the caret stays
        // One step back and on again
        var after = Xml(e);
        Assert.True(e.Undo()); Settle(e); Assert.Equal((before, false), (Xml(e), e.CanUndo)); Near(b, Left(e, "b"));
        Assert.True(e.Redo()); Settle(e); Assert.Equal(after, Xml(e)); Near(b + 50, Left(e, "b"));
        e.Undo(); Settle(e);
        // Esc puts it back, also in what can be done again
        DragLeftOf(e, "c", -60, keep: false); Assert.Equal(before, Xml(e)); Near(c, Left(e, "c")); Assert.False(e.CanUndo); Assert.True(e.CanRedo);
        // A click changes nothing, nor does one of an unsteady hand
        changes = 0;
        DragLeftOf(e, "b", 0); DragLeftOf(e, "b", 2); Assert.Equal(before, Xml(e)); Assert.False(e.CanUndo); Assert.Equal(0, changes);
        // As far as it goes: no column gets too slim, and none leaves the table
        DragLeftOf(e, "b", -900); Near(Left(e, "a") + 24, Left(e, "b")); Near(c, Left(e, "c"));
        DragLeftOf(e, "b", 900); Near(c - 24, Left(e, "b")); Near(c, Left(e, "c"));
        DragLeftOf(e, "c", 900); Near(edge - 24, Left(e, "c")); Near(edge, Edge(e, "f"));
        // Below the table nothing moved
        while (e.CanUndo) e.Undo();
        Settle(e); Near(below, e.AllParagraphs().Last().ContentStart.GetCharacterRect(LogicalDirection.Forward).Top);
        // Where nothing can be written nothing can be dragged
        e.IsReadOnly = true; Assert.Null(e.TableLineAt(new Point(b, Middle(e, "e").Y)));
        e.IsReadOnly = false;
        // On the words it is no line, nor beside or outside of the table
        foreach (var word in "abcdefghi") Assert.Null(e.TableLineAt(Middle(e, word.ToString())));
        foreach (var p in new[] { new Point(Left(e, "a"), Middle(e, "a").Y), new Point(Middle(e, "a").X, Top(e, "a")), new Point(edge + 9, Middle(e, "f").Y), new Point(b, Top(e, "a") - 12), new Point(300, below + 5) }) Assert.Null(e.TableLineAt(p));
    });

    [Fact]
    public void The_right_edge_makes_the_table_narrower() => Ui.Run(() =>
    {
        var e = Editor(wide: 900);
        var window = Window.GetWindow(e)!;
        var before = Xml(e);
        double b = Left(e, "b"), c = Left(e, "c"), edge = Edge(e, "f"), a = Left(e, "a");
        void Pull(double by, bool keep = true) => Drag(e, new Point(Edge(e, "f"), Middle(e, "f").Y), new Vector(by, 0), false, keep);
        Pull(-120, keep: false); Near(edge, Edge(e, "f")); Assert.Equal(before, Xml(e)); Assert.False(e.CanUndo);
        Pull(-120); Near(edge - 120, Edge(e, "f")); Near(b, Left(e, "b")); Near(c, Left(e, "c"));
        double share = Block(e).Share; Assert.Equal((edge - 120 - a) / (edge - a), share, 0.004);
        Pull(40); Near(edge - 80, Edge(e, "f")); Near(b, Left(e, "b"));
        Pull(-900); Near(c + 24, Edge(e, "f")); Near(c, Left(e, "c"));
        // Close to the edge of the page it holds on to that
        Pull(edge - Edge(e, "f") - 5); Near(edge, Edge(e, "f")); Assert.Equal(1, Block(e).Share); Assert.Null(Block(e).Widths);
        Pull(900); Near(edge, Edge(e, "f"));
        while (e.CanUndo) e.Undo();
        Settle(e); Assert.Equal(before, Xml(e)); Near(edge, Edge(e, "f"));
        while (e.CanRedo) e.Redo();
        Settle(e); Assert.Equal(1, Block(e).Share);
        e.Undo(); Settle(e); Near(c + 24, Edge(e, "f")); e.Undo(); Settle(e); Near(edge - 80, Edge(e, "f")); e.Undo(); Settle(e); Near(edge - 120, Edge(e, "f"));

        // It takes the same part of a narrower and a wider window, of a page, and with lines that don't wrap
        void Takes() { Settle(e); Near(Left(e, "a") + (Room() - 1) * share, Edge(e, "f"), 1.6 * e.Zoom); }
        double Room() => (e.TextWidth) * e.Zoom;
        Takes();
        foreach (double wide in new[] { 520d, 1200, 900 }) { window.Width = wide; Takes(); }
        e.Zoom = 1.5; Takes(); e.Zoom = 0.8; Takes(); e.Zoom = 1;
        e.Numbered = false; Takes(); e.Numbered = true; Takes();
        e.Wrap = false; Takes();
        e.AllParagraphs().First().ContentEnd.InsertTextInRun(string.Concat(Enumerable.Repeat("a long line that goes on and on ", 20))); Ui.Pump(); Ui.Wait(50);
        Assert.True(e.ExtentWidth > 2 * e.ViewportWidth); e.ScrollToHorizontalOffset(0); Takes();
        window.Width = 640; Takes(); window.Width = 900; Takes();
        e.Wrap = true; Takes();
        e.Paged = true; Takes(); e.Paged = false; Takes();
        // Nothing of that was something to undo
        Assert.Equal(share, Block(e).Share); e.Undo(); e.Undo(); Settle(e); Assert.Equal(before, Xml(e));
    });

    [Fact]
    public void A_row_can_be_made_higher() => Ui.Run(() =>
    {
        var e = Editor("above\n\n| a | b1<br>b2 | c |\n| --- | --- | --- |\n| d | e | f |\n| g | h | i |\n\nbelow");
        var before = Xml(e);
        double d = Top(e, "d"), g = Top(e, "g"), row = g - d;
        double Below() => e.AllParagraphs().Last().ContentStart.GetCharacterRect(LogicalDirection.Forward).Top;
        double below = Below();
        // It shows at once, and Esc puts it back
        var at = new Point(Middle(e, "h").X, g);
        Assert.True(e.PressLine(at)); e.DragLine(at + new Vector(0, 33)); Settle(e); Near(g + 33, Top(e, "g")); Near(g + 33, (e.Sizes!.Line!.Value.Top + e.Sizes.Line.Value.Bottom) / 2); Assert.Equal(before, Xml(e)); Assert.False(e.CanUndo);
        e.EndSizing(false); Settle(e); Near(g, Top(e, "g")); Assert.Equal(before, Xml(e)); Assert.False(e.CanUndo);
        DragAbove(e, "g", 40); Near(g + 40, Top(e, "g")); Near(d, Top(e, "d")); Near(below + 40, Below()); Assert.Equal([0, Math.Round(row + 40), 0], Block(e).Heights!);
        // The text is where it is aligned
        Select(e, "d", "e"); e.AlignCells(null, CellAlign.Middle); In(e, "f"); e.AlignCells(null, CellAlign.Bottom); Settle(e);
        Near(g + 40, Top(e, "g")); Near(Text(Cell(e, "d")).Top, Text(Cell(e, "e")).Top); Near((d + g + 40) / 2, (Text(Cell(e, "d")).Top + Text(Cell(e, "d")).Bottom) / 2, 2); Assert.InRange(g + 40 - Text(Cell(e, "f")).Bottom, 2, 8);
        // More text fills it first, then it grows; without that it is as high as it was given
        In(e, "d"); e.CaretPosition = e.CaretPosition.InsertParagraphBreak(); Settle(e); Near(g + 40, Top(e, "g"));
        for (int i = 0; i < 4; i++) e.CaretPosition = e.CaretPosition.InsertParagraphBreak();
        Settle(e); double high = Top(e, "g"); Assert.True(high > g + 60, $"{high}");
        for (int i = 0; i < 5; i++) e.Undo();
        Settle(e); Near(g + 40, Top(e, "g"));
        // Not less than its text, and then it is as high as that again
        DragAbove(e, "g", -20); Near(g + 20, Top(e, "g"));
        DragAbove(e, "g", -300); Near(g, Top(e, "g")); Assert.Null(Block(e).Heights);
        e.Undo(); Settle(e); Near(g + 20, Top(e, "g"));
        // The last row, by the edge of the table
        double end = 0; for (double y = Middle(e, "h").Y; y < 500; y += 0.25) if (e.TableLineAt(new Point(Middle(e, "h").X, y)) is { IsColumn: false, At: 3 }) { end = y + 3; break; }
        double was = Below(); Drag(e, new Point(Middle(e, "h").X, end), new Vector(0, 55)); Near(was + 55, Below()); Near(g + 20, Top(e, "g"));
        // Twice clicked it is as high as its text
        Assert.True(e.PressLine(new Point(Middle(e, "h").X, Top(e, "g")), 2)); Settle(e); Near(g, Top(e, "g")); Assert.True(Block(e).Heights is [0, 0, > 60]);
        while (e.CanUndo) e.Undo();
        Settle(e); Assert.Equal(before, Xml(e)); Near(g, Top(e, "g")); Near(below, Below());
        while (e.CanRedo) e.Redo();
        Settle(e); Near(g, Top(e, "g")); Near(below + 55, Below());
        // The numbers beside the note go along
        Ui.Wait(300); var shown = e.Numbers!.Shown; Near(Text(Cell(e, "g")).Top, shown[4].Top, 3);
    });

    [Fact]
    public void Lines_are_found_at_every_zoom_and_place() => Ui.Run(() =>
    {
        var e = Editor("above\n\nmore\n\n| a | b | c |\n| --- | --- | --- |\n| d | e | f |\n| g | h | i |\n\n" + string.Concat(Enumerable.Repeat("below\n\n", 60)));
        void Check(string when)
        {
            Settle(e);
            foreach (var (word, column, row) in new[] { ("b", 1, 0), ("c", 2, 0), ("e", 1, 1), ("i", 2, 2) })
            {
                Assert.True(e.TableLineAt(new Point(Left(e, word), Middle(e, word).Y)) is { IsColumn: true } line && line.At == column, $"{when}: column line at {word}");
                if (row > 0) Assert.True(e.TableLineAt(new Point(Middle(e, word).X, Top(e, word))) is { IsColumn: false } above && above.At == row, $"{when}: row line at {word}");
                Assert.Null(e.TableLineAt(Middle(e, word)));
            }
            double b = Left(e, "b"), c = Left(e, "c"), g = Top(e, "g"), by = 30 * e.Zoom;
            DragLeftOf(e, "b", by); Near(b + by, Left(e, "b"), 1.5); Near(c, Left(e, "c"), 1.5);
            DragAbove(e, "g", by); Near(g + by, Top(e, "g"), 1.5);
            // Undo scrolls to the caret
            double across = e.HorizontalOffset; e.Undo(); e.Undo(); Settle(e); Near(b, Left(e, "b") + (e.HorizontalOffset - across) * e.Zoom, 1.5);
        }
        Check("as usual");
        foreach (double zoom in new[] { 0.6, 1.3, 2.2 }) { e.Zoom = zoom; Check($"zoom {zoom}"); }
        e.Zoom = 1; e.ScrollToVerticalOffset(35); Check("scrolled");
        e.Numbered = false; Check("without numbers"); e.Numbered = true;
        e.Paged = true; Check("as pages"); e.Paged = false;
        e.Wrap = false; Check("lines that don't wrap");
        e.AllParagraphs().First().ContentEnd.InsertTextInRun(string.Concat(Enumerable.Repeat("a long line that goes on and on ", 20))); Ui.Pump(); Ui.Wait(50); e.ScrollToHome(); Check("a long line");
        e.ScrollToHorizontalOffset(20); Check("scrolled sideways"); e.ScrollToHorizontalOffset(0);
        // Thick lines, or none
        foreach (var look in new[] { new TableLook(6), new TableLook(1, null, TableLines.None), new TableLook(3, "#E5484D", TableLines.Outside) }) { In(e, "a"); e.SetTableLook(_ => look); Settle(e); Check($"{look}"); }
    });

    [Fact]
    public void Tables_in_cells_and_lists_too() => Ui.Run(() =>
    {
        var inner = (TableBlock)MarkdownParser.Parse("| x | y |\n| --- | --- |\n| z | u |").Blocks[0];
        var outer = (TableBlock)MarkdownParser.Parse("| a | b |\n| --- | --- |\n| c | d |").Blocks[0];
        outer.Rows[1][1].Blocks.Clear(); outer.Rows[1][1].Blocks.AddRange([inner, Para.Of("d")]);
        var list = new ListBlock(); list.Items.Add([Para.Of("one"), MarkdownParser.Parse("| p | q |\n| --- | --- |\n| r | s |").Blocks[0], new Para()]);
        var e = Editor(new NoteDoc([Para.Of("above"), outer, list, new Para()]));
        var before = Xml(e);
        double y = Left(e, "y"), b = Left(e, "b"), q = Left(e, "q"), x = Left(e, "x");
        DragLeftOf(e, "y", 25); Near(y + 25, Left(e, "y")); Near(b, Left(e, "b")); Near(x, Left(e, "x"));
        DragLeftOf(e, "q", -44); Near(q - 44, Left(e, "q"));
        // The outer one takes the inner one along
        DragLeftOf(e, "b", 80); Near(b + 80, Left(e, "b")); Near(x + 80, Left(e, "x"));
        double z = Top(e, "z"), r = Top(e, "r"); DragAbove(e, "z", 30); Near(z + 30, Top(e, "z")); Near(r + 30, Top(e, "r"));
        // An inner one that is narrower keeps its part of the cell
        double yy = Middle(e, "u").Y, edge = 0; for (double p = Middle(e, "u").X; p < 660; p += 0.25) if (e.TableLineAt(new Point(p, yy)) is { IsColumn: true, At: 2 } line && line.Table != Table(e)) { edge = p + 4; break; }
        Assert.True(edge > 0); Drag(e, new Point(edge, yy), new Vector(-50, 0));
        double share = NoteDoc.Tables(e.Read().Blocks).ElementAt(1).Share; Assert.InRange(share, 0.6, 0.9);
        double width = Left(e, "y") - Left(e, "x"), room = 654 - Left(e, "b"); DragLeftOf(e, "b", -100); Near(width * (room + 100 - 15) / (room - 15), Left(e, "y") - Left(e, "x"), 2.5);
        Assert.Equal(Xml(e), DocXml.Write(DocXml.Read(Xml(e))));
        int steps = 0; while (e.CanUndo) { e.Undo(); steps++; }
        Settle(e); Assert.Equal((before, 6), (Xml(e), steps)); Near(y, Left(e, "y")); Near(b, Left(e, "b"));
    });

    [Fact]
    public void With_Ctrl_only_one_cell_changes() => Ui.Run(() =>
    {
        var e = Editor();
        var before = Xml(e);
        double b = Left(e, "b"), c = Left(e, "c");
        In(e, "a");
        DragLeftOf(e, "e", 60, alone: true);
        Near(b, Left(e, "b")); Near(b, Left(e, "h")); Near(b + 60, Left(e, "e")); Near(c, Left(e, "c")); Near(c, Left(e, "f"));
        Assert.Equal("a", Words(e.CellHere!));
        var block = Block(e); Assert.Equal(4, block.Widths!.Count); Assert.Equal([1, 2, 1], block.Rows[0].Select(x => x.ColumnSpan)); Assert.Equal([2, 1, 1], block.Rows[1].Select(x => x.ColumnSpan));
        // Another cell on the same line finds it again, and back at the old place it is a table of three columns as before
        DragLeftOf(e, "h", 58, alone: true); Near(Left(e, "e"), Left(e, "h"), 0.6); Assert.Equal(4, Block(e).Widths!.Count);
        DragLeftOf(e, "e", -58, alone: true); Near(b, Left(e, "e"), 0.6); DragLeftOf(e, "h", -62, alone: true); Assert.Equal(before, Xml(e));
        int steps = 0; while (e.CanUndo) { e.Undo(); steps++; }
        Assert.Equal((before, 4), (Xml(e), steps));
        // A column that is split only in one row: its line takes both halves along, and the line between them only these
        In(e, "e"); e.SplitCell(2, 1); Settle(e);
        double half = Left(e, ""); Near((b + c) / 2, half);
        DragLeftOf(e, "f", 60); Near(c + 60, Left(e, "c")); Near(half, Left(e, "")); // here only the half beside the mouse grows
        e.Undo(); Settle(e);
        DragLeftOf(e, "i", 60); Near(c + 60, Left(e, "c")); Near(half + 30, Left(e, "")); // here the whole cell
        DragLeftOf(e, "", 20); Near(half + 50, Left(e, "")); Near(c + 60, Left(e, "c")); Near(b, Left(e, "b"));
        // A cell over two rows moves its line in both
        while (e.CanUndo) e.Undo();
        Select(e, "a", "d"); e.MergeCells(); Settle(e); DragLeftOf(e, "e", 40, alone: true);
        Near(b + 40, Left(e, "b")); Near(b + 40, Left(e, "e")); Near(b, Left(e, "h"));
        // At the right edge there is only the whole table
        double edge = Edge(e, "i"); Drag(e, new Point(edge, Middle(e, "i").Y), new Vector(-70, 0), alone: true); Near(edge - 70, Edge(e, "i")); Near(edge - 70, Edge(e, "f"));
    });

    [Fact]
    public void Two_clicks_and_the_menu_fit_the_text() => Ui.Run(() =>
    {
        var e = Editor("above\n\n| a | b | c |\n| --- | --- | --- |\n| a line with some more words in it | e | f |\n| g | **bold words** here | i |\n\nbelow", wide: 900);
        double Row(string from, string to) => Top(e, to) - Top(e, from);
        string longest = "a line with some more words in it";
        double c = Left(e, "c"), row = Row("c", "f"), edge = Edge(e, "f");
        DragLeftOf(e, "b", -200); Assert.True(Row("a", longest) < row + 1); Assert.True(Row("e", "i") > row + 10); // the words wrap
        Assert.True(e.PressLine(new Point(Left(e, "b"), Middle(e, "e").Y), 2)); Assert.False(e.IsSizing); Settle(e);
        Near(row, Row("e", "i")); Near(c, Left(e, "c")); double b = Left(e, "b");
        DragLeftOf(e, "b", -6); Assert.True(Row("e", "i") > row + 10, "it was wider than it had to be"); e.Undo(); Settle(e);
        // All columns: the table is as wide as its words
        In(e, "f"); e.FitColumns(); Settle(e); Near(b, Left(e, "b")); Near(row, Row("e", "i")); Near(24, Edge(e, "f") - Left(e, "c"), 8); Assert.Equal((false, false), e.SizesHere);
        e.FillAcross(); Settle(e); Near(edge, Edge(e, "f")); Assert.Equal((true, false), e.SizesHere);
        In(e, "b"); e.EvenColumns(); Settle(e); Near(Left(e, "b") - Left(e, "a"), Left(e, "c") - Left(e, "b")); Assert.Null(Block(e).Widths);
        while (e.CanUndo) e.Undo();
        // Only the selected ones
        Settle(e); Select(e, "b", "c"); double wide = Left(e, "b"); e.FitColumns(); Settle(e); Near(wide, Left(e, "b")); Assert.True(Edge(e, "f") < edge - 200);
        e.Undo(); DragLeftOf(e, "c", 100); Select(e, "b", "c"); e.EvenColumns(); Settle(e); Near(wide, Left(e, "b")); Near(c, Left(e, "c"));
        // More words than there is room for: those with few keep what they need, and all stays on the page
        e.Load(MarkdownParser.Parse($"| a | {string.Concat(Enumerable.Repeat("many words ", 40))} | {string.Concat(Enumerable.Repeat("more ", 60))} | d |\n| --- | --- | --- | --- |\n| g | h | i | j |")); Settle(e);
        In(e, "g"); e.FitColumns(); Settle(e); Near(edge, Edge(e, "j")); Near(24, Left(e, "h") - Left(e, "g"), 8); Near(Left(e, "i") - Left(e, "h"), Left(e, "j") - Left(e, "i"), 2);
        // Rows as high as their text again: the selected ones, or all
        e.Load(MarkdownParser.Parse(Three)); Settle(e); double d = Row("a", "d");
        DragAbove(e, "d", 30); DragAbove(e, "g", 30); In(e, "a"); Assert.Equal((true, true), e.SizesHere);
        Select(e, "d", "e"); e.FitRows(); Settle(e); Near(d + 30, Row("a", "d")); Near(d, Row("d", "g"));
        In(e, "h"); e.FitRows(); Settle(e); Near(d, Row("a", "d")); Assert.Null(Block(e).Heights);
    });

    [Fact]
    public void Rows_and_columns_that_come_and_go_leave_the_others_as_they_are() => Ui.Run(() =>
    {
        var e = Editor();
        DragLeftOf(e, "b", -80); DragLeftOf(e, "c", -120); Drag(e, new Point(Edge(e, "f"), Middle(e, "f").Y), new Vector(-230, 0)); DragAbove(e, "g", 40); Settle(e);
        double a = Left(e, "a"), b = Left(e, "b"), c = Left(e, "c"), d = Top(e, "d"), g = Top(e, "g"), edge = Edge(e, "f");
        // A new row is as high as the one beside it, a new column as wide, and there is room for it
        In(e, "e"); e.AddRow(); Settle(e); Near(g, Top(e, "")); Near(g + (g - d), Top(e, "g")); e.Undo();
        In(e, "b"); e.AddColumn(); Settle(e); Near(b, Left(e, "b")); Near(c + (c - b), Left(e, "c")); Near(edge + (c - b), Edge(e, "f")); e.Undo(); Settle(e); Near(edge, Edge(e, "f"));
        In(e, "b"); e.DeleteColumn(); Settle(e); Near(b, Left(e, "c")); Near(edge - (c - b), Edge(e, "f")); e.Undo();
        for (int i = 0; i < 4; i++) { In(e, "c"); e.AddColumn(); } Settle(e); Assert.Equal(1, Block(e).Share); for (int i = 0; i < 4; i++) e.Undo();
        In(e, "a"); e.DeleteRow(); Settle(e); Near(g - d, Top(e, "g") - Top(e, "d")); e.Undo(); Settle(e);
        // Split into rows it keeps its height, and merged again too
        In(e, "e"); e.SplitCell(1, 2); Settle(e); Near(g, Top(e, "g")); Assert.Equal(2, Block(e).Heights!.Count(h => h > 0));
        Select(e, "e", ""); e.MergeCells(); Settle(e); Near(g, Top(e, "g")); Assert.Equal(Math.Round(g - d), Block(e).Heights![1], 1.0);
        e.Undo(); e.Undo(); Settle(e);
        // What is copied has the same sizes
        Select(e, "e", "i"); var part = NoteDoc.Tables(e.ReadSelection().Blocks).Single();
        Assert.Equal(2, part.Rows.Count); Assert.Equal([Math.Round(g - d), 0], part.Heights!); Assert.Equal((edge - b) / (654 - a), part.Share, 0.01);
        e.SelectAll(); Assert.Equal(Xml(e), DocXml.Write(e.ReadSelection()));
        var other = Editor(DocXml.Read(Xml(e))); Near(edge, Edge(other, "f")); Near(b, Left(other, "b")); Near(g, Top(other, "g")); Assert.Equal(Xml(e), Xml(other)); Assert.False(other.CanUndo);
    });

    [Fact]
    public void Files_and_paper_have_the_same_sizes() => Ui.Run(() =>
    {
        var e = Editor();
        Drag(e, new Point(Edge(e, "f"), Middle(e, "f").Y), new Vector(-202, 0)); DragLeftOf(e, "b", -50); DragAbove(e, "g", 50);
        In(e, "f"); e.AlignCells(null, CellAlign.Bottom); Settle(e);
        var doc = e.Read();
        var block = Block(e);
        double high = block.Heights![1], a = Left(e, "a"), all = 654 - a, share = block.Share;
        double[] parts = [(Left(e, "b") - a) / all, (Left(e, "c") - Left(e, "b")) / all, (Edge(e, "f") - Left(e, "c")) / all];

        // Written and read again
        void Same(TableBlock t, double by) { Assert.Equal(share, t.Share, by); Assert.Equal([0, high, 0], t.Heights!); Assert.All(t.Widths!.Zip(parts), p => Assert.Equal(p.Second / parts.Sum(), p.First / t.Widths!.Sum(), 0.01)); Assert.Equal(CellAlign.Bottom, t.Rows[1][2].Align); }
        Same((TableBlock)DocXml.Read(DocXml.Write(doc)).Blocks[1], 0.0001);
        var html = HtmlWriter.Fragment(doc, new FakeImages());
        Assert.Contains($"width:{Math.Round(share * 100, 2).ToString(System.Globalization.CultureInfo.InvariantCulture)}%", html); Assert.Contains($"height:{high}px", html);
        Same(NoteDoc.Tables(HtmlParser.Parse(html, new FakeImages()).Blocks).Single(), 0.0001);
        // The rows of a page elsewhere are as high as their text here
        Assert.Null(NoteDoc.Tables(HtmlParser.Parse("<table style='width:50%'><tr style='height:300px'><td>x</td><td>y</td></tr></table>", new FakeImages()).Blocks).Single().Heights);
        // Damaged numbers do no harm
        var odd = (TableBlock)DocXml.Read("<note><t w=\"1 x\" sh=\"-3\"><tr h=\"1e99\"><td><p/></td><td><p/></td></tr><tr h=\"NaN\"><td><p/></td><td><p/></td></tr></t></note>").Blocks[0];
        Assert.Equal((null, 1, TableBlock.HighestRow, 0), (odd.Widths, odd.Share, odd.Heights![0], odd.Heights[1])); Editor(new NoteDoc([odd, new Para()]));

        // Word, in twentieths of a point
        using (var zip = new System.IO.Compression.ZipArchive(new MemoryStream(WordWriter.Write(doc, "x", NoteLook.Default, new FakeImages(), PageSetup.Original))))
        using (var reader = new StreamReader(zip.GetEntry("word/document.xml")!.Open()))
        {
            var word = reader.ReadToEnd();
            double page = (PageSetup.Original.Sheet.Width / NoteLook.PxPerPt - PageSetup.Original.Left - PageSetup.Original.Right) * 20;
            Assert.All(Regex.Matches(word, "<w:gridCol w:w=\"(\\d+)\"").Select(m => double.Parse(m.Groups[1].Value)).Zip(parts), p => Near(p.Second * page, p.First, 0.02 * page));
            Assert.Equal((high * 15).ToString(), Regex.Match(word, "<w:trHeight w:val=\"(\\d+)\" w:hRule=\"atLeast\"").Groups[1].Value); Assert.Single(Regex.Matches(word, "<w:trHeight"));
        }
        // Rich text
        var rich = System.Text.Encoding.Latin1.GetString(Exporter.Rtf(doc, NoteLook.Default, new FakeImages()));
        Assert.Equal(2, Regex.Count(rich, $@"\\trowd\\trrh{high * 15}(?!\d)")); Assert.Equal(2, Regex.Count(rich, @"\\trrh"));
        Near(9360 * share, Regex.Matches(rich, @"\\cellx(\d+)").Max(m => double.Parse(m.Groups[1].Value)), 40);
        Assert.Equal("a\tb\tc\nd\te\tf\ng\th\ti", PlainText.Write(new NoteDoc(NoteDoc.Tables(Exporter.FromRtf(System.Text.Encoding.Latin1.GetBytes(rich), NoteLook.Default, new FakeImages()).Blocks))));

        // On paper, also under a sticker, which once made the table forget how its cells are aligned
        foreach (bool stamped in new[] { false, true })
        {
            if (stamped) doc.Stamps.Add(new Stamp { Name = "heart", Paragraph = 0, At = 0, Width = 20, Height = 20 });
            var pages = new NotePages(doc, "x", NoteLook.Default, new FakeImages(), PageSetup.Original, new Size(816, 1056), new PrintSetup());
            using var page = pages.GetPage(0);
            var on = (IContentHost)((IDocumentPaginatorSource)pages.Source).DocumentPaginator.GetPage(0);
            var table = ((FlowDocument)pages.Source).Blocks.OfType<Table>().Single();
            Rect At(int r, int c) => on.GetRectangles(Places.Paragraphs(table.RowGroups[0].Rows[r].Cells[c].Blocks).First().Inlines.FirstInline)[0];
            double paper = pages.GetPage(0).Size.Width - 2 * PageSetup.Original.Left * NoteLook.PxPerPt;
            Near(parts[0] * paper, At(0, 1).Left - At(0, 0).Left, 3); Near(parts[1] * paper, At(0, 2).Left - At(0, 1).Left, 3);
            Near(high, At(2, 0).Top - At(1, 0).Top, 1.5); Assert.True(At(1, 2).Top > At(1, 0).Top + 40, "not at the bottom");
        }
        // A row that is to be higher than a page takes one
        block.Heights = [0, 2000, 0];
        var tall = new NotePages(new NoteDoc([Para.Of("x"), block, Para.Of("end")]), "x", NoteLook.Default, new FakeImages(), PageSetup.Original, new Size(816, 1056), new PrintSetup());
        Assert.InRange(tall.PageCount, 2, 3);
    });

    [Fact]
    public void The_real_mouse_drags_and_it_is_saved() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var w = app.Window;
        w.Show(app.Work.NewNote(MarkdownParser.Parse(Three))); Ui.Pump();
        var e = w.Page!.Editor;
        using var mouse = new FolderTests.TestMouse(w);
        var list = (ListBox)w.FindName("NoteList");
        void To(Point p) { var at = e.TranslatePoint(p, list); mouse.Move(at.X, at.Y); }
        Cursor? Shown() { var ask = new QueryCursorEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.QueryCursorEvent }; ((IInputElement)Mouse.DirectlyOver).RaiseEvent(ask); return ask.Cursor; }
        double b = Left(e, "b"), c = Left(e, "c"), g = Top(e, "g");
        var before = Xml(e);
        // The pointer says what can be done
        To(Middle(e, "e")); Assert.Equal(Cursors.IBeam, Shown());
        To(new Point(b, Middle(e, "e").Y)); Assert.Equal(Cursors.SizeWE, Shown());
        To(new Point(Middle(e, "h").X, g)); Assert.Equal(Cursors.SizeNS, Shown());
        To(Middle(e, "h")); Assert.Equal(Cursors.IBeam, Shown());
        var y = Middle(e, "e").Y;
        void Drag(Point from, Point to, Action? before = null) { To(from); mouse.Down(); for (int i = 1; i <= 4; i++) To(from + (to - from) * i / 4); before?.Invoke(); mouse.Up(); Ui.Pump(); }
        ((TextBox)w.FindName("SearchBox")).Focus();
        Drag(new Point(b, y), new Point(b + 66, y), () => { Assert.True(e.IsSizing); Assert.Same(e, Mouse.Captured); Assert.Equal(Cursors.SizeWE, Shown()); });
        Near(b + 66, Left(e, "b")); Near(c, Left(e, "c")); Assert.Null(Mouse.Captured); Assert.True(e.IsKeyboardFocused); Assert.True(e.Selection.IsEmpty);
        Drag(new Point(Middle(e, "h").X, g), new Point(Middle(e, "h").X + 30, g + 45)); Near(g + 45, Top(e, "g"));
        // Out of the window and back
        To(new Point(Left(e, "c"), y)); mouse.Down(); To(new Point(5000, y)); Assert.True(e.IsSizing); To(new Point(c + 20, y)); mouse.Up(); Ui.Pump(); Near(c + 20, Left(e, "c"));
        // It is in the store without anything else being done
        Ui.Wait(100); Assert.Equal(Xml(e), DocXml.Write(app.Work.Read(w.Page.Note))); Assert.NotEqual(before, Xml(e));
        // Esc while it is dragged, also with the find bar open
        w.Do("find"); Ui.Pump(); var now = Xml(e); double at = Left(e, "b"); y = Middle(e, "e").Y;
        Drag(new Point(at, y), new Point(at + 40, y), () => { var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(e)!, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent }; e.RaiseEvent(key); Assert.False(e.IsSizing); });
        Assert.Equal(now, Xml(e)); Near(at, Left(e, "b")); Assert.True(((FrameworkElement)w.FindName("FindBar")).IsVisible);
        // A click in the text and selecting it are as they were
        To(Middle(e, "e")); mouse.Down(); mouse.Up(); Ui.Pump(); Assert.Equal("e", Words(e.CellHere!));
        // The menu has the rest
        var menu = (MenuItem)w.FindName("TableMenu"); menu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent, menu));
        var sizes = menu.Items.OfType<MenuItem>().Single(m => m.Header is "Column and row si_zes").Items.OfType<MenuItem>().ToList();
        Assert.Equal([true, true, false, true, false], sizes.Select(m => m.IsEnabled));
        foreach (int i in new[] { 1, 3 }) sizes[i].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, sizes[i]));
        Ui.Pump(); Assert.Equal(before, Xml(e)); Near(b, Left(e, "b"));
        while (e.CanUndo) e.Undo();
        Assert.Equal(before, Xml(e));
    });

    [Fact]
    public void Something_else_that_happens_ends_it() => Ui.Run(() =>
    {
        var e = Editor();
        double b = Left(e, "b");
        var at = new Point(b, Middle(e, "e").Y);
        // The table goes away, words come from elsewhere, another note is shown
        foreach (var what in new Action[] { () => { In(e, "a"); e.DeleteTable(); }, () => e.AllParagraphs().First().ContentStart.InsertTextInRun("new "), () => e.Load(MarkdownParser.Parse(Three)) })
        {
            Assert.True(e.PressLine(at)); e.DragLine(at + new Vector(40, 0)); Assert.True(e.IsSizing);
            what(); Assert.False(e.IsSizing); e.DragLine(at + new Vector(60, 0)); e.EndSizing(true); Settle(e);
            while (e.CanUndo) e.Undo();
            Settle(e); Assert.Null(Block(e).Widths); Near(b, Left(e, "b"));
        }
    });

    [Fact]
    public void A_large_table_doesnt_hold_the_mouse_up() => Ui.Run(() =>
    {
        var text = new System.Text.StringBuilder("above\n\n| a | b | c | d | e |\n| --- | --- | --- | --- | --- |\n");
        for (int r = 0; r < 300; r++) text.Append($"| r{r} | some words | more words | 12 | end{r} |\n");
        var e = Editor(text + "\nbelow", 900);
        double b = Left(e, "b"), y = Middle(e, "b").Y;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 100; i++) e.TableLineAt(new Point(100 + i * 6, y + i * 5));
        double look = watch.Elapsed.TotalMilliseconds / 100;
        Assert.True(e.PressLine(new Point(b, y)));
        watch.Restart();
        for (int i = 1; i <= 30; i++) e.DragLine(new Point(b + i * 2, y));
        double move = watch.Elapsed.TotalMilliseconds / 30;
        e.EndSizing(true); Settle(e); Near(b + 60, Left(e, "b"));
        watch.Restart(); double r5 = Top(e, "r5"); Drag(e, new Point(Middle(e, "r5").X, r5), new Vector(0, 40)); double row = watch.Elapsed.TotalMilliseconds;
        Near(r5 + 40, Top(e, "r5"));
        Assert.True(look < 15 && move < 400 && row < 6000, $"look {look:0.00} ms, move {move:0.0} ms, row {row:0} ms");
    });
}
