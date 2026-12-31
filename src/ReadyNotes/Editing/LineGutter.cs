using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

/// <summary>
/// The numbers left of a note's rows, and to the right of each number the dot of a row the user marked. Every row that
/// is seen on the screen has its number, also those of a paragraph that wraps; beside a table, the rows of its tallest cell.
/// </summary>
public sealed class LineGutter : FrameworkElement
{
    public static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(LineGutter), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty MarkInkProperty = DependencyProperty.Register(nameof(MarkInk), typeof(Brush), typeof(LineGutter), new FrameworkPropertyMetadata(Brushes.Red, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Typeface Plain = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), Strong = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    // The most time (ms) that is taken at once to look up rows; the rest follows when there is nothing else to do
    private const double AtOnce = 12;

    /// <summary>A paragraph or a table's row: how many rows it has, and where they are below the top of its first one.</summary>
    private sealed class Part(TextElement element)
    {
        public readonly TextElement Element = element;
        public int Count = 1, Layout = -1, First;
        /// <summary>The rows of a table that belong together.</summary>
        public List<TableRow> Band = [];
        /// <summary>Rows that are all alike need no list.</summary>
        public double Pitch, Height;
        public List<(double Top, double Bottom, TextPointer Start)>? Rows;

        public (double Top, double Bottom) Row(int i) => Rows != null ? (Rows[i].Top, Rows[i].Bottom) : (i * Pitch, i * Pitch + Height);
        public TextPointer? StartOfRow(int i) => Rows != null ? Rows[i].Start : i == 0 ? StartOf(Element) : StartOf(Element).GetLineStartPosition(i);
    }

    private readonly record struct Row(Part Part, int Index, double Top, double Bottom)
    {
        public int Number => Part.First + Index + 1;
    }

    private NoteEditor? _editor;
    private List<Part> _parts = [];
    private Dictionary<TextElement, Part> _known = [];
    private List<TextPointer> _marks = [];
    private List<Row>? _rows; // null: to be looked up again
    private List<Row> _last = []; // as they were found last
    private readonly DispatcherTimer _later;
    private bool _stale = true, _planned, _going;
    private double _cost;
    private int _hover = -1, _layout, _digits = 2;

    public LineGutter()
    {
        ClipToBounds = true;
        _later = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
        _later.Tick += (_, _) => { _later.Stop(); Count(); Refresh(); };
    }

    public Brush Ink { get => (Brush)GetValue(InkProperty); set => SetValue(InkProperty, value); }
    public Brush MarkInk { get => (Brush)GetValue(MarkInkProperty); set => SetValue(MarkInkProperty, value); }

    public NoteEditor? Editor { get => _editor; set { _editor = value; _last = []; DotsChanged(); TextChanged(null); } }

    private bool Dots => _editor is not { Dotted: false };

    /// <summary>Rows can be marked now, or no longer.</summary>
    public void DotsChanged()
    {
        Cursor = Dots ? Cursors.Hand : Cursors.Arrow;
        ToolTipService.SetIsEnabled(this, Dots);
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>The numbers that can be seen now, with where they are and whether the row is marked.</summary>
    public List<(int Number, double Top, double Bottom, bool Marked)> Shown
    {
        get
        {
            var rows = _rows ??= Rows();
            var marked = Marked(rows);
            return rows.Select((r, i) => (r.Number, r.Top, r.Bottom, marked.Contains(i))).ToList();
        }
    }

    // ---- Counting -----------------------------------------------------------------------------------------------------

    /// <summary>The text is another one: what changed is counted again, right after what the user did. Null when all of it is new.</summary>
    public void TextChanged(ICollection<TextChange>? changes)
    {
        _stale = true;
        if (changes == null || _editor == null) _known.Clear();
        else
        {
            var all = _editor.Document.ContentStart;
            foreach (var c in changes)
            {
                Forget(all.GetPositionAtOffset(c.Offset), all.GetPositionAtOffset(c.Offset + c.AddedLength));
                if (_known.Count == 0) break;
            }
            // A new look changes words without adding any
            Forget(_editor.Selection.Start, _editor.Selection.End);
        }
        Refresh();
    }

    /// <summary>The text has another width or size, so its rows are others.</summary>
    public void LayoutChanged()
    {
        _layout++;
        Refresh();
    }

    private void Forget(TextPointer? from, TextPointer? to)
    {
        if (from == null || to == null) { _known.Clear(); return; }
        var (first, last) = (PartAt(from), PartAt(to));
        if (first != null) _known.Remove(first);
        if (last != null) _known.Remove(last);
        if (first != null && first == last) return;
        foreach (var part in _known.Keys.Where(e => !e.ElementStart.IsInSameDocument(from) || e.ElementEnd.CompareTo(from) >= 0 && e.ElementStart.CompareTo(to) <= 0).ToList()) _known.Remove(part);
    }

    private static TextElement? PartAt(TextPointer at)
    {
        TextElement? part = null;
        for (DependencyObject? e = at.Parent; e is TextElement t; e = t.Parent) if (t is TableRow || t is Paragraph && part == null) part = t;
        // Between two rows it is the one above, which may reach over this place
        if (part == null && at.GetAdjacentElement(LogicalDirection.Backward) is TableRow above) part = above;
        return part is TableRow row ? NoteEditor.BandOf(row)[0] : part;
    }

    /// <summary>Draws again once the text has been laid out.</summary>
    private void Refresh()
    {
        _rows = null;
        if (_planned || !IsVisible) return;
        _planned = true;
        Dispatcher.BeginInvoke(() =>
        {
            _planned = false;
            // In a very long note reading it takes a while, so there it waits for a pause
            if (_stale && _cost > 6) { if (!_later.IsEnabled) { _later.Interval = TimeSpan.FromMilliseconds(Math.Min(600, _cost * 8)); _later.Start(); } }
            else { if (_stale) Count(); LookUp(); }
            InvalidateVisual();
        }, DispatcherPriority.Loaded);
    }

    private void Count()
    {
        if (_editor == null) return;
        long start = Stopwatch.GetTimestamp();
        var known = new Dictionary<TextElement, Part>();
        _parts = _editor.ReadBlocks().Select(b =>
        {
            var part = _known.GetValueOrDefault(b.Element) ?? new Part(b.Element);
            if (b.Rows != null && !b.Rows.SequenceEqual(part.Band)) (part.Band, part.Layout) = (b.Rows, -1);
            return known[b.Element] = part;
        }).ToList();
        _known = known;
        _marks = _editor.Marks().Select(m => m.Place).ToList();
        _stale = false;
        _cost = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        Number();
    }

    // Looks up the rows of what has changed; in a long note a little at a time, so that nobody waits for it
    private void LookUp()
    {
        if (_editor == null || !IsVisible || _stale) return;
        long start = Stopwatch.GetTimestamp();
        bool all = true;
        foreach (var part in _parts)
        {
            if (part.Layout == _layout) continue;
            if (Stopwatch.GetElapsedTime(start).TotalMilliseconds > AtOnce) { all = false; break; }
            Measure(part);
        }
        Number();
        if (all || _going) return;
        _going = true;
        Dispatcher.BeginInvoke(() => { _going = false; LookUp(); if (!_going) InvalidateVisual(); }, DispatcherPriority.Background);
    }

    private void Number()
    {
        int n = 0;
        foreach (var part in _parts) { part.First = n; n += part.Count; }
        _rows = null;
        int digits = Math.Max(2, n.ToString(CultureInfo.InvariantCulture).Length);
        // A little below a round number the column stays as wide as it is, so that it doesn't go back and forth
        if (digits == _digits || digits < _digits && n > 0.95 * Math.Pow(10, _digits - 1)) return;
        _digits = digits;
        InvalidateMeasure();
    }

    private void Measure(Part part)
    {
        part.Layout = _layout;
        (part.Count, part.Rows, part.Pitch, part.Height) = (1, null, 0, 0);
        if (part.Element is Paragraph p)
        {
            if (Look(p) is { } looked) (part.Count, part.Pitch, part.Height, part.Rows) = looked;
        }
        else if (part.Element is TableRow row && RectOf(StartOf(row)) is { IsEmpty: false } top)
        {
            List<(double Top, double Bottom, TextPointer Start)> RowsOf(TableCell c) => Places.Paragraphs(c.Blocks).SelectMany(p => RowsIn(p, top.Top)).ToList();
            var rows = part.Band.Count > 1 ? Join(part.Band, RowsOf) : row.Cells.Select(RowsOf).OrderByDescending(r => r.Count).FirstOrDefault();
            if (rows is { Count: > 0 }) (part.Rows, part.Count) = (rows, rows.Count);
        }
    }

    // Where cells reach over several rows, those that stand one below the other count as one tall cell. The tallest of
    // these has the numbers, and the others fill in where it has no text.
    private static List<(double Top, double Bottom, TextPointer Start)> Join(List<TableRow> band, Func<TableCell, List<(double Top, double Bottom, TextPointer Start)>> rowsOf)
    {
        var places = TablePlaces.Of(band.Select(r => (IEnumerable<TableCell>)r.Cells).ToList(), c => (c.RowSpan, c.ColumnSpan)).Select(p => (Place: p, Rows: rowsOf(p.Cell))).ToList();
        var columns = Enumerable.Range(0, places.Max(p => p.Place.Right)).Select(c => places.Where(p => p.Place.InColumn(c)).SelectMany(p => p.Rows).ToList())
            .OrderByDescending(r => r.Count).ThenByDescending(r => r.Count > 0 ? r[^1].Bottom : 0).ToList();
        var rows = columns[0];
        foreach (var row in columns.Skip(1).SelectMany(r => r))
            if (!rows.Any(r => r.Top < row.Bottom - 2 && row.Top < r.Bottom - 2)) rows.Add(row);
        rows.Sort((a, b) => a.Top.CompareTo(b.Top));
        return rows;
    }

    // How many rows a paragraph has, and where they are when they are not all alike
    private static (int Count, double Pitch, double Height, List<(double, double, TextPointer)>? Rows)? Look(Paragraph p)
    {
        var start = StartOf(p);
        var first = RectOf(start);
        if (first.IsEmpty) return null;
        Inline? last = null;
        (double, FontFamily, BaselineAlignment)? look = null;
        bool alike = true, broken = false;
        foreach (var inline in Places.Flat(p.Inlines))
        {
            last = inline;
            if (inline is LineBreak) broken = true;
            else if (inline is not Run run) alike = false;
            else if (run.ContentStart.CompareTo(run.ContentEnd) == 0) continue;
            else if (look == null) look = (run.FontSize, run.FontFamily, run.BaselineAlignment);
            else if (look != (run.FontSize, run.FontFamily, run.BaselineAlignment)) alike = false;
        }
        var end = p.ContentEnd.GetInsertionPosition(LogicalDirection.Backward) ?? p.ContentEnd;
        var bottom = end.GetCharacterRect(last is LineBreak ? LogicalDirection.Forward : LogicalDirection.Backward);
        if (!broken && !bottom.IsEmpty && bottom.Top < first.Bottom - 1 && bottom.Bottom > first.Top + 1) return (1, 0, first.Height, null);
        if (alike && !bottom.IsEmpty && last is not LineBreak && start.GetLineStartPosition(1, out int moved) is { } second && moved == 1)
        {
            double pitch = RectOf(second).Top - first.Top, rows = pitch > 1 ? (bottom.Top - first.Top) / pitch : 0;
            if (rows > 0.9 && Math.Abs(rows - Math.Round(rows)) < 0.04) return ((int)Math.Round(rows) + 1, pitch, first.Height, null);
        }
        var each = Walk(p, first.Top);
        return (Math.Max(1, each.Count), 0, first.Height, each.Count > 0 ? each : null);
    }

    // Most cells have a single row, which can be seen without walking through it
    private static List<(double Top, double Bottom, TextPointer Start)> RowsIn(Paragraph p, double from)
    {
        var start = StartOf(p);
        var first = RectOf(start);
        var end = (p.ContentEnd.GetInsertionPosition(LogicalDirection.Backward) ?? p.ContentEnd).GetCharacterRect(LogicalDirection.Backward);
        bool single = !first.IsEmpty && !end.IsEmpty && end.Top < first.Bottom - 1 && end.Bottom > first.Top + 1 && !Places.Flat(p.Inlines).Any(i => i is LineBreak);
        return single ? [(first.Top - from, first.Bottom - from, start)] : Walk(p, from);
    }

    private static List<(double Top, double Bottom, TextPointer Start)> Walk(Paragraph p, double from)
    {
        var rows = new List<(double, double, TextPointer)>();
        for (TextPointer? at = StartOf(p); at != null;)
        {
            var box = RectOf(at);
            if (!box.IsEmpty) rows.Add((box.Top - from, box.Bottom - from, at));
            at = at.GetLineStartPosition(1, out int moved);
            if (moved != 1 || at != null && at.CompareTo(p.ContentEnd) > 0) break;
        }
        return rows;
    }

    // ---- Size ---------------------------------------------------------------------------------------------------------

    private double Scale => _editor?.Zoom ?? 1;
    private double TextSize => (_editor?.Look.Size ?? 11) * NoteLook.PxPerPt * 0.82 * Scale;
    /// <summary>The room for the dot, right of the number.</summary>
    private double MarkRoom => (Dots ? 18 : 7) * Scale;

    private FormattedText Text(string text, bool strong, Brush ink) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, strong ? Strong : Plain, TextSize, ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override Size MeasureOverride(Size available) => new(Math.Ceiling(8 + Text(new string('0', _digits), true, Ink).Width + MarkRoom), 0);

    // ---- Drawing ------------------------------------------------------------------------------------------------------

    protected override void OnRender(DrawingContext d)
    {
        d.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // the mouse finds all of it
        _rows = Rows();
        var isMarked = Marked(_rows);
        double right = ActualWidth - MarkRoom, usual = (_editor?.Look.Size ?? 11) * NoteLook.PxPerPt * 1.35 * Scale;
        for (int i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            bool marked = isMarked.Contains(i);
            var text = Text(row.Number.ToString(CultureInfo.InvariantCulture), marked, marked ? MarkInk : Ink);
            // In the middle of the row; beside a picture at its top
            double height = row.Bottom - row.Top, middle = row.Top + (height > usual * 2.4 ? usual : height) / 2;
            d.DrawText(text, new Point(right - text.Width, middle - text.Height / 2));
            var dot = new Point(right + MarkRoom / 2, middle);
            if (marked) d.DrawEllipse(MarkInk, null, dot, 4.5 * Scale, 4.5 * Scale);
            else if (row.Number == _hover && Dots && _editor is { IsReadOnly: false }) d.DrawEllipse(null, new Pen(MarkInk, 1.2 * Scale), dot, 3.9 * Scale, 3.9 * Scale);
        }
    }

    // The rows in view
    private List<Row> Rows()
    {
        var rows = new List<Row>();
        if (_editor == null || ActualHeight <= 0 || _parts.Count == 0 || _editor.GetPositionFromPoint(new Point(ActualWidth + 1, 0), true) is not { } top) return rows;
        int low = 0, high = _parts.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            var start = StartOf(_parts[middle].Element);
            if (!start.IsInSameDocument(top)) return _last; // just deleted, and not counted again yet
            if (start.CompareTo(top) <= 0) low = middle + 1; else high = middle;
        }
        int more = 0;
        for (int i = Math.Max(0, low - 1); i < _parts.Count; i++)
        {
            var part = _parts[i];
            var start = StartOf(part.Element);
            if (!start.IsInSameDocument(top)) continue;
            var box = RectOf(start);
            if (box.IsEmpty) continue;
            // The first cell of a table's row can have its text lower than the others
            if (box.Top + Math.Min(0, part.Rows is [var highest, ..] ? highest.Top : 0) > ActualHeight) break;
            int before = part.Count;
            if (part.Layout != _layout) Measure(part);
            more += part.Count - before;
            // Only those in view, which in a paragraph of many hundred rows are few
            int from = part.Rows == null && part.Pitch > 0 ? Math.Clamp((int)(-box.Top / part.Pitch) - 1, 0, part.Count - 1) : 0;
            for (int r = from; r < part.Count; r++)
            {
                var (above, below) = part.Count == 1 && part.Rows == null ? (0, box.Height) : part.Row(r);
                if (box.Top + above > ActualHeight) break;
                if (box.Top + below >= 0) rows.Add(new Row(part, r, box.Top + above, box.Top + below));
            }
        }
        if (more != 0) Number();
        return _last = rows;
    }

    // Which of the rows have a mark
    private HashSet<int> Marked(List<Row> rows)
    {
        var marked = new HashSet<int>();
        if (_editor == null || rows.Count == 0 || !Dots) return marked;
        foreach (var place in _marks)
        {
            if (!place.IsInSameDocument(_editor.Document.ContentStart)) continue;
            var box = RectOf(place);
            if (box.IsEmpty || box.Bottom < rows[0].Top || box.Top > rows[^1].Bottom) continue;
            double middle = (box.Top + box.Bottom) / 2;
            int row = rows.FindIndex(r => middle >= r.Top && middle < r.Bottom);
            if (row >= 0) marked.Add(row);
        }
        return marked;
    }

    private static Rect RectOf(TextPointer at) => at.GetCharacterRect(LogicalDirection.Forward);

    private static TextPointer StartOf(TextElement part)
    {
        var at = part is Paragraph p ? p.ContentStart : part is TableRow { Cells: { Count: > 0 } cells } ? cells[0].ContentStart : part.ElementEnd;
        return at.GetInsertionPosition(LogicalDirection.Forward) ?? at;
    }

    // ---- Mouse --------------------------------------------------------------------------------------------------------

    // The row at this height; the room between two paragraphs belongs to the one above
    private Row? RowAt(double y)
    {
        if (_editor == null || (_rows ??= Rows()).Count == 0) return null;
        int i = _rows.FindLastIndex(r => y >= r.Top - 2);
        if (i < 0) return null;
        var row = _rows[i];
        bool isLast = row.Part == _parts[^1] && row.Index == row.Part.Count - 1;
        return isLast && y > row.Bottom + 4 ? null : row;
    }

    private void Hover(int number)
    {
        if (number == _hover) return;
        _hover = number;
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Hover(RowAt(e.GetPosition(this).Y)?.Number ?? -1); }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); Hover(-1); }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        e.Handled = true; // the caret stays where it is
        ToggleAt(e.GetPosition(this).Y);
    }

    /// <summary>Marks the row at this height, or takes its mark away.</summary>
    public void ToggleAt(double y)
    {
        if (Dots && StartAt(y) is { } start) _editor?.ToggleMark(start);
    }

    private TextPointer? StartAt(double y)
    {
        if (_stale) Count();
        return RowAt(y) is { } row ? row.Part.StartOfRow(row.Index) : null;
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e) { base.OnMouseRightButtonDown(e); e.Handled = true; }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        e.Handled = true;
        _editor?.AskForGutterMenu(StartAt(e.GetPosition(this).Y));
    }
}
