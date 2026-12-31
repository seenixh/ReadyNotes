using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Path = System.Windows.Shapes.Path;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

/// <summary>A post-it as it is seen: a square of colored paper to write on, with a strip along the top to take it by.</summary>
public sealed class StickyView : Grid
{
    private readonly Border _paper, _strip, _edge;
    private readonly TextBlock _hint = new() { Text = "Write here", IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10, 5, 4, 0) };
    private readonly DropShadowEffect _shadow = new() { BlurRadius = 9, ShadowDepth = 2.5, Opacity = 0.3, Direction = 285 };
    private readonly ScaleTransform _zoom = new(1, 1), _lift = new(1, 1);
    private readonly RotateTransform _tilt = new();
    private readonly TranslateTransform _place = new();
    private bool _found;

    public StuckNote Note { get; }
    public TextBox Box { get; }
    /// <summary>Writes it at the top of the note and takes the post-it away.</summary>
    public Button TakeIn { get; }
    /// <summary>Puts it on the desktop, or from there back on its note.</summary>
    public Button Across { get; }
    public Button More { get; }
    /// <summary>The corner it is made larger by.</summary>
    public FrameworkElement Grip { get; }

    private readonly TextBlock _due = new() { FontSize = 11, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, IsHitTestVisible = false, Margin = new Thickness(8, 0, 0, 0) };

    /// <param name="desk">It is on the desktop, not on its note.</param>
    public StickyView(StuckNote note, Style text, Style button, Brush dim, bool readOnly, bool desk = false)
    {
        Note = note;
        Focusable = false;
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
        RowDefinitions.Add(new RowDefinition());
        LayoutTransform = _zoom;
        RenderTransformOrigin = new Point(0.5, 0.4);
        RenderTransform = new TransformGroup { Children = { _lift, _tilt, _place } };

        // The shadow is on the paper alone: words inside an effect would be blurred
        _paper = new Border { Effect = _shadow, CornerRadius = new CornerRadius(1.5) };
        SetRowSpan(_paper, 2);
        _strip = new Border { CornerRadius = new CornerRadius(1.5, 1.5, 0, 0), Cursor = readOnly ? null : Cursors.SizeAll, ToolTip = readOnly ? null : "Drag it by here, or by its paper, to move it" };
        ToolTipService.SetInitialShowDelay(_strip, 900);
        _edge = new Border { BorderBrush = new SolidColorBrush(Color.FromArgb(0x26, 0, 0, 0)), BorderThickness = new Thickness(0.7), CornerRadius = new CornerRadius(1.5), IsHitTestVisible = false };
        SetRowSpan(_edge, 2);
        Children.Add(_paper);
        Children.Add(_strip);

        Path Drawn(string data) => new() { Data = Geometry.Parse(data), Stroke = (Brush)button.Setters.OfType<Setter>().First(s => s.Property == Control.ForegroundProperty).Value, StrokeThickness = 1.3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
        TakeIn = new Button { Style = button, Content = Drawn("M1,1 H11 M6,11.5 V4.2 M2.8,7.4 L6,4.2 L9.2,7.4"), ToolTip = "Add this to the top of the note, and remove the post-it" };
        More = new Button { Style = button, Content = Drawn("M0.5,0 H0.6 M5,0 H5.1 M9.5,0 H9.6"), ToolTip = "Color and more" };
        ((Path)More.Content).StrokeThickness = 2.2;
        Across = new Button { Style = button, Content = Drawn(desk ? "M11,1 L2,10 M2,3.8 V10 H8.2" : "M1,11 L10,2 M3.8,2 H10 V8.2"), ToolTip = desk ? "Put it back on its note" : "Pull it off the note and leave it on the desktop" };
        AutomationProperties.SetName(Across, desk ? "Put the post-it back on its note" : "Put the post-it on the desktop");
        AutomationProperties.SetName(TakeIn, "Add to the top of the note and remove the post-it");
        AutomationProperties.SetName(More, "More about the post-it");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 2, 0), Visibility = readOnly ? Visibility.Collapsed : Visibility.Visible };
        buttons.Children.Add(More);
        buttons.Children.Add(Across);
        buttons.Children.Add(TakeIn);
        var strip = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Right);
        strip.Children.Add(buttons);
        strip.Children.Add(_due);
        _due.Foreground = (Brush)button.Setters.OfType<Setter>().First(s => s.Property == Control.ForegroundProperty).Value;

        Box = new TextBox { Style = text, Text = note.Text, IsReadOnly = readOnly, UndoLimit = 500 };
        Box.ContextMenu = null; // said out loud, or the box brings a menu of its own
        AutomationProperties.SetName(Box, "Post-it");
        SetRow(Box, 1);
        SetRow(_hint, 1);
        _hint.Foreground = dim;
        Children.Add(Box);
        Children.Add(_hint);
        Children.Add(strip);

        Grip = new Border { Width = 16, Height = 16, Background = Brushes.Transparent, Cursor = Cursors.SizeNWSE, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Visibility = readOnly ? Visibility.Collapsed : Visibility.Visible, ToolTip = "Drag to change its size",
            Child = new Path { Data = Geometry.Parse("M12,5 L5,12 M12,9 L9,12"), Stroke = dim, StrokeThickness = 1, IsHitTestVisible = false } };
        ToolTipService.SetInitialShowDelay(Grip, 900);
        SetRow(Grip, 1);
        Children.Add(Grip);
        Children.Add(_edge);

        Box.TextChanged += (_, _) => ShowHint();
        ShowHint();
        ShowColor();
    }

    /// <summary>The time of its reminder, on the strip.</summary>
    public void ShowDue(DateTime? due)
    {
        _due.Inlines.Clear();
        if (due is not { } at) { _due.ToolTip = null; return; }
        _due.Inlines.Add(new System.Windows.Documents.Run("\uEA8F") { FontFamily = (FontFamily)Application.Current.FindResource("Icons"), FontSize = 10 });
        _due.Inlines.Add(" " + Core.Times.Short(at, DateTime.Now));
    }

    public string Due => _due.Inlines.Count == 0 ? "" : ((System.Windows.Documents.Run)_due.Inlines.LastInline).Text.Trim();

    private void ShowHint() => _hint.Visibility = Box.Text.Length == 0 && !Box.IsReadOnly ? Visibility.Visible : Visibility.Collapsed;

    public void ShowColor()
    {
        var (_, paper, strip) = Sticky.Colors.First(c => c.Name == Note.Color);
        var color = (Color)ColorConverter.ConvertFromString(paper);
        // A little darker towards the bottom, where the paper bends away from the light
        static byte Darker(byte c) => (byte)(c * 0.965);
        _paper.Background = new LinearGradientBrush(color, Color.FromRgb(Darker(color.R), Darker(color.G), Darker(color.B)), 90);
        _strip.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(strip));
    }

    public void ShowFont(NoteLook look)
    {
        Box.FontFamily = _hint.FontFamily = NoteStyles.Font(look.Font);
        Box.FontSize = _hint.FontSize = Math.Max(9, look.Size * NoteLook.PxPerPt * 0.93);
    }

    /// <summary>What is searched for is on it.</summary>
    public bool Found
    {
        get => _found;
        set
        {
            if (_found == value) return;
            _found = value;
            _edge.BorderThickness = new Thickness(value ? 2 : 0.7);
            if (value) _edge.SetResourceReference(Border.BorderBrushProperty, "App.Accent"); else _edge.BorderBrush = new SolidColorBrush(Color.FromArgb(0x26, 0, 0, 0));
        }
    }

    /// <summary>Its upper left corner in the layer.</summary>
    public Point Corner => new(_place.X, _place.Y);

    /// <summary>Puts it there, that large, at this zoom. Only what is different is touched, for this is asked after each layout.</summary>
    public void PutAt(Rect box, double zoom)
    {
        MoveTo(box.TopLeft);
        if (_zoom.ScaleX != zoom) _zoom.ScaleX = _zoom.ScaleY = zoom;
        double width = Math.Round(box.Width / zoom, 1), height = Math.Round(box.Height / zoom, 1);
        if (Width != width) Width = width;
        if (Height != height) Height = height;
    }

    public void MoveTo(Point corner)
    {
        // On whole dots of the screen, so that the words stay sharp
        var dpi = VisualTreeHelper.GetDpi(this);
        double x = Math.Round(corner.X * dpi.DpiScaleX) / dpi.DpiScaleX, y = Math.Round(corner.Y * dpi.DpiScaleY) / dpi.DpiScaleY;
        if (_place.X != x) _place.X = x;
        if (_place.Y != y) _place.Y = y;
    }

    /// <summary>Taken up, it comes off the paper: a little larger and askew, with its shadow falling further away.</summary>
    public void Lift(bool up)
    {
        void To(Animatable what, DependencyProperty property, double value)
        {
            if (SystemParameters.ClientAreaAnimation) what.BeginAnimation(property, new DoubleAnimation(value, TimeSpan.FromMilliseconds(130)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
            else what.SetValue(property, value);
        }
        To(_lift, ScaleTransform.ScaleXProperty, up ? 1.03 : 1);
        To(_lift, ScaleTransform.ScaleYProperty, up ? 1.03 : 1);
        To(_tilt, RotateTransform.AngleProperty, up ? -1.6 : 0);
        To(_shadow, DropShadowEffect.BlurRadiusProperty, up ? 20 : 9);
        To(_shadow, DropShadowEffect.ShadowDepthProperty, up ? 8 : 2.5);
    }

    /// <summary>Whether something on it takes the mouse for itself: a button, a scroll bar, or the words when it is being written on.</summary>
    internal bool TakesMouse(DependencyObject source)
    {
        for (DependencyObject? e = source; e != null && e != this; e = e is Visual ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e))
            if (e is ButtonBase or ScrollBar || e == Box && (Box.IsKeyboardFocusWithin || Box.IsReadOnly)) return true;
        return false;
    }
}
