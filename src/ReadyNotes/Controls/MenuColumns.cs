using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ReadyNotes.Controls;

/// <summary>
/// The items of a menu, below each other. A menu never scrolls: when it is higher than the room there is on the screen, it
/// goes on in a second column beside the first, and so on.
/// </summary>
public sealed class MenuColumns : Panel
{
    private const double Gap = 9;
    private readonly List<(int From, int To, double Width)> _columns = [];

    public int Count => _columns.Count;

    protected override Size MeasureOverride(Size available)
    {
        foreach (UIElement child in InternalChildren) child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var heights = InternalChildren.Cast<UIElement>().Select(c => c is Separator ? -c.DesiredSize.Height : c.DesiredSize.Height).ToList();
        var parts = Split(heights, available.Height);
        double most = (available.Width - Gap * (parts.Count - 1)) / parts.Count, across = 0, down = 0;
        _columns.Clear();
        foreach (var (from, to) in parts)
        {
            double width = 0, height = 0;
            for (int i = from; i < to; i++) (width, height) = (Math.Max(width, InternalChildren[i].DesiredSize.Width), height + InternalChildren[i].DesiredSize.Height);
            if (width > most) // names that are very long are cut off
            {
                width = Math.Max(0, most);
                for (int i = from; i < to; i++) InternalChildren[i].Measure(new Size(width, double.PositiveInfinity));
            }
            _columns.Add((from, to, width));
            across += width;
            down = Math.Max(down, height);
        }
        return new Size(across + Gap * (parts.Count - 1), down);
    }

    /// <summary>
    /// Which items come in which column, from one up to another. A line between items has its height below zero; it isn't
    /// needed at the top or bottom of a column. The columns are made about as high as each other.
    /// </summary>
    internal static List<(int From, int To)> Split(IReadOnlyList<double> heights, double room)
    {
        double all = heights.Sum(Math.Abs);
        if (all <= room + 0.5 || heights.Count == 0) return [(0, heights.Count)];
        var parts = Fill(room);
        for (double less = Math.Max(all / parts.Count, heights.Max()); less < room; less += 4)
            if (Fill(less) is var even && even.Count == parts.Count) return even;
        return parts;

        List<(int, int)> Fill(double most)
        {
            var list = new List<(int, int)>();
            int from = 0;
            while (from < heights.Count)
            {
                if (heights[from] < 0) { from++; continue; }
                int to = from;
                double high = 0;
                while (to < heights.Count && (to == from || high + Math.Abs(heights[to]) <= most)) high += Math.Abs(heights[to++]);
                int next = to;
                while (heights[to - 1] < 0) to--;
                list.Add((from, to));
                from = next;
            }
            return list.Count > 0 ? list : [(0, heights.Count)];
        }
    }

    protected override Size ArrangeOverride(Size size)
    {
        double x = 0;
        int done = 0;
        double spare = _columns.Count == 0 ? 0 : Math.Max(0, size.Width - Gap * (_columns.Count - 1) - _columns.Sum(c => c.Width)) / _columns.Count;
        foreach (var (from, to, width) in _columns)
        {
            Hide(done, from);
            double y = 0;
            for (int i = from; i < to; i++)
            {
                double height = InternalChildren[i].DesiredSize.Height;
                InternalChildren[i].Arrange(new Rect(x, y, width + spare, height));
                y += height;
            }
            x += width + spare + Gap;
            done = to;
        }
        Hide(done, InternalChildren.Count);
        InvalidateVisual();
        return size;

        void Hide(int from, int to) { for (int i = from; i < to; i++) InternalChildren[i].Arrange(new Rect(0, 0, 0, 0)); }
    }

    // A thin line between two columns
    protected override void OnRender(DrawingContext draw)
    {
        base.OnRender(draw);
        if (_columns.Count < 2 || TryFindResource("App.Line") is not Brush line) return;
        double x = 0, spare = Math.Max(0, ActualWidth - Gap * (_columns.Count - 1) - _columns.Sum(c => c.Width)) / _columns.Count;
        foreach (var column in _columns.SkipLast(1))
        {
            x += column.Width + spare + Gap;
            draw.DrawRectangle(line, null, new Rect(Math.Round(x - Gap / 2) - 1, 4, 1, Math.Max(0, ActualHeight - 8)));
        }
    }

    // With the arrow keys, the item below the last one of a column is the first one of the next
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled || _columns.Count < 2 || e.Key is not (Key.Up or Key.Down) || e.OriginalSource is not MenuItem { IsSubmenuOpen: false } from) return;
        int at = InternalChildren.IndexOf(from), step = e.Key == Key.Down ? 1 : -1, count = InternalChildren.Count;
        if (at < 0) return;
        for (int i = 1; i < count; i++)
            if (InternalChildren[((at + step * i) % count + count) % count] is MenuItem { IsEnabled: true, IsVisible: true } next)
            {
                next.Focus();
                e.Handled = true;
                return;
            }
    }
}
