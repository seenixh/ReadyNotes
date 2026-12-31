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

/// <summary>Lines, shading, splitting and merging in tables.</summary>
public class TableTests
{
    private const string Three = "above\n\n| a | b | c |\n| --- | --- | --- |\n| d | e | f |\n| g | h | i |\n\nbelow";

    private static NoteEditor Editor(string markdown = Three) => Editor(MarkdownParser.Parse(markdown));

    private static NoteEditor Editor(NoteDoc doc)
    {
        var e = new NoteEditor(new FakeImages(), NoteLook.Default) { Numbered = true };
        e.Load(doc);
        new Window { Content = e, Width = 700, Height = 700, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual }.Show();
        Ui.Pump();
        Keyboard.Focus(e);
        return e;
    }

    private static Table Table(NoteEditor e) => e.Document.Blocks.OfType<Table>().Single();
    private static List<TableCell> Cells(NoteEditor e) => Table(e).RowGroups[0].Rows.SelectMany(r => r.Cells).ToList();
    private static string Words(TableCell c) => string.Join("+", Places.Paragraphs(c.Blocks).Select(p => new TextRange(p.ContentStart, p.ContentEnd).Text));
    private static TableCell Cell(NoteEditor e, string words) => Cells(e).First(c => Words(c) == words);
    private static void In(NoteEditor e, string words) => e.CaretPosition = Cell(e, words).ContentStart.GetInsertionPosition(LogicalDirection.Forward);
    private static void Select(NoteEditor e, string from, string to) { e.Selection.Select(Cell(e, from).ContentStart.GetInsertionPosition(LogicalDirection.Forward), Cell(e, to).ContentEnd.GetInsertionPosition(LogicalDirection.Backward)); }
    private static string Xml(NoteEditor e) => DocXml.Write(e.Read());
    private static TableBlock Block(NoteEditor e) => e.Read().Blocks.OfType<TableBlock>().Single();
    private static string Filled(NoteEditor e) => string.Join(" ", Cells(e).Where(c => NoteStyles.FillOf(c) != null).Select(Words));

    // The table drawn with letters: which cell is in which place of the grid
    private static string Map(NoteEditor e)
    {
        var block = Block(e);
        var places = TablePlaces.Of(block);
        int columns = places.Max(p => p.Right);
        return string.Join("/", Enumerable.Range(0, block.Rows.Count).Select(r => string.Join(" ", Enumerable.Range(0, columns).Select(c =>
        {
            var on = places.Where(p => p.InRow(r) && p.InColumn(c)).ToList();
            return on.Count != 1 ? "!" + on.Count : PlainText.Write(new NoteDoc(on[0].Cell.Blocks), "+") is { Length: > 0 } words ? words : "-";
        }))));
    }

    private static double LeftOf(NoteEditor e, TableCell c) => c.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetCharacterRect(LogicalDirection.Forward).Left;
    private static double TopOf(TableCell c) => c.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetCharacterRect(LogicalDirection.Forward).Top;

    // Numbers one after the other from top to bottom, none on top of each other, and no row without one
    private static void CheckNumbers(NoteEditor e)
    {
        // On a busy PC they are counted after a pause
        for (int tries = 0; ; tries++)
        {
            Ui.Pump(); Ui.Wait(40);
            try { NumbersAreRight(e); return; }
            catch (Xunit.Sdk.XunitException) when (tries < 20) { Ui.Wait(50); }
        }
    }

    private static void NumbersAreRight(NoteEditor e)
    {
        var shown = e.Numbers!.Shown;
        Assert.NotEmpty(shown);
        for (int i = 1; i < shown.Count; i++) { Assert.Equal(shown[i - 1].Number + 1, shown[i].Number); Assert.True(shown[i].Top >= shown[i - 1].Bottom - 2.1, $"{shown[i].Number} at {shown[i].Top} is over {shown[i - 1].Bottom}"); }
        foreach (var p in e.AllParagraphs())
        {
            var box = p.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetCharacterRect(LogicalDirection.Forward);
            if (box.IsEmpty || box.Top <= 0 || box.Bottom >= e.Numbers.ActualHeight) continue;
            // In a row that is higher than this cell's text they stand beside another cell, whose text may be higher up or farther down
            double above = p.Parent is TableCell cell ? cell.Padding.Top - NoteStyles.InCells.Top : 0, below = p.Parent is TableCell same ? same.Padding.Bottom - NoteStyles.InCells.Bottom : 0;
            Assert.True(shown.Any(s => s.Top < box.Bottom + below - 2 && s.Bottom > box.Top - above + 2), $"no number beside the line at {box.Top:0} to {box.Bottom:0}");
        }
    }

    [Fact]
    public void Lines_shading_and_widths_are_kept_and_old_notes_stay_as_they_are() => Ui.Run(() =>
    {
        const string old = "<note><t><tr><td><p><r>a</r></p></td><td cs=\"2\"><p><r>b</r></p></td></tr><tr><td><p><r>c</r></p></td><td><p><r>d</r></p></td><td><p><r>e</r></p></td></tr></t></note>";
        var plain = DocXml.Read(old);
        var written = DocXml.Write(plain);
        Assert.Equal(written, DocXml.Write(Editor(plain).Read()));
        foreach (var sign in new[] { "lw=", "lc=", "ls=", "w=", "f=" }) Assert.DoesNotContain(sign, written[written.IndexOf("<t", StringComparison.Ordinal)..]);

        var table = (TableBlock)plain.Blocks[0];
        table.Look = new TableLook(2.5, "#E5484D", TableLines.Rows);
        table.Widths = [1, 0.3333, 2];
        table.Rows[0][1].Fill = "#40FFC800";
        var text = DocXml.Write(plain);
        Assert.Equal(text, DocXml.Write(DocXml.Read(text)));
        var e = Editor(DocXml.Read(text));
        Assert.Equal(text, Xml(e));
        Assert.Equal((new Thickness(0, 2.5, 0, 0), new Thickness(0, 0, 0, 2.5)), (Cells(e)[0].BorderThickness, Table(e).BorderThickness));
        Assert.Equal(Color.FromRgb(0xE5, 0x48, 0x4D), ((SolidColorBrush)Cells(e)[4].BorderBrush).Color);
        double part = Table(e).Columns[0].Width.Value; Assert.All(Table(e).Columns.Zip([1, 0.3333, 2]), c => Assert.Equal(c.Second, c.First.Width.Value / part, 1e-9));

        // What makes no sense is left out
        var odd = (TableBlock)DocXml.Read("<note><t lw=\"900\" lc=\"red\" ls=\"Zigzag\" w=\"1 -2\"><tr><td f=\"blue\"><p><r>a</r></p></td></tr></t></note>").Blocks[0];
        Assert.Equal(new TableLook(TableLook.Thickest), odd.Look); Assert.Null(odd.Widths); Assert.Null(odd.Rows[0][0].Fill);
    });

    [Fact]
    public void With_long_lines_that_do_not_wrap_a_table_is_as_wide_as_the_window() => Ui.Run(() =>
    {
        var words = string.Join(" ", Enumerable.Repeat("some words", 90));
        var e = Editor(Three.Replace("above", words));
        var window = Window.GetWindow(e);
        void Settle() { Ui.Pump(); Ui.Wait(40); Ui.Pump(); }
        List<double> Lefts() { Settle(); return [.. Table(e).RowGroups[0].Rows[0].Cells.Select(c => LeftOf(e, c) + e.HorizontalOffset * e.Zoom)]; }
        // All its columns, up to the edge of the window and not over it
        void Fits()
        {
            var at = Lefts();
            double each = (at[^1] - at[0]) / (at.Count - 1), right = at[0] + each * at.Count, room = e.ActualWidth; // the line numbers are in it
            Assert.True(right >= room * 0.9 && right <= room + 5, $"{right} in {room}: {string.Join(", ", at)}, wrap {e.Wrap}, scrolled {e.HorizontalOffset}, view {e.ViewportWidth}, all {e.ExtentWidth}, page {e.Document.PageWidth}");
        }
        var before = Lefts();
        var xml = Xml(e);
        e.Wrap = false; Settle();
        Assert.True(e.ExtentWidth > 4 * e.ViewportWidth); // the line goes on
        var after = Lefts();
        for (int i = 0; i < before.Count; i++) Assert.InRange(after[i], before[i] - 15, before[i] + 15); // some room is kept free for the scroll bar
        Fits();
        // Nothing of the note was changed for that
        Assert.Equal(xml, Xml(e));
        Assert.False(e.CanUndo);
        // Another window, larger letters
        window.Width = 480; Fits(); window.Width = 1000; Fits(); window.Width = 700; Fits();
        e.Zoom = 1.6; Fits(); e.Zoom = 1; Fits();
        e.Numbered = false; Settle(); e.Numbered = true; Fits();
        Assert.False(e.CanUndo);
        // What is long in a cell wraps there, and doesn't make the page wider
        double page = e.ExtentWidth;
        In(e, "e"); e.CaretPosition.InsertTextInRun(words + words + " "); Fits();
        Assert.InRange(e.ExtentWidth, page - 2, page + 2);
        window.Width = 640; Fits(); window.Width = 700; Fits();
        e.Undo(); Fits();
        Assert.Equal((xml, false), (Xml(e), e.CanUndo)); // the one step
        // Columns, one that is deleted and comes back, and a new one at the end of the long line
        In(e, "b"); e.AddColumn(); Fits(); Assert.Equal(4, Lefts().Count);
        e.Undo(); Fits();
        In(e, "b"); e.DeleteTable(); Settle(); Assert.Empty(e.Document.Blocks.OfType<Table>());
        e.Undo(); Fits();
        In(e, "b"); e.DeleteTable();
        e.CaretPosition = e.AllParagraphs().First().ContentEnd; e.Focus(); Settle();
        Assert.True(e.HorizontalOffset > 500);
        e.InsertTable(2, 3); Fits();
        Assert.True(e.HorizontalOffset < 20, $"the new table is out of sight: {e.HorizontalOffset}");
        // A table in a cell is as wide as the cell
        var inner = MarkdownParser.Parse("| x | y |\n| --- | --- |\n| z | u |").Blocks.OfType<TableBlock>().Single();
        var outer = (TableBlock)MarkdownParser.Parse(Three).Blocks.Single(b => b is TableBlock);
        outer.Rows[1][1].Blocks.Add(inner); outer.Rows[1][1].Blocks.Add(new Para());
        e.Load(new NoteDoc([.. MarkdownParser.Parse(words).Blocks, outer, new Para()])); Fits();
        var small = Cells(e).SelectMany(c => c.Blocks.OfType<Table>()).Single();
        Assert.Equal(NoteStyles.AroundTables, small.Margin);
        var cells = small.RowGroups[0].Rows[0].Cells;
        Assert.InRange(LeftOf(e, cells[1]) - LeftOf(e, cells[0]), 60, 130);
        // With lines that wrap it is as it was
        e.Wrap = true; Settle();
        Assert.Equal(NoteStyles.AroundTables, Table(e).Margin); Fits();
        // Without long lines nothing can be scrolled sideways, also after the window got narrower or wider
        e.Load(MarkdownParser.Parse(Three)); e.Wrap = false;
        foreach (double wide in new[] { 700d, 450, 1100 }) { window.Width = wide; Fits(); Assert.InRange(e.ExtentWidth, e.ViewportWidth - 25, e.ViewportWidth + 1); }
        window.Close();
    });

    [Fact]
    public void Lines_can_be_changed_and_undone() => Ui.Run(() =>
    {
        var e = Editor();
        var before = Xml(e);
        e.SetTableLook(l => l with { Width = 4 }); // the caret isn't in the table
        Assert.Equal(before, Xml(e)); Assert.Null(e.TableLookHere); Assert.False(e.CanUndo);
        int changes = 0;
        e.TextChanged += (_, _) => changes++;
        In(e, "e");
        var steps = new List<string> { before };
        foreach (var change in new Func<TableLook, TableLook>[] { l => l with { Width = 3 }, l => l with { Color = "#3B82E6" }, l => l with { Lines = TableLines.Outside }, l => l with { Lines = TableLines.Columns }, l => l with { Lines = TableLines.None }, _ => TableLook.Usual })
        {
            int had = changes;
            e.SetTableLook(change);
            Assert.True(changes > had); // so it is saved
            steps.Add(Xml(e));
            var look = e.TableLookHere!;
            var (cell, table) = (Cells(e)[4].BorderThickness, Table(e).BorderThickness);
            var (inside, outside) = look.Lines switch
            {
                TableLines.All => look.Width == 1 ? (new Thickness(0.5), new Thickness(0.5)) : (new Thickness(3, 3, 0, 0), new Thickness(0, 0, 3, 3)), TableLines.Outside => (new Thickness(0), new Thickness(3)),
                TableLines.Columns => (new Thickness(3, 0, 0, 0), new Thickness(0, 0, 3, 0)), _ => (new Thickness(0), new Thickness(0)),
            };
            Assert.Equal((inside, outside), (cell, table));
        }
        Assert.Equal(before, steps[^1]);
        for (int i = steps.Count - 2; i >= 0; i--) { Assert.True(e.Undo()); Ui.Pump(); Assert.Equal(steps[i], Xml(e)); }
        Assert.Equal(DependencyProperty.UnsetValue, Cells(e)[4].ReadLocalValue(TableCell.BorderBrushProperty)); // follows the theme again
        Assert.Equal(new Thickness(0.5), Cells(e)[4].BorderThickness);
        for (int i = 1; i < steps.Count; i++) { Assert.True(e.Redo()); Assert.Equal(steps[i], Xml(e)); }
        // New cells have the lines of the others
        e.SetTableLook(_ => new TableLook(2, "#E5484D"));
        e.AddRow(); e.AddColumn(); e.SplitCell(2, 2);
        Assert.All(Cells(e), c => Assert.Equal((new Thickness(2, 2, 0, 0), Color.FromRgb(0xE5, 0x48, 0x4D)), (c.BorderThickness, ((SolidColorBrush)c.BorderBrush).Color)));
    });

    [Fact]
    public void Cells_rows_and_columns_can_be_shaded() => Ui.Run(() =>
    {
        const string yellow = "#40FFC800", blue = "#382F8CFF";
        var e = Editor();
        var before = Xml(e);
        In(e, "e");
        e.Shade(TablePart.Cell, yellow); Assert.Equal("e", Filled(e)); Assert.Equal(yellow, e.FillHere(TablePart.Cell)); Assert.Equal("", e.FillHere(TablePart.Row));
        e.Shade(TablePart.Row, blue); Assert.Equal("d e f", Filled(e)); Assert.Equal(blue, Block(e).Rows[1][0].Fill);
        e.Shade(TablePart.Column, yellow); Assert.Equal("b d e f h", Filled(e));
        e.Shade(TablePart.Row, null); Assert.Equal("b h", Filled(e));
        e.Shade(TablePart.Table, blue); Assert.Equal("a b c d e f g h i", Filled(e));
        for (int i = 0; i < 5; i++) Assert.True(e.Undo());
        Assert.Equal(before, Xml(e)); Assert.False(e.CanUndo);

        // Several at once
        Select(e, "b", "f"); Assert.Equal("b c e f", string.Join(" ", e.CellsHere().Select(Words)));
        e.Shade(TablePart.Cell, yellow); Assert.Equal("b c e f", Filled(e));
        Select(e, "b", "f"); e.Shade(TablePart.Column, null); Assert.Equal("", Filled(e));
        Select(e, "d", "g"); e.Shade(TablePart.Row, blue); Assert.Equal("d e f g h i", Filled(e));

        // A shaded column goes on in a new row, and a shaded row in a new column, but a shaded row isn't repeated
        In(e, "a"); e.Shade(TablePart.Table, null); e.Shade(TablePart.Row, blue);
        e.AddRow(); Assert.Equal("a b c", Filled(e)); Assert.Equal("a b c/- - -/d e f/g h i", Map(e));
        In(e, "c"); e.AddColumn(); Assert.Equal(4, Cells(e).Count(c => NoteStyles.FillOf(c) == blue));
        In(e, "d"); e.Shade(TablePart.Table, null); e.Shade(TablePart.Column, yellow); e.AddRow(above: true); Assert.Equal(5, Cells(e).Count(c => NoteStyles.FillOf(c) == yellow));

        // In a note that can't be written nothing happens
        In(e, "e"); e.IsReadOnly = true; before = Xml(e);
        e.Shade(TablePart.Cell, blue); e.SetTableLook(l => l with { Width = 6 }); e.SplitCell(2, 2); e.AddRow(); e.AddColumn(); e.DeleteRow(); e.DeleteColumn(); e.DeleteTable(); e.MergeCells();
        Assert.Equal(before, Xml(e));
    });

    [Fact]
    public void A_cell_can_be_split_without_moving_the_others() => Ui.Run(() =>
    {
        var e = Editor();
        var before = Xml(e);
        double b = LeftOf(e, Cell(e, "b")), c = LeftOf(e, Cell(e, "c")), d = LeftOf(e, Cell(e, "d"));
        In(e, "e");
        e.SplitCell(2, 1);
        Assert.Equal("a b b c/d e - f/g h h i", Map(e));
        Ui.Pump();
        Assert.Equal(b, LeftOf(e, Cell(e, "b")), 0.6); Assert.Equal(c, LeftOf(e, Cell(e, "c")), 0.6); Assert.Equal(d, LeftOf(e, Cell(e, "d")), 0.6);
        Assert.Equal((b + c) / 2, LeftOf(e, Cells(e)[5]), 0.6);
        Assert.Equal([1, 0.5, 0.5, 1], Block(e).Widths!);
        Assert.Equal("e", Words(e.CellHere!));
        CheckNumbers(e);

        // The same again in the cell below: it falls into the same halves; in three, the lines are where the thirds are
        In(e, "h"); e.SplitCell(2, 1); Assert.Equal("a b b c/d e - f/g h - i", Map(e)); Assert.Equal(4, Block(e).Widths!.Count);
        In(e, "b"); e.SplitCell(3, 1); Assert.Equal(6, Block(e).Widths!.Count); Ui.Pump();
        var parts = Table(e).RowGroups[0].Rows[0].Cells.Select(x => LeftOf(e, x)).ToList();
        Assert.Equal(5, parts.Count);
        Assert.Equal(parts[2] - parts[1], parts[3] - parts[2], 0.8); Assert.Equal(c, parts[4], 0.8);
        CheckNumbers(e);
        for (int i = 0; i < 3; i++) Assert.True(e.Undo());
        Ui.Pump();
        Assert.Equal(before, Xml(e)); Assert.Equal(3, Table(e).Columns.Count); Assert.Equal(c, LeftOf(e, Cell(e, "c")), 0.6);
        for (int i = 0; i < 3; i++) Assert.True(e.Redo());
        Assert.Equal(6, Table(e).Columns.Count);
        while (e.CanUndo) e.Undo();

        // Into rows: what is beside it reaches over all of them
        In(e, "e"); e.Shade(TablePart.Cell, "#40FFC800"); e.SplitCell(1, 3);
        Assert.Equal("a b c/d e f/d - f/d - f/g h i", Map(e));
        Assert.Equal(3, Cells(e).Count(x => NoteStyles.FillOf(x) != null));
        Assert.Null(Block(e).Widths);
        Ui.Pump(); Assert.True(TopOf(Cell(e, "h")) > TopOf(Cell(e, "e")) + 60);
        CheckNumbers(e);
        // Several at once
        e.Undo(); Select(e, "b", "f"); e.SplitCell(2, 1); Assert.Equal("a b - c -/d e - f -/g h h i i", Map(e)); CheckNumbers(e);
        e.Undo(); Select(e, "d", "f"); e.SplitCell(1, 2); Assert.Equal("a b c/d e f/- - -/g h i", Map(e)); CheckNumbers(e);
        e.Undo(); In(e, "e"); e.SplitCell(1, 3);
        // Both ways
        In(e, "a"); e.SplitCell(2, 2); Assert.Equal("a - b c/- - b c/d d e f/d d - f/d d - f/g g h i", Map(e));
        CheckNumbers(e);
        // Rows and columns still come and go whole
        In(e, "d"); e.AddRow(); Assert.Equal("a - b c/- - b c/d d e f/d d - f/d d - f/- - - -/g g h i", Map(e)); Assert.Equal(2, Table(e).RowGroups[0].Rows[5].Cells[0].ColumnSpan);
        In(e, "e"); e.AddRow(); Assert.Equal("a - b c/- - b c/d d e f/d d - f/d d - f/d d - f/- - - -/g g h i", Map(e));
        In(e, "e"); e.DeleteRow(); Assert.Equal("a - b c/- - b c/d d - f/d d - f/d d - f/- - - -/g g h i", Map(e));
        In(e, "a"); e.DeleteRow(); Assert.Equal("- - b c/d d - f/d d - f/d d - f/- - - -/g g h i", Map(e));
        In(e, "d"); e.DeleteColumn(); Assert.Equal("b c/- f/- f/- f/- -/h i", Map(e));
        CheckNumbers(e);
        while (e.CanUndo) e.Undo();
        Assert.Equal(before, Xml(e));
    });

    [Fact]
    public void Cells_can_be_merged_and_split_again() => Ui.Run(() =>
    {
        var e = Editor();
        In(e, "a"); Assert.False(e.CanMerge);
        Select(e, "a", "b"); Assert.True(e.CanMerge); e.MergeCells();
        Assert.Equal("a+b a+b c/d e f/g h i", Map(e)); Assert.Equal((2, 1), e.SpanHere);
        CheckNumbers(e);
        // One that is cut through comes along whole
        Select(e, "e", "f"); e.MergeCells(); Assert.Equal("a+b a+b c/d e+f e+f/g h i", Map(e));
        Select(e, "c", "e+f"); e.MergeCells(); Assert.DoesNotContain("!", Map(e));
        while (e.CanUndo) e.Undo();
        Assert.Equal("a b c/d e f/g h i", Map(e));

        Select(e, "e", "i"); e.MergeCells(); Assert.Equal("a b c/d e+f+h+i e+f+h+i/g e+f+h+i e+f+h+i", Map(e)); Assert.Equal((2, 2), e.SpanHere);
        CheckNumbers(e);
        e.SplitCell(2, 2); Assert.Equal("a b c/d e+f+h+i -/g - -", Map(e)); Assert.Null(Block(e).Widths);
        while (e.CanUndo) e.Undo();
        // Two whole rows become one, and all of it one cell
        Select(e, "a", "f"); e.MergeCells(); Assert.Equal(2, Block(e).Rows.Count); Assert.Equal("a+b+c+d+e+f a+b+c+d+e+f a+b+c+d+e+f/g h i", Map(e));
        e.Undo(); Assert.Equal("a b c/d e f/g h i", Map(e));
        Select(e, "a", "i"); e.MergeCells(); Assert.Single(Cells(e)); CheckNumbers(e);
        In(e, Words(Cells(e)[0])); e.DeleteRow(); Assert.Empty(e.Document.Blocks.OfType<Table>()); e.Undo(); Assert.Single(Cells(e));
    });

    [Fact]
    public void Tab_in_the_last_cell_makes_a_row() => Ui.Run(() =>
    {
        var e = Editor();
        In(e, "h"); e.SplitCell(2, 1); In(e, "i"); e.SetTableLook(l => l with { Width = 3 });
        void Tab() { Keyboard.Focus(e); var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(e)!, 0, Key.Tab) { RoutedEvent = Keyboard.PreviewKeyDownEvent }; e.RaiseEvent(key); if (!key.Handled) { key.RoutedEvent = Keyboard.KeyDownEvent; e.RaiseEvent(key); } }
        Tab();
        Assert.Equal("a b b c/d e e f/g h - i/- - - -", Map(e)); Assert.Equal(Cells(e)[10], e.CellHere);
        Assert.All(Cells(e), c => Assert.Equal(new Thickness(3, 3, 0, 0), c.BorderThickness));
        e.Undo(); Assert.Equal("a b b c/d e e f/g h - i", Map(e));
    });

    [Fact]
    public void Marks_stay_with_their_words_when_cells_move() => Ui.Run(() =>
    {
        var e = Editor();
        In(e, "e"); e.SplitCell(1, 2);
        In(e, "f"); e.ToggleMark(e.RowHere);
        In(e, "h"); e.ToggleMark(e.RowHere);
        string Marked() => string.Join(" ", e.Marks().Select(m => new TextRange(m.Place.Paragraph!.ContentStart, m.Place.Paragraph.ContentEnd).Text));
        Assert.Equal("f h", Marked());
        In(e, "e"); e.DeleteRow(); Ui.Pump(); // f begins in the row that goes, and stays
        Assert.Equal("a b c/d - f/g h i", Map(e)); Assert.Equal("f h", Marked());
        Select(e, "h", "i"); e.MergeCells(); Ui.Pump(); Assert.Equal("f h", Marked());
        e.Undo(); e.Undo(); Ui.Pump(); Assert.Equal("a b c/d e f/d - f/g h i", Map(e)); Assert.Equal("f h", Marked());
    });

    // Many changes one after the other: the table has neither holes nor overlaps, and each step can be undone and done again
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(101)]
    [InlineData(206)]
    public void Any_order_of_changes_works(int seed) => Ui.Run(() =>
    {
        var e = Editor();
        var random = new Random(seed);
        var steps = new List<string> { Xml(e) };
        string[] fills = ["#40FFC800", "#382F8CFF"];
        for (int i = 0; i < 60; i++)
        {
            var cells = Cells(e);
            var cell = cells[random.Next(cells.Count)];
            e.CaretPosition = cell.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
            var before = Xml(e);
            var grid = TablePlaces.Of(Block(e));
            bool large = grid.Max(p => p.Right) > 9 || grid.Max(p => p.Below) > 9;
            switch (random.Next(large ? 4 : 0, 15))
            {
                case 0: e.SplitCell(random.Next(1, 4), random.Next(2, 4)); break;
                case 1: e.SplitCell(random.Next(2, 4), 1); break;
                case 2: e.AddRow(random.Next(2) == 0); break;
                case 3: e.AddColumn(random.Next(2) == 0); break;
                case 4: if (cells.Count > 4) e.DeleteRow(); break;
                case 5: if (cells.Count > 4) e.DeleteColumn(); break;
                case 6:
                    var other = cells[random.Next(cells.Count)];
                    e.Selection.Select(cell.ContentStart.GetInsertionPosition(LogicalDirection.Forward), other.ContentEnd.GetInsertionPosition(LogicalDirection.Backward));
                    if (e.CanMerge) e.MergeCells();
                    break;
                case 7: e.Shade((TablePart)random.Next(4), fills[random.Next(2)]); break;
                case 8: e.SetTableLook(l => l with { Width = random.Next(1, 5), Lines = (TableLines)random.Next(5) }); break;
                case 9: e.Selection.Text = "w" + i; break;
                case 10:
                    var to = cells[random.Next(cells.Count)];
                    e.Selection.Select(cell.ContentStart.GetInsertionPosition(LogicalDirection.Forward), to.ContentEnd.GetInsertionPosition(LogicalDirection.Backward));
                    e.AlignCells(random.Next(3) == 0 ? null : (ParaAlign)random.Next(3), (CellAlign)random.Next(3));
                    break;
                case 11: cell.ContentEnd.GetInsertionPosition(LogicalDirection.Backward).InsertParagraphBreak(); break;
                case 12 or 13 or 14:
                    // A line near this cell is dragged, sometimes only for it, and sometimes put back
                    Ui.Pump();
                    var around = cell.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetCharacterRect(LogicalDirection.Forward);
                    var way = random.Next(3) switch { 0 => new Vector(-1, 0), 1 => new Vector(1, 0), _ => new Vector(0, 1) };
                    var found = Enumerable.Range(0, 600).Select(n => new Point(around.Left + 2, (around.Top + around.Bottom) / 2) + way * n).Cast<Point?>().FirstOrDefault(p => e.TableLineAt(p!.Value) != null);
                    if (found is not { } hold) break;
                    int clicks = random.Next(6) == 0 ? 2 : 1;
                    bool keep = random.Next(4) > 0;
                    Assert.True(e.PressLine(hold, clicks, random.Next(3) == 0));
                    if (clicks == 2) break;
                    e.DragLine(hold + new Vector(random.Next(-80, 80), random.Next(-30, 60))); e.DragLine(hold + new Vector(random.Next(-120, 120), random.Next(-30, 60)));
                    e.EndSizing(keep);
                    if (!keep) Assert.Equal(before, Xml(e));
                    break;
            }
            if (e.Document.Blocks.OfType<Table>().FirstOrDefault() == null) { e.Undo(); }
            Assert.DoesNotContain("!", Map(e));
            Assert.Equal(TablePlaces.Of(Block(e)).Max(p => p.Right), Table(e).Columns.Count);
            // Written and read again it is the same table
            Assert.Equal(Xml(e), Xml(Editor(DocXml.Read(Xml(e)))));
            if (Xml(e) != before) steps.Add(Xml(e));
            CheckRoom(e, $"step {i}");
            if (i % 5 == 0) CheckNumbers(e);
        }
        Assert.True(steps.Count > 30);
        var last = steps[^1];
        int undone = 0;
        while (e.CanUndo && undone++ < 200) { e.Undo(); Assert.DoesNotContain("!", Map(e)); Assert.Equal(TablePlaces.Of(Block(e)).Max(p => p.Right), Table(e).Columns.Count); }
        Assert.Equal(steps[0], Xml(e)); CheckRoom(e, "undone");
        while (e.CanRedo && undone-- > -200) { e.Redo(); if (undone % 7 == 0) CheckRoom(e, $"redo {undone}"); }
        Assert.Equal(last, Xml(e)); CheckRoom(e, "done again");
        CheckNumbers(e);
    });

    // Each cell has the room above its text that it should have by the way it is now, however it came there
    private static void CheckRoom(NoteEditor e, string when)
    {
        Ui.Pump();
        foreach (var band in Table(e).RowGroups.SelectMany(NoteEditor.Bands))
            foreach (var (cell, above, below) in new CellRoom(e, e.Zoom).Look(band)!)
                Assert.True(Math.Abs(above - (cell.Padding.Top - NoteStyles.InCells.Top)) < 0.6 && Math.Abs(below - (cell.Padding.Bottom - NoteStyles.InCells.Bottom)) < 0.6, $"{when}: {cell.Padding.Top - NoteStyles.InCells.Top} and {cell.Padding.Bottom - NoteStyles.InCells.Bottom} instead of {above} and {below}");
        // The table takes as much of the room as is written on it
        double takes = e.TextWidth - Table(e).Margin.Right, lines = Table(e).BorderThickness.Left + Table(e).BorderThickness.Right; Assert.True(Math.Abs(takes - lines - (e.TextWidth - lines) * NoteStyles.GetTableShare(Table(e))) < 1.1, $"{when}: it takes {takes} of {e.TextWidth}, and not {NoteStyles.GetTableShare(Table(e))} of it");
    }

    [Fact]
    public void Other_programs_and_paper_get_the_look_too() => Ui.Run(() =>
    {
        var e = Editor();
        In(e, "e"); e.SplitCell(2, 1); In(e, "d"); e.SplitCell(1, 2);
        e.SetTableLook(_ => new TableLook(3, "#3B82E6", TableLines.Rows)); In(e, "a"); e.Shade(TablePart.Row, "#40FFC800");
        var doc = e.Read();
        Assert.Equal("above\na\tb\t\tc\nd\te\t\tf\n\t\t\t\ng\th\t\ti\n\nbelow", PlainText.Write(doc));
        Assert.Contains("| **a** | **b** |  | **c** |\n| --- | --- | --- | --- |\n| d | e |  | f |", MarkdownWriter.Write(doc));
        var html = HtmlWriter.Fragment(doc, new FakeImages());
        Assert.Contains("border-top:3px solid #3B82E6", html); Assert.Contains("background-color:#FFF1BF", html);
        var back = HtmlParser.Parse(html, new FakeImages()).Blocks.OfType<TableBlock>().Single();
        Assert.Equal(new TableLook(3, "#3B82E6", TableLines.Rows), back.Look);
        Assert.Equal([1, 0.5, 0.5, 1], back.Widths!.Select(w => Math.Round(w * 3 / 100, 2)));
        Assert.Equal("#40FFC700", back.Rows[0][0].Fill![..7] + "00"); Assert.Null(back.Rows[1][0].Fill);
        Assert.Equal(2, back.Rows[1][1].RowSpan);

        // Colors of a page elsewhere: stripes of gray don't count, and dark ones are made so that words on them can be read
        var web = HtmlParser.Parse("<table><tr style='background:#1F4E79'><td>x</td><td bgcolor='#FFF2CC'>y</td></tr><tr><td style='background-color:#f5f5f5'>z</td><td>w</td></tr></table>", new FakeImages()).Blocks.OfType<TableBlock>().Single();
        Assert.Equal(0x73, NoteColor.Parse(web.Rows[0][0].Fill)!.Value.A, 1.0); Assert.Equal("#FFF2CC", NoteColor.OnPaper(web.Rows[0][1].Fill)); Assert.Null(web.Rows[1][0].Fill); Assert.Equal(TableLook.Usual, web.Look);

        // Rich text, as Word reads it: each cell has its lines, its color and its width
        var rich = Exporter.Rtf(doc, NoteLook.Default, new FakeImages());
        var signs = System.Text.Encoding.Latin1.GetString(rich);
        Assert.Contains(@"\clbrdrt\brdrs\brdrw45", signs); Assert.Contains(@"\clbrdrl\brdrnone", signs); Assert.Contains(@"\cellx3120", signs); Assert.Contains(@"\cellx4680", signs);
        var again = Exporter.FromRtf(rich, NoteLook.Default, new FakeImages()).Blocks.OfType<TableBlock>().Single();
        Assert.Equal((2, 2), (again.Rows[0][1].ColumnSpan, again.Rows[1][1].RowSpan)); Assert.Equal("#FFF1BF", NoteColor.OnPaper(again.Rows[0][0].Fill)); Assert.Null(again.Rows[1][0].Fill);

        // On paper the colors aren't see-through, and the lines the same
        var paper = new DocBuilder(new FakeImages(), NoteLook.Default, true).Build(doc).Blocks.OfType<Table>().Single();
        Assert.Equal(Color.FromRgb(0xFF, 0xF1, 0xBF), ((SolidColorBrush)paper.RowGroups[0].Rows[0].Cells[0].Background).Color);
        Assert.Equal(new Thickness(0, 0, 0, 3), paper.BorderThickness);
    });

    [Fact]
    public void Copying_takes_the_cells_that_are_selected() => Ui.Run(() =>
    {
        var e = Editor("above\n\n| a | some words | c |\n| --- | --- | --- |\n| d | e | f |\n\nbelow");
        In(e, "e"); e.Shade(TablePart.Cell, "#40FFC800"); e.SplitCell(2, 1);
        // Words in a cell are words
        var map = new TextMap(e.Document);
        int at = map.Text.IndexOf("words", StringComparison.Ordinal);
        e.Selection.Select(map.At(at, false)!, map.At(at + 5, true)!);
        Assert.Equal("words", PlainText.Write(e.ReadSelection())); Assert.IsType<Para>(Assert.Single(e.ReadSelection().Blocks));
        // Columns next to each other are a table of these
        e.Selection.Select(Cell(e, "some words").ContentStart.GetInsertionPosition(LogicalDirection.Forward), Cell(e, "f").ContentEnd.GetInsertionPosition(LogicalDirection.Backward));
        var part = (TableBlock)Assert.Single(e.ReadSelection().Blocks);
        Assert.Equal("some words\t\tc\ne\t\tf", PlainText.Write(new NoteDoc([part])));
        Assert.Equal([0.5, 0.5, 1], part.Widths!); Assert.Equal("#40FFC800", part.Rows[1][0].Fill);
        // All of it is all of it
        e.SelectAll(); Assert.Equal(DocXml.Write(e.Read()), DocXml.Write(e.ReadSelection()));
    });

    [Fact]
    public void Tables_from_elsewhere_with_empty_and_short_rows_can_be_changed() => Ui.Run(() =>
    {
        const string cell = "<p><r>{0}</r></p></td>";
        static string P(string words) => string.Format(cell, words);
        var e = Editor(DocXml.Read($"<note><t><tr><td rs=\"3\">{P("a")}<td rs=\"2\" cs=\"2\">{P("b")}</tr><tr/><tr><td>{P("c")}</tr><tr><td>{P("d")}</tr><tr><td>{P("g")}<td>{P("h")}</tr></t></note>"));
        Assert.Equal(4, Table(e).RowGroups[0].Rows.Count);
        Assert.Equal("a b b/a c !0/d !0 !0/g h !0", Map(e));
        // Where a cell is missing, the one beside it draws the line
        In(e, "a"); e.SetTableLook(l => l with { Width = 2 }); Assert.Equal((new Thickness(2), new Thickness(2, 2, 0, 0)), (Cell(e, "c").BorderThickness, Cell(e, "a").BorderThickness));
        In(e, "c"); e.AddColumn(); Assert.DoesNotContain("!", Map(e)); CheckNumbers(e); Assert.Equal(new Thickness(2, 2, 0, 0), Cell(e, "c").BorderThickness);
        In(e, "a"); e.SplitCell(2, 3); Assert.DoesNotContain("!", Map(e)); CheckNumbers(e);
        In(e, "d"); e.DeleteRow(); In(e, "b"); e.DeleteRow(); Assert.DoesNotContain("!", Map(e));
        while (e.CanUndo) e.Undo();
        Assert.StartsWith("a b b", Map(e));
    });

    [Fact]
    public void The_menu_does_it_all_and_it_is_saved() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("new");
        var e = app.Window.Page!.Editor;
        var menu = (MenuItem)app.Window.FindName("TableMenu");
        List<MenuItem> Open() { menu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent, menu)); return menu.Items.OfType<MenuItem>().ToList(); }
        static string Name(MenuItem m) => m.Header as string is { } text ? text.Replace("_", "") : System.Windows.Automation.AutomationProperties.GetName(m);
        void Pick(string first, string? second = null)
        {
            var item = Open().Single(m => Name(m) == first);
            Assert.True(item.IsEnabled, first);
            if (second != null) item = item.Items.OfType<MenuItem>().Single(m => Name(m) == second);
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item));
            Ui.Pump();
        }
        // Outside a table there is only one thing to do
        Assert.Equal(["Insert a table..."], Open().Where(m => m.IsEnabled).Select(Name));
        e.InsertTable(2, 2); e.InsertText("x");
        Pick("Line thickness", "Thicker"); Pick("Line color", "Red"); Pick("Lines to show", "Outline only");
        Assert.Equal(new TableLook(3, "#E5484D", TableLines.Outside), e.TableLookHere);
        Assert.True(Open().Single(m => Name(m) == "Lines to show").Items.OfType<MenuItem>().Single(m => Name(m) == "Outline only").IsChecked);
        Pick("Lines to show", "No lines"); Pick("Line thickness", "Thin (usual)"); Assert.Equal(TableLines.All, e.TableLookHere!.Lines); // they can be seen again
        Pick("Line color", "Like the theme"); Assert.Equal(TableLook.Usual, e.TableLookHere);
        Pick("Shade the row", "Yellow"); Pick("Shade the column", "Strong blue"); Pick("Shade the cell", "No shading"); Pick("Shade the whole table", "Green"); Pick("Shade the cell", "Pink");
        Assert.True(Open().Single(m => Name(m) == "Shade the cell").Items.OfType<MenuItem>().Single(m => Name(m) == "Pink").IsChecked);
        Pick("Add a row above"); Pick("Add a row below"); Pick("Add a column to the left"); Pick("Add a column to the right"); Assert.Equal((4, 4), (Block(e).Rows.Count, Block(e).Rows[0].Count));
        Pick("Delete the row"); Pick("Delete the column"); Assert.Equal((3, 3), (Block(e).Rows.Count, Block(e).Rows[0].Count));
        Assert.False(Open().Single(m => Name(m) == "Merge the selected cells").IsEnabled);
        In(e, "x"); e.SplitCell(2, 2);
        var xml = Xml(e);
        app.Window.SaveEverything();
        Assert.Equal(xml, DocXml.Write(app.Work.Read(app.Window.Page.Note)));
        Pick("Delete the table"); Assert.Empty(e.Document.Blocks.OfType<Table>());
    });

    [Fact]
    public void The_new_note_button_stands_beside_the_new_folder_button() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("new"); Ui.Pump(); Ui.Wait(100);
        var (note, folder) = ((Button)app.Window.FindName("NewNoteButton"), (Button)app.Window.FindName("FolderButton"));
        var (a, b) = (note.TransformToVisual(app.Window).TransformBounds(new Rect(note.RenderSize)), folder.TransformToVisual(app.Window).TransformBounds(new Rect(folder.RenderSize)));
        Assert.Equal(a.Top, b.Top, 0.5); Assert.Equal(a.Size, b.Size); Assert.InRange(b.Left - a.Right, 0, 6);
        Assert.InRange(a.Width, 20, 40);
    });
}
