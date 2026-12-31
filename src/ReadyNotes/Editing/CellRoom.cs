using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

/// <summary>
/// Puts what a cell holds in its middle or at its bottom, and makes rows as high as they are to be. In Windows' tables everything
/// begins at the top of its cell, and a row is just as high as what is in it. So once the text is laid out, this looks how much higher
/// a row is, or has to be, than one of its cells needs, and gives that cell more room above and below its text. The room is kept
/// beside the cell and not in the note: it is nothing to save or to undo.
/// </summary>
/// <param name="trying">A row that is shown this high for now, whatever is written on it.</param>
internal sealed class CellRoom(Visual on, double zoom, (TableRow Row, double Height)? trying = null)
{
    /// <summary>Whether a row has a height of its own or something in these rows isn't at the top, or has to go back there.</summary>
    public static bool IsNeeded(IEnumerable<TableRow> rows) => rows.Any(r => NoteStyles.GetRowHeight(r) > 0 || r.Cells.Any(c => NoteStyles.GetCellAlign(c) != CellAlign.Top || NoteStyles.HasMoreRoom(c)));

    private double Least(TableRow row) => trying is { } now && now.Row == row ? now.Height : NoteStyles.GetRowHeight(row);

    /// <summary>All tables, those in cells too.</summary>
    public static IEnumerable<Table> Tables(BlockCollection blocks)
    {
        foreach (var block in blocks)
        {
            if (block is List list) foreach (var inner in list.ListItems.SelectMany(i => Tables(i.Blocks))) yield return inner;
            if (block is Section section) foreach (var inner in Tables(section.Blocks)) yield return inner;
            if (block is not Table table) continue;
            yield return table;
            foreach (var inner in table.RowGroups.SelectMany(g => g.Rows).SelectMany(r => r.Cells).SelectMany(c => Tables(c.Blocks))) yield return inner;
        }
    }

    /// <summary>
    /// How much more room each cell of these rows, which belong together, has to have above and below its text. Null when they aren't laid out.
    /// </summary>
    /// <param name="highest">Rows higher than this, which go on over several pages, begin at the top. None is made higher.</param>
    public List<(TableCell Cell, double Above, double Below)>? Look(List<TableRow> rows, double highest = double.PositiveInfinity)
    {
        if (Measure(rows, highest) is not var (places, needs, heights)) return null;
        return places.Select((p, i) =>
        {
            double all = Sum(heights, p, p.Below), free = all > highest ? 0 : Math.Max(0, all - needs[i]);
            // On half pixels, and never more than there is: the row would get higher
            double above = NoteStyles.GetCellAlign(p.Cell) switch { CellAlign.Middle => Math.Floor(free) / 2, CellAlign.Bottom => Math.Floor(free * 2) / 2, _ => 0 };
            // The cells that end in a row with a height of its own fill it
            return (p.Cell, above, Least(rows[p.Below - 1]) > 0 ? Math.Floor((free - above) * 20) / 20 : 0);
        }).ToList();
    }

    /// <summary>How high this row is as high as what is in it, among those it belongs together with. Null when they aren't laid out.</summary>
    public double? Natural(List<TableRow> rows, TableRow row) => new CellRoom(on, zoom, (row, 0)).Measure(rows) is var (_, _, heights) ? heights[rows.IndexOf(row)] : null;

    private static double Sum(double[] heights, CellPlace<TableCell> p, int to) { double all = 0; for (int r = p.Row; r < to; r++) all += heights[r]; return all; }

    // What each cell needs, and how high the rows are by that
    private (List<CellPlace<TableCell>> Places, double[] Needs, double[] Heights)? Measure(List<TableRow> rows, double highest = double.PositiveInfinity)
    {
        var places = TablePlaces.Of(rows.Select(r => (IEnumerable<TableCell>)r.Cells).ToList(), c => (c.RowSpan, c.ColumnSpan));
        var needs = new double[places.Count];
        for (int i = 0; i < places.Count; i++)
        {
            if (Extent(places[i].Cell.Blocks) is not { } text) return null;
            var (cell, inside) = (places[i].Cell, NoteStyles.InCells);
            needs[i] = text.Bottom - text.Top + inside.Top + inside.Bottom + cell.BorderThickness.Top + cell.BorderThickness.Bottom;
        }
        // A cell over several rows makes only the last of them higher, by what the others leave over
        var heights = rows.Select(r => Math.Min(highest, Least(r))).ToArray();
        for (int r = 0; r < rows.Count; r++)
            for (int i = 0; i < places.Count; i++)
                if (places[i].Below - 1 == r) heights[r] = Math.Max(heights[r], needs[i] - Sum(heights, places[i], r));
        return (places, needs, heights);
    }

    /// <summary>Where a cell begins and ends on the screen, by what it holds. Null when it isn't laid out.</summary>
    public (double Top, double Bottom)? Box(TableCell cell) =>
        Extent(cell.Blocks) is { } text ? ((text.Top - cell.Padding.Top - cell.BorderThickness.Top) * zoom, (text.Bottom + cell.Padding.Bottom + cell.BorderThickness.Bottom) * zoom) : null;

    // ---- How much room the contents take ------------------------------------------------------------------------------

    private (double Top, double Bottom)? Extent(BlockCollection blocks) =>
        blocks.FirstBlock is { } first && Edge(first, true) is { } top && Edge(blocks.LastBlock, false) is { } bottom ? (top, bottom) : null;

    // Where a block begins or ends, with the room around it. Where nothing is between its margin and that of the first or last one in it, the larger counts.
    private double? Edge(Block block, bool top, double margin = 0)
    {
        double Of(Thickness t) => (top ? t.Top : t.Bottom) is var side && double.IsNaN(side) ? 0 : side;
        margin = Math.Max(margin, Of(block.Margin));
        double frame = Of(block.BorderThickness) + Of(block.Padding), passed = frame > 0 ? 0 : margin;
        double? inner = null;
        switch (block)
        {
            case Paragraph p: inner = Line(p, top); passed = 0; break;
            case BlockUIContainer { Child: FrameworkElement child }: inner = Side(child, top); passed = 0; break;
            case List list when (top ? list.ListItems.FirstListItem : list.ListItems.LastListItem) is { } item: inner = Edge(top ? item.Blocks.FirstBlock : item.Blocks.LastBlock, top, passed); break;
            case Section section when section.Blocks.Count > 0: inner = Edge(top ? section.Blocks.FirstBlock : section.Blocks.LastBlock, top, passed); break;
            case Table table:
                passed = 0;
                var places = TablePlaces.Of(table.RowGroups.SelectMany(g => g.Rows).Select(r => (IEnumerable<TableCell>)r.Cells).ToList(), c => (c.RowSpan, c.ColumnSpan));
                int last = places.Select(p => p.Below).DefaultIfEmpty().Max();
                foreach (var cell in places.Where(p => top ? p.Row == 0 : p.Below == last).Select(p => p.Cell))
                {
                    if (Extent(cell.Blocks) is not { } text) return null;
                    inner = top ? Math.Min(inner ?? double.MaxValue, text.Top - cell.Padding.Top - cell.BorderThickness.Top) : Math.Max(inner ?? double.MinValue, text.Bottom + cell.Padding.Bottom + cell.BorderThickness.Bottom);
                }
                break;
        }
        // What was passed on is in it already
        double more = frame + (passed > 0 ? 0 : margin);
        return inner is { } at ? top ? at - more : at + more : null;
    }

    // The top of a paragraph's first line or the bottom of its last one: that of the largest letters or pictures in it
    private double? Line(Paragraph p, bool top)
    {
        double? edge = null;
        void See(double? at) { if (at is { } y) edge = edge is not { } now ? y : top ? Math.Min(now, y) : Math.Max(now, y); }
        void At(TextPointer? place, LogicalDirection side) { if (place?.GetCharacterRect(side) is { IsEmpty: false } box) See((top ? box.Top : box.Bottom) / zoom); }
        if (top) At(p.ContentStart.GetInsertionPosition(LogicalDirection.Forward), LogicalDirection.Forward);
        else
        {
            var end = p.ContentEnd.GetInsertionPosition(LogicalDirection.Backward);
            At(end, LogicalDirection.Backward);
            if (p.Inlines.LastInline is not Run) At(end, LogicalDirection.Forward); // the empty line after a line break
        }
        // Words that all look the same are most of what cells hold, and there one look is enough
        if (p.Inlines.Count == 1 && p.Inlines.FirstInline is Run) return edge;
        foreach (var inline in Places.Flat(p.Inlines))
            if (inline is InlineUIContainer { Child: FrameworkElement child }) See(Side(child, top));
            else if (inline is Run run && run.ContentStart.CompareTo(run.ContentEnd) != 0) At(top ? run.ContentStart : run.ContentEnd, top ? LogicalDirection.Forward : LogicalDirection.Backward);
        return edge;
    }

    private double? Side(FrameworkElement child, bool top)
    {
        if (!child.IsDescendantOf(on)) return null;
        var box = child.TransformToAncestor(on).TransformBounds(new Rect(child.RenderSize));
        return top ? box.Top / zoom - child.Margin.Top : box.Bottom / zoom + child.Margin.Bottom;
    }

    // ---- On paper -----------------------------------------------------------------------------------------------------

    /// <summary>For a document that goes on paper. It has to be laid out once as in a window, where one can see how high its rows are.</summary>
    public static void ForPaper(FlowDocument flow, double highest)
    {
        if (!Tables(flow.Blocks).Any(t => IsNeeded(t.RowGroups.SelectMany(g => g.Rows)))) return;
        var around = flow.PagePadding;
        var window = new RichTextBox { Document = flow, IsDocumentEnabled = true, IsUndoEnabled = false, BorderThickness = new Thickness(0), Padding = new Thickness(0), VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden };
        try
        {
            var size = new Size(flow.PageWidth + 20, 1000);
            window.ApplyTemplate();
            window.Measure(size);
            flow.PagePadding = around; // the text box sets one of its own
            window.Measure(size);
            window.Arrange(new Rect(size));
            window.UpdateLayout();
            var room = new CellRoom(window, 1);
            var all = Tables(flow.Blocks).SelectMany(t => t.RowGroups).SelectMany(NoteEditor.Bands).Where(IsNeeded).SelectMany(b => room.Look(b, highest) ?? []).ToList();
            foreach (var (cell, above, below) in all) NoteStyles.SetMoreRoom(cell, above, below);
        }
        finally
        {
            window.Document = new FlowDocument();
            flow.PagePadding = around;
        }
    }
}
