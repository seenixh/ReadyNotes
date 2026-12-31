using System.Windows;
using System.Windows.Controls;

namespace ReadyNotes.Controls;

/// <summary>Lays tabs out in rows stacked on each other, with a set number of tabs in each.</summary>
public sealed class TabRowsPanel : Panel
{
    public static readonly DependencyProperty PerRowProperty = DependencyProperty.Register(nameof(PerRow), typeof(int), typeof(TabRowsPanel),
        new FrameworkPropertyMetadata(5, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public const double WidestTab = 230, NarrowestTab = 150;

    /// <summary>Tabs in each row; 0 for as many as fit.</summary>
    public int PerRow { get => (int)GetValue(PerRowProperty); set => SetValue(PerRowProperty, value); }

    private int _columns = 1;
    private double _tab, _row;

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? 1000 : available.Width;
        (_columns, _tab) = Columns(width, PerRow, InternalChildren.Count);
        _row = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(_tab, double.PositiveInfinity));
            _row = Math.Max(_row, child.DesiredSize.Height);
        }
        int rows = (InternalChildren.Count + _columns - 1) / _columns;
        return new Size(width, rows * _row);
    }

    public static (int Columns, double Tab) Columns(double width, int perRow, int count)
    {
        int columns = perRow > 0 ? perRow : Math.Max(1, (int)(width / NarrowestTab));
        if (perRow <= 0 && count < columns) columns = Math.Max(1, count);
        return (columns, Math.Min(WidestTab, Math.Floor(width / columns)));
    }

    protected override Size ArrangeOverride(Size size)
    {
        for (int i = 0; i < InternalChildren.Count; i++)
            InternalChildren[i].Arrange(new Rect(i % _columns * _tab, i / _columns * _row, _tab, _row));
        return size;
    }

    /// <summary>The place among the tabs that this point stands for.</summary>
    public int IndexAt(Point p)
    {
        if (_tab <= 0 || _row <= 0) return 0;
        int column = Math.Clamp((int)(p.X / _tab), 0, _columns - 1), row = Math.Max(0, (int)(p.Y / _row));
        return Math.Clamp(row * _columns + column, 0, Math.Max(0, InternalChildren.Count - 1));
    }
}
