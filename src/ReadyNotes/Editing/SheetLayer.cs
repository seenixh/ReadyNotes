using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

/// <summary>Drawn over a note that is shown as on paper: the edge of the sheet, a line where each page ends, and the header and footer.</summary>
public sealed class SheetLayer : FrameworkElement
{
    public static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(SheetLayer), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty BesideProperty = DependencyProperty.Register(nameof(Beside), typeof(Brush), typeof(SheetLayer), new FrameworkPropertyMetadata(Brushes.LightGray, FrameworkPropertyMetadataOptions.AffectsRender));

    public SheetLayer() => (IsHitTestVisible, ClipToBounds) = (false, true);

    public Brush Ink { get => (Brush)GetValue(InkProperty); set => SetValue(InkProperty, value); }
    /// <summary>What lies beside the sheet.</summary>
    public Brush Beside { get => (Brush)GetValue(BesideProperty); set => SetValue(BesideProperty, value); }
    public NoteEditor? Editor { get; set; }

    /// <summary>The lines that can be seen now: the number of the page that starts there, and how far down it is.</summary>
    public List<(int Page, double Y)> Shown { get; } = [];

    protected override void OnRender(DrawingContext d)
    {
        Shown.Clear();
        if (Editor is not { Paged: true } e) return;
        double zoom = e.Zoom, gutter = e.Numbers is { IsVisible: true } g ? g.ActualWidth : 0;
        var page = e.Page;
        var around = e.Document.PagePadding;
        var view = new Rect(gutter, 0, Math.Max(0, e.ViewportWidth * zoom), Math.Max(0, e.ViewportHeight * zoom));
        double left = gutter - e.HorizontalOffset * zoom, top = -e.VerticalOffset * zoom, right = left + page.Sheet.Width * zoom;
        double textLeft = left + around.Left * zoom, textRight = right - around.Right * zoom;
        d.PushClip(new RectangleGeometry(view));

        if (right < view.Right)
        {
            d.DrawRectangle(Beside, null, new Rect(right, 0, view.Right - right, view.Height));
            d.DrawLine(new Pen(Ink, 0.5), new Point(right, 0), new Point(right, view.Height));
        }

        FormattedText Text(string text, double width) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12 * zoom, Ink, VisualTreeHelper.GetDpi(this).PixelsPerDip)
            { MaxTextWidth = Math.Max(20, width), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        void Line(string text, ParaAlign align, double middle, int number)
        {
            if (text.Length == 0) return;
            var line = Text(PageSetup.Fill(text, e.Title, number, e.PageStarts.Count + 1, DateTime.Today), textRight - textLeft);
            line.TextAlignment = align switch { ParaAlign.Center => TextAlignment.Center, ParaAlign.Right => TextAlignment.Right, _ => TextAlignment.Left };
            d.DrawText(line, new Point(textLeft, middle - line.Height / 2));
        }
        Line(page.Header, page.HeaderAlign, top + around.Top * zoom / 2, 1);
        if (page.Footer.Length > 0 && e.Document.ContentEnd.GetCharacterRect(LogicalDirection.Backward) is { IsEmpty: false } end) Line(page.Footer, page.FooterAlign, end.Bottom + around.Bottom * zoom / 2, e.PageStarts.Count + 1);

        var pen = new Pen(Ink, 1) { DashStyle = new DashStyle([5, 4], 0) };
        int n = 1;
        foreach (var start in e.PageStarts)
        {
            n++;
            if (!start.IsInSameDocument(e.Document.ContentStart)) continue;
            var box = start.GetCharacterRect(LogicalDirection.Forward);
            if (box.IsEmpty || box.Top < -20) continue;
            if (box.Top > view.Height + 20) break;
            double y = Math.Round(box.Top - 1.5 * zoom) + 0.5;
            d.DrawLine(pen, new Point(Math.Max(left, view.Left), y), new Point(Math.Min(right, view.Right), y));
            // Beside the sheet when there is room for it, else in its margin
            var label = Text($"Page {n}", 90 * zoom);
            double x = right + 8 + label.Width < view.Right ? right + 8 : Math.Min(right, view.Right) - label.Width - 6;
            if (x < right) d.DrawRectangle(Beside, null, new Rect(x - 4, y - label.Height / 2, label.Width + 8, label.Height));
            d.DrawText(label, new Point(x, y - label.Height / 2));
            Shown.Add((n, y));
        }
        d.Pop();
    }
}
