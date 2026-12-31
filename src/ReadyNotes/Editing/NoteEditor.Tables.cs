using System.Windows;
using System.Windows.Documents;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

/// <summary>What of a table something is done to.</summary>
public enum TablePart { Cell, Row, Column, Table }

// Tables: their rows, columns, cells, lines and shading
public sealed partial class NoteEditor
{
    public void InsertTable(int rows, int columns)
    {
        var table = new TableBlock();
        for (int r = 0; r < rows; r++)
            table.Rows.Add(Enumerable.Range(0, columns).Select(_ => { var c = new TableCellBlock(); c.Blocks.Add(new Para()); return c; }).ToList());
        BeginChange();
        Insert(new NoteDoc([table]));
        // Writing starts in the first cell
        var made = CaretPosition.Paragraph?.PreviousBlock as Table;
        if (made?.RowGroups[0].Rows[0].Cells[0].Blocks.FirstBlock is { } cell) CaretPosition = cell.ContentStart;
        EndChange();
    }

    // ---- Where the user is --------------------------------------------------------------------------------------------

    /// <summary>The cell the caret is in.</summary>
    public TableCell? CellHere => CellOf(CaretPosition);

    private static TableCell? CellOf(TextPointer at)
    {
        for (DependencyObject? e = at.Parent; e is TextElement t; e = t.Parent) if (t is TableCell c) return c;
        return null;
    }

    private static Table? TableOf(TableCell? cell) => cell is { Parent: TableRow { Parent: TableRowGroup { Parent: Table table } } } ? table : null;

    /// <summary>The cells that are selected, all in one table; without a selection the one the caret is in.</summary>
    public List<TableCell> CellsHere()
    {
        var here = CellHere ?? CellOf(Selection.Start) ?? CellOf(Selection.End);
        if (Selection.IsEmpty || CellOf(Selection.Start) is { } first && CellOf(Selection.End) == first) return here == null ? [] : [here];
        // The selection may begin above the table or end below it
        var table = TableOf(here) ?? Document.Blocks.OfType<Table>().FirstOrDefault(t => t.ElementStart.CompareTo(Selection.Start) >= 0 && t.ElementEnd.CompareTo(Selection.End) <= 0);
        if (table == null) return [];
        var cells = table.RowGroups.SelectMany(g => g.Rows).SelectMany(r => r.Cells).Where(c => DocReader.IsSelected(Selection, c)).ToList();
        return cells.Count > 0 || here == null ? cells : [here];
    }

    private Table? TableHere => TableOf(CellsHere().FirstOrDefault());

    // ---- Lines and shading --------------------------------------------------------------------------------------------

    /// <summary>How the lines of the table at the caret look; null outside a table.</summary>
    public TableLook? TableLookHere => TableHere is { } table ? NoteStyles.GetTableLook(table) : null;

    public void SetTableLook(Func<TableLook, TableLook> change)
    {
        if (IsReadOnly || TableHere is not { } table) return;
        BeginChange();
        NoteStyles.SetTableLook(table, change(NoteStyles.GetTableLook(table)));
        NoteStyles.Dress(table);
        EndChange();
    }

    /// <summary>The shading the cells of this part have in common: null when they have none, "" when they differ.</summary>
    public string? FillHere(TablePart part)
    {
        var fills = CellsOf(part).Select(NoteStyles.FillOf).Distinct().ToList();
        return fills.Count switch { 0 => null, 1 => fills[0], _ => "" };
    }

    /// <summary>Colors what is behind the cells, rows or columns of the selection, or the whole table. Null takes the color away.</summary>
    public void Shade(TablePart part, string? color)
    {
        if (IsReadOnly) return;
        var cells = CellsOf(part);
        if (cells.Count == 0) return;
        BeginChange();
        foreach (var cell in cells) NoteStyles.SetFill(cell, color);
        EndChange();
    }

    private List<TableCell> CellsOf(TablePart part)
    {
        var picked = CellsHere();
        if (part == TablePart.Cell || Grid.Of(picked.FirstOrDefault()) is not { } grid) return picked;
        if (part == TablePart.Table) return grid.Cells.Select(c => c.Cell).ToList();
        var here = grid.Cells.Where(c => picked.Contains(c.Cell)).ToList();
        return grid.Cells.Where(c => here.Any(h => part == TablePart.Row ? c.Row < h.Below && c.Below > h.Row : c.Column < h.Right && c.Right > h.Column)).Select(c => c.Cell).ToList();
    }

    // ---- Rows and columns ---------------------------------------------------------------------------------------------

    public void AddRow(bool above = false)
    {
        if (Editing(out var here) is not { } grid) return;
        int at = above ? here.Min(c => c.Row) : here.Max(c => c.Below);
        var made = grid.AddRow(at, above ? at : at - 1);
        Write(grid, made[0].Cell);
    }

    public void AddColumn(bool left = false)
    {
        if (Editing(out var here) is not { } grid) return;
        int at = left ? here.Min(c => c.Column) : here.Max(c => c.Right);
        var beside = left ? here.MinBy(c => c.Column)! : here.MaxBy(c => c.Right)!;
        double before = grid.Widths.Sum();
        var made = grid.AddColumn(at, left ? at : at - 1, grid.Widths.Skip(beside.Column).Take(beside.Columns).Sum());
        grid.KeepColumns(before);
        Write(grid, made[0].Cell);
    }

    public void DeleteRow()
    {
        if (Editing(out var here) is not { } grid) return;
        int first = here.Min(c => c.Row), last = here.Max(c => c.Below) - 1, column = here[0].Column;
        if (first == 0 && last == grid.Rows.Count - 1) { DeleteTable(); return; }
        for (int r = last; r >= first; r--) grid.DeleteRow(r);
        Write(grid, grid.At(Math.Min(first, grid.Rows.Count - 1), column).Cell);
    }

    public void DeleteColumn()
    {
        if (Editing(out var here) is not { } grid) return;
        int first = here.Min(c => c.Column), last = here.Max(c => c.Right) - 1, row = here[0].Row;
        if (first == 0 && last == grid.Widths.Count - 1) { DeleteTable(); return; }
        double before = grid.Widths.Sum();
        for (int c = last; c >= first; c--) grid.DeleteColumn(c);
        grid.KeepColumns(before);
        Write(grid, grid.At(row, Math.Min(first, grid.Widths.Count - 1)).Cell);
    }

    public void DeleteTable()
    {
        if (IsReadOnly || TableHere is not { } table) return;
        BeginChange();
        var next = table.NextBlock ?? table.PreviousBlock;
        if (next == null) { next = new Paragraph(); table.SiblingBlocks.InsertAfter(table, next); }
        CaretPosition = next.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
        table.SiblingBlocks.Remove(table);
        EndChange();
    }

    // Tab in the last cell goes on in a new row
    private bool TabInTable()
    {
        if (IsReadOnly || CellHere is not { Parent: TableRow { Parent: TableRowGroup group } row } cell || row != group.Rows[^1] || cell != row.Cells[^1]) return false;
        CaretPosition = cell.ContentEnd.GetInsertionPosition(LogicalDirection.Backward);
        AddRow();
        return true;
    }

    // ---- Splitting and merging ----------------------------------------------------------------------------------------

    /// <summary>How many columns and rows the cell at the caret reaches over: more than one after cells were merged.</summary>
    public (int Columns, int Rows) SpanHere => CellsHere().FirstOrDefault() is { } cell && Grid.Of(cell) is { } grid && grid.Cells.First(c => c.Cell == cell) is var place ? (place.Columns, place.Rows) : (1, 1);

    /// <summary>Parts the cell at the caret, or each of the selected ones, into so many cells beside and below each other. What it holds stays in the first one, and the rest of the table keeps its size.</summary>
    public void SplitCell(int columns, int rows)
    {
        if (columns < 1 || rows < 1 || columns * rows < 2 || Editing(out var here) is not { } grid) return;
        foreach (var place in here) grid.Split(place, columns, rows);
        Write(grid, here[0].Cell);
    }

    public bool CanMerge => !IsReadOnly && CellsHere().Count > 1;

    /// <summary>Makes one cell of the selected ones, with all they hold.</summary>
    public void MergeCells()
    {
        if (!CanMerge || Editing(out var here) is not { } grid) return;
        var (into, others) = grid.Merge(here);
        BeginChange();
        SettleMarks(grid);
        CaretPosition = into.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
        foreach (var other in others)
        {
            if (Places.Paragraphs(other.Blocks).All(p => Places.LengthOf(p) == 0)) continue;
            // The empty line of a cell goes once there is something else in it
            var empty = into.Blocks is { Count: 1, FirstBlock: Paragraph only } && Places.LengthOf(only) == 0 ? only : null;
            foreach (var block in other.Blocks.ToList()) { other.Blocks.Remove(block); into.Blocks.Add(block); }
            if (empty != null) into.Blocks.Remove(empty);
        }
        Write(grid, into);
        EndChange();
    }

    // ---- The grid -----------------------------------------------------------------------------------------------------

    private Grid? Editing(out List<CellPlace<TableCell>> here)
    {
        here = [];
        if (IsReadOnly) return null;
        var picked = CellsHere();
        if (Grid.Of(picked.FirstOrDefault()) is not { } grid) return null;
        here = grid.Cells.Where(c => picked.Contains(c.Cell)).ToList();
        return here.Count == 0 ? null : grid;
    }

    // Puts the changed grid into the document as one step to undo
    private void Write(Grid grid, TableCell? caret)
    {
        BeginChange();
        try
        {
            SettleMarks(grid);
            // The caret must not be in a cell that goes away or moves
            if (CellHere is not { } now || !grid.Stays(now) || !Selection.IsEmpty)
                CaretPosition = (grid.Cells.FirstOrDefault(c => grid.Stays(c.Cell))?.Cell.ContentStart ?? grid.Table.ElementStart).GetInsertionPosition(LogicalDirection.Forward) ?? CaretPosition;
            grid.Write();
            if (caret != null) CaretPosition = caret.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
        }
        finally { EndChange(); }
        // Rows that belonged together may stand alone now, also some in which nothing was changed
        CellsChanged();
    }

    // A cell that is moved takes along only what is written on its paragraphs, so the marks are written there as they are now
    private void SettleMarks(Grid grid)
    {
        if (!_mayHaveMarks) return;
        var marks = MarkMap();
        foreach (var p in Places.Paragraphs([grid.Table]))
            if (marks.TryGetValue(p, out var on) && LineMark.Write(on) is var text && text != NoteStyles.GetLineMark(p)) NoteStyles.SetLineMark(p, text);
    }

    /// <summary>The rows of a table in groups that belong together, because a cell reaches from one into the next.</summary>
    internal static IEnumerable<List<TableRow>> Bands(TableRowGroup group)
    {
        List<TableRow>? band = null;
        int open = 0;
        foreach (var row in group.Rows)
        {
            (band ??= []).Add(row);
            foreach (var cell in row.Cells) open = Math.Max(open, cell.RowSpan);
            if (--open > 0) continue;
            yield return band;
            (band, open) = (null, 0);
        }
        if (band != null) yield return band;
    }

    /// <summary>The group of rows this one belongs to, often only itself.</summary>
    internal static List<TableRow> BandOf(TableRow row) => row.Parent is TableRowGroup group ? Bands(group).First(b => b.Contains(row)) : [row];

    /// <summary>A table as rows and columns, in which cells can be put, taken out and made larger before it is written back.</summary>
    private sealed class Grid
    {
        public readonly Table Table;
        public readonly List<TableRow?> Rows; // null: to be made
        public readonly List<double> Heights; // of the rows, 0 for those that are as high as what is in them
        public readonly List<double> Widths;
        public double Share; // how much of the room across the table takes
        public readonly List<CellPlace<TableCell>> Cells;
        private readonly TableRowGroup _group;

        public static Grid? Of(TableCell? cell) => cell is { Parent: TableRow { Parent: TableRowGroup { Parent: Table table } group } } ? new Grid(table, group) : null;

        private Grid(Table table, TableRowGroup group)
        {
            (Table, _group, Rows, Share) = (table, group, [.. group.Rows], NoteStyles.GetTableShare(table));
            Heights = group.Rows.Select(NoteStyles.GetRowHeight).ToList();
            Cells = TablePlaces.Of(group.Rows.Select(r => (IEnumerable<TableCell>)r.Cells).ToList(), c => (c.RowSpan, c.ColumnSpan));
            int columns = Cells.Max(c => c.Right);
            Widths = TableBlock.ReadWidths(NoteStyles.GetColumnWidths(table)) is { } widths && widths.Count == columns ? widths : Enumerable.Repeat(1.0, columns).ToList();
            // Rows that are too short get the cells they lack
            var taken = Cells.SelectMany(c => Enumerable.Range(c.Row, c.Rows).SelectMany(r => Enumerable.Range(c.Column, c.Columns).Select(x => (r, x)))).ToHashSet();
            for (int r = 0; r < Rows.Count; r++)
                for (int c = 0; c < columns; c++)
                    if (!taken.Contains((r, c))) Cells.Add(new(New(default), r, c, 1, 1));
        }

        /// <summary>What a new cell takes over: the color behind it, and where its text is.</summary>
        private readonly record struct Dress(string? Fill, CellAlign Down, TextAlignment Across)
        {
            public static Dress Of(TableCell cell) =>
                new(NoteStyles.FillOf(cell), NoteStyles.GetCellAlign(cell), Places.Paragraphs(cell.Blocks).Select(p => p.TextAlignment).Distinct().Take(2).ToList() is [var only] ? only : TextAlignment.Left);

            /// <summary>This, and the other where this one has nothing of its own.</summary>
            public Dress Or(Dress other) => new(Fill ?? other.Fill, Down == CellAlign.Top ? other.Down : Down, Across == TextAlignment.Left ? other.Across : Across);
        }

        private static TableCell New(Dress like)
        {
            var line = new Paragraph();
            if (like.Across != TextAlignment.Left) line.TextAlignment = like.Across;
            var cell = new TableCell(line);
            NoteStyles.SetFill(cell, like.Fill);
            NoteStyles.SetCellAlign(cell, like.Down);
            return cell;
        }

        public CellPlace<TableCell> At(int row, int column) => Cells.FirstOrDefault(c => c.InRow(row) && c.InColumn(column)) ?? Cells[0];

        // The color and the place all of these have, so that a shaded or centered column or row goes on in what is added to it
        private Dress Shared(IEnumerable<CellPlace<TableCell>> cells)
        {
            var list = cells.Select(c => Dress.Of(c.Cell)).ToList();
            if (list.Count < 2 && Cells.Count != 1) return default;
            return new(list.All(d => d.Fill == list[0].Fill) ? list[0].Fill : null, list.All(d => d.Down == list[0].Down) ? list[0].Down : CellAlign.Top, list.All(d => d.Across == list[0].Across) ? list[0].Across : TextAlignment.Left);
        }

        // ---- Changing -------------------------------------------------------------------------------------------------

        private void MakeRow(int at, double height)
        {
            foreach (var c in Cells) { if (c.Row >= at) c.Row++; else if (c.Below > at) c.Rows++; }
            Rows.Insert(at, null);
            Heights.Insert(at, height);
        }

        private void MakeColumn(int at, double width)
        {
            foreach (var c in Cells) { if (c.Column >= at) c.Column++; else if (c.Right > at) c.Columns++; }
            Widths.Insert(at, width);
        }

        /// <summary>A line down this far from the left edge, in the units of the widths: the one that is there already or a new one. Says which column begins at it.</summary>
        public int LineAt(double left, double near)
        {
            int c = 0;
            while (c < Widths.Count - 1 && left > Widths[c] + near) left -= Widths[c++];
            if (Math.Abs(left) <= near) return c;
            if (Math.Abs(left - Widths[c]) <= near) return c + 1;
            double rest = Widths[c] - left;
            MakeColumn(c + 1, rest);
            Widths[c] = left;
            // Those that stand in this column alone, or end with it, reach over both halves now
            foreach (var o in Cells) if (o.Right == c + 1) o.Columns++;
            return c + 1;
        }

        /// <summary>After columns came or went: in a table that doesn't take all the room the others stay as wide as they were, as long as there is room.</summary>
        public void KeepColumns(double before) { if (Share < 1) Share = Math.Min(1, Share * Widths.Sum() / before); }

        /// <summary>The cells on both sides of a line down, from this one on up and down as far as they are bound to each other. Moving the line for one of them moves it for all of these.</summary>
        public (List<CellPlace<TableCell>> Left, List<CellPlace<TableCell>> Right) Beside(CellPlace<TableCell> cell, int line)
        {
            int top = cell.Row, below = cell.Below;
            while (true)
            {
                var all = Cells.Where(c => (c.Right == line || c.Column == line) && c.Row < below && c.Below > top).ToList();
                var (t, b) = (all.Min(c => c.Row), all.Max(c => c.Below));
                if ((t, b) == (top, below)) return (all.Where(c => c.Right == line).ToList(), all.Where(c => c.Column == line).ToList());
                (top, below) = (t, b);
            }
        }

        /// <summary>Moves the line between these cells, and leaves it where it is for all others.</summary>
        public void MoveLine(List<CellPlace<TableCell>> left, List<CellPlace<TableCell>> right, double to, double near)
        {
            int line = LineAt(to, near);
            foreach (var c in left) c.Columns = line - c.Column;
            foreach (var c in right) (c.Columns, c.Column) = (c.Right - line, line);
        }

        /// <summary>A new row, divided like the one it stands beside. Cells that reach over the place reach over it too.</summary>
        public List<CellPlace<TableCell>> AddRow(int at, int like)
        {
            var all = Shared(Cells);
            var made = Cells.Where(c => c.InRow(like) && !(c.Row < at && c.Below > at)).OrderBy(c => c.Column)
                .Select(c => new CellPlace<TableCell>(New(all.Or(Shared(Cells.Where(o => o.Column < c.Right && o.Right > c.Column)))), at, c.Column, 1, c.Columns)).ToList();
            MakeRow(at, Heights[like]);
            Cells.AddRange(made);
            return made;
        }

        public List<CellPlace<TableCell>> AddColumn(int at, int like, double width)
        {
            var all = Shared(Cells);
            var made = Cells.Where(c => c.InColumn(like) && !(c.Column < at && c.Right > at)).OrderBy(c => c.Row)
                .Select(c => new CellPlace<TableCell>(New(all.Or(Shared(Cells.Where(o => o.Row < c.Below && o.Below > c.Row)))), c.Row, at, c.Rows, 1)).ToList();
            MakeColumn(at, width);
            Cells.AddRange(made);
            return made;
        }

        public void DeleteRow(int at)
        {
            Cells.RemoveAll(c => c.Row == at && c.Rows == 1);
            foreach (var c in Cells) { if (c.Row > at) c.Row--; else if (c.Below > at) c.Rows--; }
            Rows.RemoveAt(at);
            Heights.RemoveAt(at);
        }

        public void DeleteColumn(int at)
        {
            Cells.RemoveAll(c => c.Column == at && c.Columns == 1);
            foreach (var c in Cells) { if (c.Column > at) c.Column--; else if (c.Right > at) c.Columns--; }
            Widths.RemoveAt(at);
        }

        public void Split(CellPlace<TableCell> cell, int columns, int rows)
        {
            var across = new List<int> { cell.Column };
            // Merged from as many columns: it falls apart where they meet. Otherwise all parts are equally wide.
            if (columns == cell.Columns) across.AddRange(Enumerable.Range(cell.Column + 1, columns - 1));
            else
            {
                double from = Widths.Take(cell.Column).Sum(), part = Widths.Skip(cell.Column).Take(cell.Columns).Sum() / columns;
                for (int i = 1; i < columns; i++) across.Add(LineAt(from + part * i, part * 0.01));
            }
            if (rows > cell.Rows)
            {
                // The last row is parted into as many as are missing, and they share its height
                int more = rows - cell.Rows, last = cell.Below - 1;
                double height = Heights[last] / (more + 1);
                Heights[last] = height;
                for (; more > 0; more--)
                {
                    int at = cell.Below;
                    MakeRow(at, height);
                    foreach (var o in Cells) if (o.Below == at) o.Rows++;
                }
            }
            int each = cell.Rows / rows, right = cell.Right, below = cell.Below, top = cell.Row;
            var like = Dress.Of(cell.Cell);
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < columns; c++)
                {
                    int row = top + r * each, column = across[c], down = (r == rows - 1 ? below : row + each) - row, wide = (c == columns - 1 ? right : across[c + 1]) - column;
                    if (r == 0 && c == 0) (cell.Rows, cell.Columns) = (down, wide);
                    else Cells.Add(new(New(like), row, column, down, wide));
                }
        }

        /// <summary>One cell over all of these, and over those it would cut through. Says which cells are gone, from the first to the last.</summary>
        public (TableCell Into, List<TableCell> Gone) Merge(List<CellPlace<TableCell>> cells)
        {
            int top = cells.Min(c => c.Row), below = cells.Max(c => c.Below), left = cells.Min(c => c.Column), right = cells.Max(c => c.Right);
            List<CellPlace<TableCell>> all;
            while (true)
            {
                all = Cells.Where(c => c.Row < below && c.Below > top && c.Column < right && c.Right > left).ToList();
                var (t, b, l, r) = (all.Min(c => c.Row), all.Max(c => c.Below), all.Min(c => c.Column), all.Max(c => c.Right));
                if ((t, b, l, r) == (top, below, left, right)) break;
                (top, below, left, right) = (t, b, l, r);
            }
            all = all.OrderBy(c => c.Row).ThenBy(c => c.Column).ToList();
            foreach (var c in all.Skip(1)) Cells.Remove(c);
            (all[0].Rows, all[0].Columns) = (below - top, right - left);
            return (all[0].Cell, all.Skip(1).Select(c => c.Cell).ToList());
        }

        // ---- Writing --------------------------------------------------------------------------------------------------

        /// <summary>Whether the cell stays in the row it is in.</summary>
        public bool Stays(TableCell cell) => cell.Parent is TableRow row && Cells.Any(c => c.Cell == cell && Rows[c.Row] == row);

        public void Write()
        {
            // Lines between which no cell begins say nothing
            for (int r = Rows.Count - 1; r > 0; r--)
                if (!Cells.Any(c => c.Row == r)) { double height = Heights[r]; DeleteRow(r); Heights[r - 1] += height; }
            for (int c = Widths.Count - 1; c > 0; c--)
                if (!Cells.Any(x => x.Column == c)) { double width = Widths[c]; DeleteColumn(c); Widths[c - 1] += width; }

            foreach (var c in Cells)
            {
                if (c.Cell.ColumnSpan != c.Columns) c.Cell.ColumnSpan = c.Columns;
                if (c.Cell.RowSpan != c.Rows) c.Cell.RowSpan = c.Rows;
            }
            var home = Cells.ToDictionary(c => c.Cell, c => c.Row);
            foreach (var row in _group.Rows.ToList())
            {
                int at = Rows.IndexOf(row);
                foreach (var cell in row.Cells.ToList())
                    if (home.TryGetValue(cell, out int to) ? to != at : at >= 0) row.Cells.Remove(cell);
                if (at < 0) _group.Rows.Remove(row);
            }
            for (int r = 0; r < Rows.Count; r++)
            {
                var row = Rows[r] ?? new TableRow();
                int i = 0;
                foreach (var c in Cells.Where(c => c.Row == r).OrderBy(c => c.Column))
                {
                    if (i >= row.Cells.Count || row.Cells[i] != c.Cell) row.Cells.Insert(i, c.Cell);
                    i++;
                }
                NoteStyles.SetRowHeight(row, Heights[r]);
                if (Rows[r] == null) { _group.Rows.Insert(r, row); Rows[r] = row; }
            }
            var widths = TableBlock.WriteWidths(Widths);
            if (widths != NoteStyles.GetColumnWidths(Table)) NoteStyles.SetColumnWidths(Table, widths);
            NoteStyles.SetTableShare(Table, Share); // SettleCells makes room for it
            NoteStyles.Dress(Table);
        }
    }
}
