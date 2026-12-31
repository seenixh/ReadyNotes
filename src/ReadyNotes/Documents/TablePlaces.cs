namespace ReadyNotes.Documents;

/// <summary>Where a cell stands in its table, counted in the rows and columns of the finest division.</summary>
public sealed class CellPlace<T>(T cell, int row, int column, int rows, int columns)
{
    public T Cell { get; } = cell;
    public int Row { get; set; } = row;
    public int Column { get; set; } = column;
    public int Rows { get; set; } = rows;
    public int Columns { get; set; } = columns;
    public int Below => Row + Rows;
    public int Right => Column + Columns;

    public bool InRow(int row) => Row <= row && row < Below;
    public bool InColumn(int column) => Column <= column && column < Right;
}

/// <summary>Finds the places of cells that may reach over several rows or columns, in the way a web page does.</summary>
public static class TablePlaces
{
    public static List<CellPlace<T>> Of<T>(IReadOnlyList<IEnumerable<T>> rows, Func<T, (int Rows, int Columns)> span)
    {
        var places = new List<CellPlace<T>>();
        // For each column the first row in which it is free again
        var free = new List<int>();
        for (int r = 0; r < rows.Count; r++)
        {
            int column = 0;
            foreach (var cell in rows[r])
            {
                var (down, across) = span(cell);
                (down, across) = (Math.Clamp(down, 1, rows.Count - r), Math.Max(1, across));
                while (Enumerable.Range(column, across).Any(c => c < free.Count && free[c] > r)) column++;
                places.Add(new CellPlace<T>(cell, r, column, down, across));
                while (free.Count < column + across) free.Add(0);
                for (int c = column; c < column + across; c++) free[c] = r + down;
                column += across;
            }
        }
        return places;
    }

    public static List<CellPlace<TableCellBlock>> Of(TableBlock table) => Of(table.Rows, c => (c.RowSpan, c.ColumnSpan));

    /// <summary>The words of the cells row by row. A cell that reaches further is empty in the places after its first.</summary>
    public static List<List<string>> Texts(TableBlock table, Func<TableCellBlock, string> text)
    {
        var rows = table.Rows.Select(_ => new List<string>()).ToList();
        foreach (var place in Of(table))
            for (int r = place.Row; r < place.Below; r++)
            {
                while (rows[r].Count < place.Right) rows[r].Add("");
                if (r == place.Row) rows[r][place.Column] = text(place.Cell);
            }
        return rows;
    }
}
