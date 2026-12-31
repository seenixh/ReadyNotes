using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace ReadyNotes.Views;

/// <summary>What floats above the window while notes are dragged: the note itself, and where it would land.</summary>
internal sealed class LiftLayer : Adorner
{
    private readonly Canvas _canvas = new();
    private readonly StackPanel _card = new();
    private readonly Border _hint, _line, _ring;
    private readonly TextBlock _hintText = new() { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };

    public LiftLayer(FrameworkElement over, string title, int count, double width) : base(over)
    {
        IsHitTestVisible = false;
        Brush Of(string name) => (Brush)over.FindResource(name);

        _ring = new Border { BorderBrush = Of("App.Accent"), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(7), Background = Of("App.AccentSoft"), Visibility = Visibility.Collapsed };
        _line = new Border { Background = Of("App.Accent"), Height = 3, CornerRadius = new CornerRadius(1.5), Visibility = Visibility.Collapsed };

        var text = new DockPanel();
        if (count > 1)
        {
            var badge = new Border { Background = Of("App.AccentSoft"), CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 0, 7, 1), Margin = new Thickness(8, 0, 0, 0), Child = new TextBlock { Text = count.ToString(), FontSize = 12, Foreground = Of("App.Text") } };
            DockPanel.SetDock(badge, Dock.Right);
            text.Children.Add(badge);
        }
        text.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Foreground = Of("App.TabOnText"), TextTrimming = TextTrimming.CharacterEllipsis });
        var shadow = new DropShadowEffect { BlurRadius = 0, ShadowDepth = 0, Opacity = 0.4, Direction = 270 };
        var paper = new Border { Background = Of("App.TabOn"), BorderBrush = Of("App.Accent"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6, 10, 7), Child = text, Width = width, Effect = shadow };
        _hint = new Border { Background = Of("App.TabOn"), BorderBrush = Of("App.Accent"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 1, 9, 2), Margin = new Thickness(14, 5, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 320, Child = _hintText, Visibility = Visibility.Collapsed };
        _hintText.Foreground = Of("App.TabOnText");
        _card.Children.Add(paper);
        _card.Children.Add(_hint);
        foreach (var e in new UIElement[] { _ring, _line, _card }) _canvas.Children.Add(e);
        AddVisualChild(_canvas);

        // It comes up from the list: a little larger, with its shadow falling further away
        var scale = new ScaleTransform(1, 1, width / 2, 16);
        paper.RenderTransform = scale;
        void Raise(DependencyProperty property, Animatable what, double to)
        {
            if (SystemParameters.ClientAreaAnimation) what.BeginAnimation(property, new DoubleAnimation(to, TimeSpan.FromMilliseconds(140)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
            else what.SetValue(property, to);
        }
        Raise(ScaleTransform.ScaleXProperty, scale, 1.04);
        Raise(ScaleTransform.ScaleYProperty, scale, 1.04);
        Raise(DropShadowEffect.BlurRadiusProperty, shadow, 18);
        Raise(DropShadowEffect.ShadowDepthProperty, shadow, 7);
    }

    /// <summary>What it says would happen, or null.</summary>
    public string? Hint => _hint.Visibility == Visibility.Visible ? _hintText.Text : null;

    public void FloatAt(Point corner) { Canvas.SetLeft(_card, corner.X); Canvas.SetTop(_card, corner.Y); }

    /// <summary>Shows where it would land: a line between two rows, or a ring around the row that takes it in.</summary>
    public void ShowTarget(Rect? line, Rect? ring, string? hint)
    {
        Put(_line, line);
        Put(_ring, ring);
        _hintText.Text = hint ?? "";
        _hint.Visibility = hint == null ? Visibility.Collapsed : Visibility.Visible;

        static void Put(Border what, Rect? where)
        {
            what.Visibility = where == null ? Visibility.Collapsed : Visibility.Visible;
            if (where is not { } r) return;
            Canvas.SetLeft(what, r.X);
            Canvas.SetTop(what, r.Y);
            (what.Width, what.Height) = (r.Width, r.Height);
        }
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _canvas;
    protected override Size MeasureOverride(Size constraint) { _canvas.Measure(AdornedElement.RenderSize); return AdornedElement.RenderSize; }
    protected override Size ArrangeOverride(Size size) { _canvas.Arrange(new Rect(size)); return size; }
}
