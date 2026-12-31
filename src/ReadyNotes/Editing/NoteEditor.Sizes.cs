using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

/// <summary>A line of a table that can be dragged: the one at the right of a column, or the one below a row.</summary>
/// <param name="At">How many columns are left of it, or how many rows above it.</param>
/// <param name="Cell">The cell beside it at which the mouse is.</param>
internal sealed record TableLine(Table Table, bool IsColumn, int At, TableCell Cell);

// How wide the columns of a table are and how high its rows, changed by dragging the lines between them
public sealed partial class NoteEditor
{
    private const double Slim = 24;        // no column is made slimmer than this
    private const double SlowLayout = 150; // milliseconds: a table that takes longer to show changes only at the end

    public SizeLayer? Sizes { get; private set; }

    // ---- Where the lines are ------------------------------------------------------------------------------------------

    // The columns of a table on the page, seen at the usual zoom: the left edge of each, and the right one of the last. Room is what the table could take.
    private sealed record Frame(double Left, double Room, double[] Edges)
    {
        public int Columns => Edges.Length - 1;
        public double Width => Edges[^1] - Edges[0];
        public double[] Widths => [.. Enumerable.Range(0, Columns).Select(i => Edges[i + 1] - Edges[i])];
    }

    private static List<TableRow> RowsOf(Table table) => table.RowGroups.SelectMany(g => g.Rows).ToList();

    private static List<CellPlace<TableCell>> PlacesOf(Table table) => TablePlaces.Of(RowsOf(table).Select(r => (IEnumerable<TableCell>)r.Cells).ToList(), c => (c.RowSpan, c.ColumnSpan));

    private Frame? FrameOf(Table table, List<CellPlace<TableCell>>? places = null)
    {
        if (RoomFor(table) is not var (left, room) || table.Columns.Count == 0) return null;
        int columns = (places ?? PlacesOf(table)).Select(p => p.Right).DefaultIfEmpty().Max();
        if (columns == 0 || columns > table.Columns.Count) return null;
        double all = table.Columns.Take(columns).Sum(c => c.Width.Value), width = Math.Max(1, room - (table.Margin.Right - FullMargin(table).Right));
        var edges = new double[columns + 1];
        edges[0] = left;
        for (int i = 0; i < columns; i++) edges[i + 1] = edges[i] + width * table.Columns[i].Width.Value / all;
        return new Frame(left, room, edges);
    }

    // The margin a table has when it takes all the room
    private static Thickness FullMargin(Table table) => (table.Parent as FrameworkContentElement)?.TryFindResource(NoteStyles.AroundTablesKey) as Thickness? ?? NoteStyles.AroundTables;

    // What the cells of a table can take across
    private (double Left, double Width)? RoomFor(Table table)
    {
        if (RoomIn(table.Parent) is not var (left, width)) return null;
        var (margin, line) = (FullMargin(table), table.BorderThickness);
        return (left + margin.Left + line.Left, Math.Max(1, width - margin.Left - margin.Right - line.Left - line.Right));
    }

    // What a table leaves free is in its margin. That is kept beside the table and not in the note: it changes with the window. True when it is another one now
    private bool FitAcross(Table table)
    {
        double share = NoteStyles.GetTableShare(table);
        if (share == 1 || RoomFor(table) is not var (_, room)) return LeaveFree(table, 0);
        return LeaveFree(table, room * (1 - share));
    }

    private static bool LeaveFree(Table table, double width)
    {
        bool has = table.Resources.Contains(NoteStyles.AroundTablesKey);
        if (width <= 0)
        {
            if (has) table.Resources.Remove(NoteStyles.AroundTablesKey);
            return has;
        }
        var around = FullMargin(table);
        around.Right = Math.Round(around.Right + width, 1);
        if (has && around.Equals(table.Resources[NoteStyles.AroundTablesKey])) return false;
        table.Resources[NoteStyles.AroundTablesKey] = around;
        return true;
    }

    // The room for the text in something
    private (double Left, double Width)? RoomIn(DependencyObject? holder)
    {
        switch (holder)
        {
            case FlowDocument d:
                double page = double.IsNaN(d.PageWidth) ? ViewportWidth : d.PageWidth;
                return page > 0 ? (d.PagePadding.Left, page - d.PagePadding.Left - d.PagePadding.Right) : null;
            case TableCell cell when TableOf(cell) is { } table:
                var places = PlacesOf(table);
                if (FrameOf(table, places) is not { } frame || places.FirstOrDefault(p => p.Cell == cell) is not { } here) return null;
                double from = frame.Edges[here.Column] + Sides(cell).Left;
                return (from, frame.Edges[here.Right] - Sides(cell).Right - from);
            case TextElement { Parent: { } parent } e when RoomIn(parent) is var (left, width): return (left + Sides(e).Left, width - Sides(e).Left - Sides(e).Right);
            default: return null;
        }
    }

    // The margin, line and padding of something in the text, at its left and right
    private static (double Left, double Right) Sides(TextElement of)
    {
        var all = of switch
        {
            Block b => new[] { b.Margin, b.BorderThickness, b.Padding }, ListItem i => [i.Margin, i.BorderThickness, i.Padding], TableCell c => [c.BorderThickness, c.Padding], _ => [],
        };
        static double Known(double side) => double.IsNaN(side) ? 0 : side;
        return (all.Sum(t => Known(t.Left)), all.Sum(t => Known(t.Right)));
    }

    private double AcrossOnScreen(double x) => NumbersWidth + (x - HorizontalOffset) * Zoom;
    private double DownOnScreen(double y) => (y - VerticalOffset) * Zoom;
    private Point OnPage(Point p) => new((p.X - NumbersWidth) / Zoom + HorizontalOffset, p.Y / Zoom + VerticalOffset);

    // How far down on the page the line above this row is, or for the row after the last one the lower edge of the table
    private double? LineAbove(List<CellPlace<TableCell>> places, int row)
    {
        var room = new CellRoom(this, Zoom);
        double? at = places.FirstOrDefault(p => p.Row == row) is { } next ? room.Box(next.Cell)?.Top : places.Where(p => p.Below == row).Select(p => room.Box(p.Cell)?.Bottom).DefaultIfEmpty().Max();
        return at / Zoom + VerticalOffset;
    }

    /// <summary>The line of a table that the mouse would take hold of at this point.</summary>
    internal TableLine? TableLineAt(Point point)
    {
        if (IsReadOnly || !View.Contains(point)) return null;
        // Right beside a table or below it, other text is nearer than its cells
        foreach (var aside in new Vector[] { default, new(-8, 0), new(0, -8) })
            // Of a table in a cell the lines come first, then those around it
            for (var cell = GetPositionFromPoint(point + aside, true) is { } at ? CellOf(at) : null; cell != null; cell = TableOf(cell) is { } inner ? CellOf(inner.ElementStart) : null)
                if (LineOf(cell, point) is { } line) return line;
        return null;
    }

    private TableLine? LineOf(TableCell cell, Point point)
    {
        if (TableOf(cell) is not { } table) return null;
        var places = PlacesOf(table);
        if (places.FirstOrDefault(p => p.Cell == cell) is not { } here || FrameOf(table, places) is not { } frame || LineAbove(places, here.Row) is not { } top || LineAbove(places, here.Below) is not { } below) return null;
        // So close that no text is there: it is farther from the lines
        double small = Math.Clamp(Zoom, 0.5, 1), thick = Math.Max(0, NoteStyles.GetTableLook(table).Width - 1) * Zoom;
        var at = (Left: AcrossOnScreen(frame.Edges[here.Column]), Right: AcrossOnScreen(frame.Edges[here.Right]), Top: DownOnScreen(top), Below: DownOnScreen(below));
        if (point.X < at.Left - 4 || point.X > at.Right + 4 + thick || point.Y < at.Top - 4 || point.Y > at.Below + 4 + thick) return null;
        TableLine? found = null;
        double nearest = double.MaxValue;
        foreach (var (column, number, line, reach) in new[] { (true, here.Column, at.Left, 4 * small), (true, here.Right, at.Right, 4 * small), (false, here.Row, at.Top, 3 * small), (false, here.Below, at.Below, 3 * small) })
        {
            // A thick line goes on to the right and down from its place
            double from = column ? point.X : point.Y, away = from < line ? line - from : Math.Max(0, from - line - thick);
            if (number == 0 || away > reach || away >= nearest) continue;
            (found, nearest) = (new TableLine(table, column, number, cell), away);
        }
        return found;
    }

    // ---- Dragging -----------------------------------------------------------------------------------------------------

    private sealed class Sizing
    {
        public required TableLine Line;
        public required List<CellPlace<TableCell>> Places;
        public required Frame Frame;
        public Point From;           // where the mouse took hold of it, on the page
        public double Start, To;     // where the line was and is now: across on the page, or how high the row is
        public double Least, Most;
        public int First, Last;      // the columns that share the room: from First up to the line, and from there to before Last
        public bool Alone;           // only for the cells beside the mouse
        public (int Top, int Below) Rows; // these are from one row to another
        public double Above;         // where the row begins
        public TableRow? Row;
        public bool Moved, Slow;
        public bool IsEdge => Line.IsColumn && Line.At == Frame.Columns;
    }

    private Sizing? _sizing;
    private bool _showingSize; // columns are shown with other widths; the text box takes that for a change to the text
    private (TableRow Row, double Height)? _trying; // a row that is shown this high while its line is dragged

    /// <summary>A line of a table is being dragged.</summary>
    internal bool IsSizing => _sizing != null;

    /// <summary>The mouse was pressed; true when it was on a line of a table.</summary>
    /// <param name="alone">Only the cells beside the mouse are meant, not the whole column.</param>
    internal bool PressLine(Point point, int clicks = 1, bool alone = false)
    {
        EndSizing(false);
        if (TableLineAt(point) is not { } line || Take(line, point, alone) is not { } sizing) return false;
        Focus();
        if (clicks > 2) return true;
        _sizing = sizing;
        if (clicks == 2)
        {
            // As wide or as high as what is in it
            sizing.Alone = false;
            sizing.To = Math.Clamp(line.IsColumn ? sizing.Frame.Edges[sizing.First] + NaturalWidth(sizing.Places, sizing.First, line.At, sizing.Frame) : sizing.Least, sizing.Least, sizing.Most);
            sizing.Moved = true;
            EndSizing(true);
            return true;
        }
        ShowGuide();
        return true;
    }

    private Sizing? Take(TableLine line, Point point, bool alone)
    {
        var places = PlacesOf(line.Table);
        if (FrameOf(line.Table, places) is not { } frame) return null;
        var s = new Sizing { Line = line, Places = places, Frame = frame, From = OnPage(point) };
        if (!line.IsColumn)
        {
            s.Row = RowsOf(line.Table)[line.At - 1];
            if (LineAbove(places, line.At - 1) is not { } above || LineAbove(places, line.At) is not { } below || new CellRoom(this, Zoom).Natural(BandOf(s.Row), s.Row) is not { } natural) return null;
            (s.Above, s.Start, s.Least, s.Most) = (above, below - above, natural, Math.Max(natural, TableBlock.HighestRow));
            s.To = s.Start;
            return s;
        }
        // The two cells that meet at the line where the mouse is share the room they have. What they are split into elsewhere goes along
        var here = places.First(p => p.Cell == line.Cell);
        var beside = here.Right == line.At ? places.Where(p => p.Column == line.At) : places.Where(p => p.Right == line.At);
        var other = beside.Where(p => p.Row < here.Below && p.Below > here.Row).OrderBy(p => p.Row).LastOrDefault(p => p.Row <= here.Row || LineAbove(places, p.Row) <= s.From.Y);
        var (left, right) = here.Right == line.At ? (here, other) : (other, here);
        (s.First, s.Last) = (left?.Column ?? line.At - 1, s.IsEdge ? line.At : right?.Right ?? line.At + 1);
        s.Alone = alone && !s.IsEdge && left != null && right != null;
        if (s.Alone && Grid.Of(line.Cell) is { } grid)
        {
            var (lefts, rights) = grid.Beside(grid.Cells.First(c => c.Cell == line.Cell), line.At);
            (s.First, s.Last) = (lefts.Max(c => c.Column), rights.Min(c => c.Right));
            s.Rows = (lefts.Concat(rights).Min(c => c.Row), lefts.Concat(rights).Max(c => c.Below));
        }
        double Slimmest(int from, int to) => s.Alone ? Math.Min(Slim, frame.Edges[to] - frame.Edges[from]) : frame.Widths[from..to].Sum(w => Math.Min(w, Slim));
        s.Start = s.To = frame.Edges[line.At];
        s.Least = frame.Edges[s.First] + Slimmest(s.First, line.At);
        s.Most = s.IsEdge ? frame.Left + frame.Room : frame.Edges[s.Last] - Slimmest(line.At, s.Last);
        return s;
    }

    /// <summary>The mouse was moved with the line.</summary>
    internal void DragLine(Point point)
    {
        if (_sizing is not { } s) return;
        var by = OnPage(point) - s.From;
        double way = s.Line.IsColumn ? by.X : by.Y;
        // A click that isn't quite steady changes nothing
        if (!s.Moved && Math.Abs(way) * Zoom < 3) return;
        s.Moved = true;
        double to = s.Start + way;
        // It holds on to the edge of the page, and to the lines of other cells
        if (s.IsEdge && Math.Abs(to - s.Most) < 8) to = s.Most;
        else if (s.Alone && s.Frame.Edges.MinBy(e => Math.Abs(e - to)) is var near && Math.Abs(near - to) < 5) to = near;
        else if (!s.Line.IsColumn && to < s.Least + 2) to = s.Least;
        to = Math.Clamp(to, s.Least, Math.Max(s.Least, s.Most));
        if (to != s.To) { s.To = to; ShowSize(s); }
        ShowGuide();
    }

    // Shows the table as it would be, without writing that in the note
    private void ShowSize(Sizing s)
    {
        if (s.Alone || s.Slow) return;
        long start = Stopwatch.GetTimestamp();
        _showingSize = true;
        try
        {
            if (s.Row is { } row)
            {
                (_trying, _mayNeedRoom) = ((row, s.To > s.Least ? s.To : 0), true);
                _unsettled?.Add(row);
                SettleCells();
            }
            else
            {
                var widths = WidthsNow(s);
                ShowColumns(s.Line.Table, widths);
                if (s.IsEdge) LeaveFree(s.Line.Table, s.Frame.Room - widths.Sum());
                Unsettle(s.Line.Table);
            }
            UpdateLayout();
        }
        finally { _showingSize = false; }
        s.Slow = Stopwatch.GetElapsedTime(start).TotalMilliseconds > SlowLayout;
        Numbers?.LayoutChanged();
        Found?.InvalidateVisual();
        Sheets?.InvalidateVisual();
    }

    // All at once: between two columns Windows would lay the table out, and then not again
    private void ShowColumns(Table table, IReadOnlyList<double> widths)
    {
        BeginChange();
        try { NoteStyles.SizeColumns(table, widths); }
        finally { EndChange(); }
    }

    private static double[] WidthsNow(Sizing s)
    {
        var widths = s.Frame.Widths;
        Fit(widths, s.First, s.Line.At, s.To - s.Frame.Edges[s.First]);
        if (!s.IsEdge) Fit(widths, s.Line.At, s.Last, s.Frame.Edges[s.Last] - s.To);
        return widths;
    }

    // Makes some columns so wide together, all by the same part. Those that would get too slim are as slim as they can be
    private static void Fit(double[] widths, int from, int to, double total)
    {
        var open = Enumerable.Range(from, to - from).ToList();
        while (true)
        {
            double by = total / Math.Max(1e-9, open.Sum(i => widths[i]));
            var slim = open.Where(i => widths[i] * by < Math.Min(widths[i], Slim) - 1e-6).ToList();
            if (slim.Count == 0 || slim.Count == open.Count) { foreach (int i in open) widths[i] *= by; return; }
            foreach (int i in slim) { widths[i] = Math.Min(widths[i], Slim); total -= widths[i]; open.Remove(i); }
        }
    }

    // The rows of this table, those of tables in it, and those it is in, may have another height now
    private void Unsettle(Table table)
    {
        if (_unsettled == null) return;
        foreach (var row in RowsOf(table).Concat(RowsOf(table).SelectMany(r => r.Cells).SelectMany(c => CellRoom.Tables(c.Blocks)).SelectMany(RowsOf))) _unsettled.Add(row);
        for (var row = RowOf(table.Parent); row != null; row = RowOf(row.Parent)) _unsettled.Add(row);
    }

    // A line in color where the mouse has the table's line
    private void ShowGuide()
    {
        if (Sizes == null) return;
        if (_sizing is not { } s) { Sizes.Line = null; return; }
        if (s.Row != null)
        {
            Sizes.Line = new Rect(new Point(AcrossOnScreen(s.Frame.Edges[0]), DownOnScreen(s.Above + s.To) - 1), new Point(AcrossOnScreen(s.Frame.Edges[^1]), DownOnScreen(s.Above + s.To) + 1));
            return;
        }
        var (top, below) = s.Alone ? (LineAbove(s.Places, s.Rows.Top), LineAbove(s.Places, s.Rows.Below)) : (LineAbove(s.Places, 0), LineAbove(s.Places, s.Places.Max(p => p.Below)));
        Sizes.Line = top is { } a && below is { } b && b > a ? new Rect(new Point(AcrossOnScreen(s.To) - 1, DownOnScreen(a)), new Point(AcrossOnScreen(s.To) + 1, DownOnScreen(b))) : null;
    }

    /// <summary>The mouse let go of the line. What was changed is one step to undo; when it isn't to be kept, all is as it was.</summary>
    internal void EndSizing(bool keep)
    {
        if (_sizing is not { } s) return;
        (_sizing, _trying) = (null, null);
        if (IsMouseCaptured) ReleaseMouseCapture();
        ShowGuide();
        if (!s.Moved) return;
        var table = s.Line.Table;
        if (s.Row is { } row)
        {
            _unsettled?.Add(row);
            if (keep)
            {
                BeginChange();
                NoteStyles.SetRowHeight(row, s.To > s.Least + 0.5 ? Math.Round(s.To) : 0);
                EndChange();
                _mayNeedRoom = true;
            }
        }
        else
        {
            if (TableBlock.ReadWidths(NoteStyles.GetColumnWidths(table)) is { } widths) ShowColumns(table, widths);
            FitAcross(table);
            if (keep && s.Alone) MoveAlone(s);
            else if (keep) SetColumns(table, WidthsNow(s), s.Frame);
        }
        CellsChanged();
        InvalidateMeasure();
        Numbers?.LayoutChanged();
        Found?.InvalidateVisual();
    }

    private void MoveAlone(Sizing s)
    {
        if (Math.Abs(s.To - s.Start) < 0.5 || Grid.Of(s.Line.Cell) is not { } grid) return;
        var (left, right) = grid.Beside(grid.Cells.First(c => c.Cell == s.Line.Cell), s.Line.At);
        double part = grid.Widths.Sum() / s.Frame.Width;
        grid.MoveLine(left, right, (s.To - s.Frame.Edges[0]) * part, part);
        BeginChange();
        try { SettleMarks(grid); grid.Write(); }
        finally { EndChange(); }
    }

    // Writes on a table how wide its columns are, given as they are on the page
    private void SetColumns(Table table, double[] widths, Frame was)
    {
        var old = was.Widths;
        var parts = TableBlock.ReadWidths(NoteStyles.GetColumnWidths(table)) is { } known && known.Count == widths.Length ? known : [.. old];
        // Those that stay as they are keep their number
        double part = parts.Sum() / was.Width;
        for (int i = 0; i < widths.Length; i++) if (Math.Abs(widths[i] - old[i]) > 0.01) parts[i] = widths[i] * part;
        double share = NoteStyles.GetTableShare(table), now = Math.Abs(widths.Sum() - was.Width) < 0.05 ? share : Math.Min(1, widths.Sum() / was.Room);
        BeginChange();
        try
        {
            var text = TableBlock.WriteWidths(parts);
            if (text != NoteStyles.GetColumnWidths(table)) NoteStyles.SetColumnWidths(table, text);
            NoteStyles.SetTableShare(table, now);
        }
        finally { EndChange(); }
        if (now < 1) _mayBeNarrow = true;
        FitAcross(table);
        CellsChanged();
    }

    // ---- As wide and high as what is in them --------------------------------------------------------------------------

    /// <summary>Whether the table at the caret takes all the room across, and whether some of its rows have a height of their own.</summary>
    public (bool Full, bool Heights) SizesHere => TableHere is { } table ? (NoteStyles.GetTableShare(table) == 1, RowsOf(table).Any(r => NoteStyles.GetRowHeight(r) > 0)) : (true, false);

    /// <summary>Makes the columns as wide as what is in them needs, as far as there is room: all of them, or with several cells selected the columns of these.</summary>
    public void FitColumns() => Resize((places, picked, frame) =>
    {
        var widths = frame.Widths;
        var chosen = Enumerable.Range(0, frame.Columns).Where(i => picked.Count < 2 || picked.Any(p => p.InColumn(i))).ToList();
        var natural = NaturalWidths(places, frame);
        double left = frame.Room - Enumerable.Range(0, frame.Columns).Except(chosen).Sum(i => widths[i]);
        // When there isn't room for all, those that need little get it, and the others share the rest
        foreach (int i in chosen.OrderBy(i => natural[i]).ToList())
        {
            widths[i] = Math.Min(natural[i], Math.Max(Math.Min(Slim, widths[i]), left / chosen.Count));
            left -= widths[i];
            chosen.Remove(i);
        }
        return widths;
    });

    /// <summary>Makes all cells of the caret's row equally wide, or the selected ones.</summary>
    public void EvenColumns() => Resize((places, picked, frame) =>
    {
        var widths = frame.Widths;
        int row = picked.Min(p => p.Row);
        var cells = (picked.Count < 2 ? places : picked).Where(p => p.InRow(row)).ToList();
        if (cells.Count < 2) cells = places.Where(p => p.InRow(row)).ToList();
        double each = cells.Sum(c => frame.Edges[c.Right] - frame.Edges[c.Column]) / cells.Count;
        foreach (var c in cells) Fit(widths, c.Column, c.Right, each);
        return widths;
    });

    /// <summary>Makes the table as wide as the text around it, or as the window.</summary>
    public void FillAcross() => Resize((_, _, frame) => [.. frame.Widths.Select(w => w * frame.Room / frame.Width)]);

    /// <summary>Makes the rows as high as what is in them again: all of them, or with several cells selected the rows of these.</summary>
    public void FitRows()
    {
        if (IsReadOnly || TableHere is not { } table) return;
        var cells = CellsHere();
        var picked = PlacesOf(table).Where(p => cells.Contains(p.Cell)).ToList();
        BeginChange();
        foreach (var (row, i) in RowsOf(table).Select((r, i) => (r, i)).ToList()) if (picked.Count < 2 || picked.Any(p => p.InRow(i))) NoteStyles.SetRowHeight(row, 0);
        EndChange();
        CellsChanged();
    }

    private void Resize(Func<List<CellPlace<TableCell>>, List<CellPlace<TableCell>>, Frame, double[]> widths)
    {
        if (IsReadOnly || TableHere is not { } table) return;
        var (places, cells) = (PlacesOf(table), CellsHere());
        if (FrameOf(table, places) is { } frame) SetColumns(table, widths(places, places.Where(p => cells.Contains(p.Cell)).ToList(), frame), frame);
    }

    // How wide these columns have to be together so that nothing in them has to wrap
    private double NaturalWidth(List<CellPlace<TableCell>> places, int from, int to, Frame frame)
    {
        var inside = places.Where(p => p.Column >= from && p.Right <= to).ToList();
        double all = frame.Edges[to] - frame.Edges[from];
        return inside.Select(p => WidthOf(p.Cell) * all / (frame.Edges[p.Right] - frame.Edges[p.Column])).DefaultIfEmpty().Max();
    }

    private double[] NaturalWidths(List<CellPlace<TableCell>> places, Frame frame)
    {
        var widths = new double[frame.Columns];
        Array.Fill(widths, Slim);
        foreach (var p in places.OrderBy(p => p.Columns))
        {
            double more = WidthOf(p.Cell) - widths[p.Column..p.Right].Sum();
            if (more > 0) for (int i = p.Column; i < p.Right; i++) widths[i] += more / p.Columns;
        }
        return widths;
    }

    // A little more than the letters take, because they stand on whole pixels
    private double WidthOf(TableCell cell) => Math.Ceiling(WidthOf(cell.Blocks) + Sides(cell).Left + Sides(cell).Right + 3);

    private double WidthOf(BlockCollection blocks) => blocks.Select(b => Sides(b).Left + Sides(b).Right + b switch
    {
        Paragraph p => LongestLine(p),
        List l => l.ListItems.Select(i => WidthOf(i.Blocks) + Sides(i).Left + Sides(i).Right).DefaultIfEmpty().Max(),
        Section s => WidthOf(s.Blocks),
        Table t when FrameOf(t) is { } frame => NaturalWidths(PlacesOf(t), frame).Sum(),
        BlockUIContainer space when NoteStyles.GetSpace(space) is { } xml => Math.Max(40, Documents.Space.Read(xml).Reach),
        _ => 0,
    }).DefaultIfEmpty().Max();
}
