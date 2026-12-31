using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

/// <summary>The toolbar of a picture space. It never takes the keyboard, so what is picked or written on stays that.</summary>
public sealed class SpaceBar : Border
{
    /// <summary>Colors for lines and words.</summary>
    public static readonly (string Name, string? Color)[] Inks =
        [("Red", "#E5484D"), ("Orange", "#E2700C"), ("Yellow", "#FFC800"), ("Green", "#3F9B52"), ("Teal", "#0F9C8C"), ("Blue", "#3B82E6"), ("Purple", "#9A5FD0"), ("Pink", "#DB4A92"), ("Gray", "#85858F"), ("Black", "#000000"), ("White", "#FFFFFF")];
    /// <summary>Colors to fill a shape or a text box with. The later ones can be seen through.</summary>
    public static readonly (string Name, string? Color)[] Fills =
        [.. Inks, ("Light yellow", "#FFF3B0"), ("Light green", "#D3F2D8"), ("Light blue", "#D3E6FB"), ("Light pink", "#FBD9E7"),
         ("See-through red", "#40E5484D"), ("See-through yellow", "#59FFC800"), ("See-through green", "#403F9B52"), ("See-through blue", "#403B82E6"), ("See-through gray", "#4085858F")];
    /// <summary>Colors behind all of a picture space.</summary>
    public static readonly (string Name, string? Color)[] Grounds =
        [("White", "#FFFFFF"), ("Light gray", "#EDEDF0"), ("Gray", "#B9B9C2"), ("Dark gray", "#3A3A42"), ("Black", "#000000"),
         ("Cream", "#FBF3DF"), ("Parchment", "#E9D8B4"), ("Yellow", "#FFF3B0"), ("Peach", "#FFE0CC"), ("Pink", "#FBD9E7"),
         ("Lilac", "#E8DDF8"), ("Light blue", "#D3E6FB"), ("Mint", "#D3F2D8"), ("Navy", "#1F2F4A"), ("Forest", "#22402E")];

    private readonly SpaceLayer _layer;
    private readonly WrapPanel _panel = new();
    private readonly Popup _popup = new() { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom };
    private readonly Dictionary<SpaceKind, ToggleButton> _tools = [];
    private readonly ToggleButton _pick, _more, _stickers, _bold, _italic, _crop;
    private readonly ButtonBase _hide, _color, _fill, _thick, _size, _align, _left, _right, _across, _down, _order, _twice, _delete;
    private readonly Rectangle _colorNow = Strip(), _fillNow = Strip(), _groundNow = Strip();
    private readonly TextBlock _sizeNow = new() { FontSize = 12 };

    /// <summary>Pictures are to be picked from files.</summary>
    public event Action? PicturesWanted;
    /// <summary>The stickers are to be shown, below this button.</summary>
    public event Action<FrameworkElement>? StickersWanted;
    /// <summary>Whether a sticker is being stamped.</summary>
    internal bool Stamps { get => _stamps; set { if (_stamps == value) return; _stamps = value; Show(); } }
    private bool _stamps;
    /// <summary>The menu with everything else is wanted, below this button.</summary>
    public event Action<UIElement>? MoreWanted;

    public SpaceBar(SpaceLayer layer)
    {
        _layer = layer;
        Focusable = false;
        CornerRadius = new CornerRadius(7);
        BorderThickness = new Thickness(1);
        Padding = new Thickness(3, 2, 3, 2);
        SetResourceReference(BackgroundProperty, "App.TabNow");
        SetResourceReference(BorderBrushProperty, "App.Line");
        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 9, ShadowDepth = 1.5, Opacity = 0.25 };
        AutomationProperties.SetName(this, "Picture toolbar");
        Child = _panel;
        // Clicks between the buttons aren't for the note below
        MouseDown += (_, e) => e.Handled = true;
        MouseUp += (_, e) => e.Handled = true;
        Cursor = System.Windows.Input.Cursors.Arrow;

        Button(Glyph("\uE8B9"), "Add pictures", () => PicturesWanted?.Invoke());
        Divide();
        _pick = Toggle(Drawn("M3.5,1.5 L3.5,13 L6.6,10.2 L8.7,14.6 L10.6,13.7 L8.6,9.4 L12.6,9.2 Z"), "Select, move and resize (Esc)", () => _layer.Tool = null);
        Tool(SpaceKind.Box, "Rectangle");
        Tool(SpaceKind.Oval, "Circle. Hold Shift for a round one.");
        Tool(SpaceKind.Arrow, "Arrow. Hold Shift for a straight one.");
        Tool(SpaceKind.Line, "Line. Hold Shift for a straight one.");
        _more = Toggle(Glyph("\uE70D", 9), "More shapes", OpenShapes);
        _more.Width = _more.MinWidth = 18;
        Tool(SpaceKind.Pen, "Pen", Glyph("\uE76D"));
        Tool(SpaceKind.Marker, "Highlighter", Glyph("\uE7E6"));
        Tool(SpaceKind.Text, "Text box", new TextBlock { Text = "T", FontSize = 16, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Georgia") });
        Tool(SpaceKind.Step, "Numbers: each click puts the next one", new Grid { Children = { new Ellipse { Width = 16, Height = 16, StrokeThickness = 1.4 }.Inked(Shape.StrokeProperty), new TextBlock { Text = "1", FontSize = 10.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } } });
        _stickers = Toggle(Glyph("\uE76E"), "Stickers: pick one, and each click stamps it", () => StickersWanted?.Invoke(_stickers!));
        Tool(SpaceKind.Blur, "Blur: drag over what isn't to be read", Blurry());
        _hide = Button(Glyph("\uE70D", 9), "More ways to hide something", OpenHide);
        _hide.Width = _hide.MinWidth = 18;
        Divide();
        _color = Button(new Grid { Children = { Glyph("\uE8D3").Up(), _colorNow } }, "Color of lines and text", () => OpenColors(_color!, Inks, _layer.ColorNow, NoColor(), _layer.SetColor));
        _fill = Button(new Grid { Children = { Drawn("M2,7 L8,1.5 L13.6,7 L8,12.4 Z M8,1.5 L6,0.4 M14.6,9.4 L14.6,12", 15).Up(), _fillNow } }, "Fill color", () => OpenColors(_fill!, Fills, _layer.FillNow, "No fill", _layer.SetFill));
        _thick = Button(Drawn("M2,3 L14,3 M2,3.2 L14,3.2 M2,7.4 L14,7.4 M2,8 L14,8 M2,8.6 L14,8.6 M2,12 L14,12 M2,12.8 L14,12.8 M2,13.6 L14,13.6 M2,14.2 L14,14.2"), "Thickness", OpenThick);
        _size = Button(new StackPanel { Orientation = Orientation.Horizontal, Children = { _sizeNow, new TextBlock { Text = "\uE70D", FontSize = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 1, 0, 0) }.InIcons() } }, "Text size", OpenSizes);
        _bold = Toggle(new TextBlock { Text = "B", FontWeight = FontWeights.Bold, FontSize = 14 }, "Bold", () => _layer.SetBold(!_layer.Picked.Any(i => i.Bold)));
        _italic = Toggle(new TextBlock { Text = "I", FontStyle = FontStyles.Italic, FontSize = 14, FontFamily = new FontFamily("Georgia") }, "Italic", () => _layer.SetItalic(!_layer.Picked.Any(i => i.Italic)));
        _align = Button(Glyph("\uE8E4"), "Align the text", () => OpenMenu(_align!, menu =>
        {
            foreach (var (name, to) in new[] { ("_Left", ParaAlign.Left), ("_Center", ParaAlign.Center), ("_Right", ParaAlign.Right) }) Item(menu, name, () => _layer.SetWords(to), _layer.Picked.Any(i => i.Kind == SpaceKind.Text && i.Align == to));
        }));
        Divide();
        const string turn = "M12.9,8.3 A5.1,5.1 0 1 1 10.4,3.4 M10.7,0.6 L10.9,3.8 L7.7,4";
        _left = Button(new Grid { Children = { Drawn(turn) }, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(-1, 1) }, "Rotate left", () => _layer.Turn(-90));
        _right = Button(Drawn(turn), "Rotate right. The round grip rotates it freely.", () => _layer.Turn(90));
        _across = Button(Drawn("M6.4,3 L6.4,13 L1,13 Z M9.6,3 L9.6,13 L15,13 Z M8,0.5 L8,2.5 M8,4.5 L8,6.5 M8,8.5 L8,10.5 M8,12.5 L8,14.5"), "Flip horizontally", () => _layer.Flip(true));
        _down = Button(Drawn("M3,6.4 L13,6.4 L13,1 Z M3,9.6 L13,9.6 L13,15 Z M0.5,8 L2.5,8 M4.5,8 L6.5,8 M8.5,8 L10.5,8 M12.5,8 L14.5,8"), "Flip vertically", () => _layer.Flip(false));
        _crop = Toggle(Glyph("\uE7A8"), "Crop picture", () => _layer.Cropping = !_layer.Cropping);
        _order = Button(Glyph("\uE81E"), "Order", () => OpenMenu(_order!, FillOrder));
        _twice = Button(Glyph("\uE8C8"), "Duplicate (Ctrl+D)", _layer.Duplicate);
        _delete = Button(Glyph("\uE74D"), "Delete (Del)", _layer.Delete);
        Divide();
        Ground = Button(new Grid { Children = { Glyph("\uE790").Up(), _groundNow } }, "Background color of the picture space", () => OpenColors(Ground!, Grounds, _layer.Space.Fill, "No color: like the note", _layer.SetGround));
        More = Button(Glyph("\uE712"), "More", () => MoreWanted?.Invoke(More!));
        Button(Glyph("\uE73E"), "Done: back to the text", () => _layer.Stop());
        _layer.Changed += Show;
        _popup.Closed += (_, _) => Show();
    }

    public ButtonBase Ground { get; }
    public ButtonBase More { get; }

    /// <summary>The buttons, by what they say about themselves.</summary>
    internal IEnumerable<ButtonBase> Buttons => _panel.Children.OfType<ButtonBase>();
    internal Popup Open => _popup;

    // What can be done with what is picked, and how that looks
    private void Show()
    {
        if (!_layer.IsActive) { _popup.IsOpen = false; return; }
        var picked = _layer.Picked.ToList();
        bool any = picked.Count > 0, words = picked.Any(i => i.Kind == SpaceKind.Text) || _layer.Tool == SpaceKind.Text;
        _pick.IsChecked = _layer.Tool == null && !_stamps;
        foreach (var (kind, button) in _tools) button.IsChecked = _layer.Tool == kind && !(_layer.Covers && kind == SpaceKind.Box);
        _more.IsChecked = _layer.Tool is { } tool && !_tools.ContainsKey(tool) && tool != SpaceKind.Pixels;
        _stickers.IsChecked = _stamps;
        foreach (var b in new UIElement[] { _size, _bold, _italic, _align }) b.Visibility = words ? Visibility.Visible : Visibility.Collapsed;
        _sizeNow.Text = Math.Round(_layer.SizeNow, 1).ToString(CultureInfo.CurrentCulture);
        _bold.IsChecked = picked.Any(i => i.Bold);
        _italic.IsChecked = picked.Any(i => i.Italic);
        foreach (var b in new UIElement[] { _left, _right, _across, _down, _order, _twice, _delete }) b.IsEnabled = any;
        bool only = any ? picked.All(i => i.Kind == SpaceKind.Text) : _layer.Tool == SpaceKind.Text;
        foreach (var b in new UIElement[] { _across, _down, _crop }) b.Visibility = only ? Visibility.Collapsed : Visibility.Visible; // words can't be flipped
        _delete.IsEnabled = any || _layer.Space.Items.Count == 0;
        _across.IsEnabled = _down.IsEnabled = picked.Count > 1 || picked.Any(i => i.CanFlip || i.Angle != 0);
        _crop.IsEnabled = _layer.One is { Kind: SpaceKind.Picture };
        _crop.IsChecked = _layer.Cropping;
        bool hides = any ? picked.All(i => i.Hides) : _layer.Tool is SpaceKind.Blur or SpaceKind.Pixels;
        bool stickers = any && picked.All(i => i.Kind == SpaceKind.Sticker); // they have their own colors
        _color.IsEnabled = !hides && !stickers;
        _thick.IsEnabled = !stickers;
        _fill.IsEnabled = any ? picked.Any(i => i.CanFill) : _layer.Tool is null or SpaceKind.Box or SpaceKind.Round or SpaceKind.Oval or SpaceKind.Triangle or SpaceKind.Diamond or SpaceKind.Star or SpaceKind.Bubble or SpaceKind.Text;
        _thick.ToolTip = hides ? "How strong it blurs" : "Thickness";
        AutomationProperties.SetName(_thick, (string)_thick.ToolTip);
        _colorNow.Fill = NoteColor.Brush(_layer.ColorNow) ?? (words ? (Brush)FindResource("App.Text") : Brushes.Transparent);
        _fillNow.Fill = NoteColor.Brush(_layer.FillNow) ?? Brushes.Transparent;
        _groundNow.Fill = NoteColor.Brush(_layer.Space.Fill) ?? Brushes.Transparent;
    }

    private string NoColor() => _layer.Picked.Any(i => i.Kind == SpaceKind.Text) || _layer.Tool == SpaceKind.Text ? "Like the note's text" : _layer.Picked.Any(i => i.Kind == SpaceKind.Picture) ? "No frame" : "No line";

    // ---- What opens from it -----------------------------------------------------------------------------------------------

    private void OpenPopup(UIElement from, UIElement content)
    {
        _popup.PlacementTarget = from;
        _popup.Child = new Border { Style = (Style)FindResource("PopupBox"), Child = content };
        _popup.IsOpen = true;
    }

    private void OpenColors(UIElement from, (string Name, string? Color)[] colors, string? now, string none, Action<string?> pick)
    {
        void Pick(string? color) { _popup.IsOpen = false; pick(color); }
        var all = new StackPanel();
        var no = new Button { Style = (Style)FindResource("Flat"), Content = none, HorizontalContentAlignment = HorizontalAlignment.Left, HorizontalAlignment = HorizontalAlignment.Stretch };
        no.Click += (_, _) => Pick(null);
        all.Children.Add(no);
        var grid = new UniformGrid { Columns = 5 };
        foreach (var (name, color) in colors)
        {
            bool on = string.Equals(now, color, StringComparison.OrdinalIgnoreCase);
            var swatch = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(5), Background = NoteColor.Brush(color), BorderThickness = new Thickness(on ? 2.5 : 1) };
            swatch.SetResourceReference(BorderBrushProperty, on ? "App.Accent" : "App.Line");
            var b = new Button { Style = (Style)FindResource("Flat"), Content = swatch, Padding = new Thickness(3), Height = 32, ToolTip = name };
            AutomationProperties.SetName(b, name);
            b.Click += (_, _) => Pick(color);
            grid.Children.Add(b);
        }
        all.Children.Add(grid);
        var other = new Button { Style = (Style)FindResource("Flat"), Content = "Other color...", HorizontalContentAlignment = HorizontalAlignment.Left, HorizontalAlignment = HorizontalAlignment.Stretch };
        other.Click += (_, _) =>
        {
            _popup.IsOpen = false;
            if (ColorWindow.Ask(Window.GetWindow(this), NoteColor.Parse(now)) is { } color) pick($"#{color.R:X2}{color.G:X2}{color.B:X2}");
        };
        all.Children.Add(other);
        OpenPopup(from, all);
    }

    private void OpenShapes()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (kind, name) in new[] { (SpaceKind.Round, "Rounded rectangle"), (SpaceKind.Triangle, "Triangle"), (SpaceKind.Diamond, "Diamond"), (SpaceKind.Star, "Star"), (SpaceKind.Bubble, "Speech bubble"), (SpaceKind.Arrows, "Arrow with two heads") })
        {
            var b = new Button { Style = (Style)FindResource("Flat"), Content = Icon(kind), ToolTip = name, Padding = new Thickness(4) };
            AutomationProperties.SetName(b, name);
            b.Click += (_, _) => { _popup.IsOpen = false; _layer.Tool = kind; };
            row.Children.Add(b);
        }
        OpenPopup(_more, row);
    }

    private void OpenHide() => OpenMenu(_hide, menu =>
    {
        Item(menu, "_Blur", () => _layer.Tool = SpaceKind.Blur, _layer.Tool == SpaceKind.Blur);
        Item(menu, "_Pixelate", () => _layer.Tool = SpaceKind.Pixels, _layer.Tool == SpaceKind.Pixels);
        Item(menu, "Cover in b_lack", _layer.Cover, _layer.Covers);
    });

    private void OpenThick()
    {
        bool hides = _layer.Picked.Any() ? _layer.Picked.All(i => i.Hides) : _layer.Tool is SpaceKind.Blur or SpaceKind.Pixels;
        double now = _layer.ThickNow;
        OpenMenu(_thick, menu =>
        {
            if (hides) { foreach (var (name, strong) in new[] { ("_Light", 5d), ("_Medium", 10), ("_Strong", 18), ("_Very strong", 32) }) Item(menu, name, () => _layer.SetThick(strong), now == strong); return; }
            Item(menu, _layer.Picked.Any(i => i.Kind == SpaceKind.Picture) ? "No frame" : "No line", () => _layer.SetThick(0), now == 0);
            foreach (double w in new[] { 1d, 2, 3, 5, 8, 12, 16, 24 })
            {
                var line = new Border { Height = w, Width = 60, VerticalAlignment = VerticalAlignment.Center };
                line.SetResourceReference(BackgroundProperty, "App.Text");
                var item = Item(menu, "", () => _layer.SetThick(w), Math.Abs(now - w) < 0.05);
                item.Header = line;
                AutomationProperties.SetName(item, $"{w} wide");
            }
        });
    }

    private void OpenSizes() => OpenMenu(_size, menu =>
    {
        foreach (double size in new[] { 8d, 10, 11, 12, 14, 16, 18, 20, 24, 28, 36, 48, 72 }) Item(menu, size.ToString(CultureInfo.CurrentCulture), () => _layer.SetSize(size), Math.Abs(_layer.SizeNow - size) < 0.05);
    });

    public void FillOrder(ItemsControl menu)
    {
        Item(menu, "Bring to _front", () => _layer.Lift(2));
        Item(menu, "Bring f_orward", () => _layer.Lift(1)).InputGestureText = "Ctrl+]";
        Item(menu, "Send back_ward", () => _layer.Lift(-1)).InputGestureText = "Ctrl+[";
        Item(menu, "Send to _back", () => _layer.Lift(-2));
    }

    private static MenuItem Item(ItemsControl menu, string name, Action does, bool? on = null)
    {
        var item = new MenuItem { Header = name, IsCheckable = on != null, IsChecked = on == true };
        item.Click += (_, e) => { e.Handled = true; does(); };
        menu.Items.Add(item);
        return item;
    }

    /// <summary>Opens a menu below a button, or where the mouse is. The keyboard goes back to the space after it.</summary>
    public void OpenMenu(UIElement below, Action<ItemsControl> fill, PlacementMode where = PlacementMode.Bottom)
    {
        var menu = new ContextMenu { PlacementTarget = below, Placement = where };
        fill(menu);
        Menu = menu;
        menu.Closed += (_, _) => { if (_layer.IsActive && !_layer.IsKeyboardFocusWithin && _layer.IsVisible) if (_layer.Writing is { } box) box.Focus(); else _layer.Focus(); };
        menu.IsOpen = true;
    }

    internal ContextMenu? Menu { get; private set; }

    // ---- Its buttons ------------------------------------------------------------------------------------------------------

    private T Put<T>(T button, UIElement content, string says, Action does) where T : ButtonBase
    {
        button.SetResourceReference(StyleProperty, "Flat");
        (button.Width, button.MinWidth, button.Height, button.Padding, button.Margin) = (double.NaN, 28, 27, new Thickness(5, 3, 5, 3), new Thickness(0.5));
        button.Content = content;
        button.ToolTip = says;
        AutomationProperties.SetName(button, says);
        button.Click += (_, e) => { e.Handled = true; does(); Show(); };
        _panel.Children.Add(button);
        return button;
    }

    private Button Button(UIElement content, string says, Action does) => Put(new Button(), content, says, does);
    private ToggleButton Toggle(UIElement content, string says, Action does) => Put(new ToggleButton(), content, says, does);

    // Once more on the tool in use puts it down
    private void Tool(SpaceKind kind, string says, UIElement? icon = null) =>
        _tools[kind] = Toggle(icon ?? Icon(kind), says, () => _layer.Tool = _layer.Tool == kind && !_layer.Covers ? null : kind);

    private void Divide()
    {
        var line = new Border();
        line.SetResourceReference(StyleProperty, "Divider");
        _panel.Children.Add(line);
    }

    private static Rectangle Strip() => new() { Height = 3.5, Width = 17, RadiusX = 1.5, RadiusY = 1.5, VerticalAlignment = VerticalAlignment.Bottom, StrokeThickness = 0.6, Stroke = Brushes.Gray, Margin = new Thickness(0, 0, 0, -1) };
    private static TextBlock Glyph(string glyph, double size = 15) => new TextBlock { Text = glyph, FontSize = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }.InIcons();
    private static Path Drawn(string way, double size = 16) => Drawn(Geometry.Parse(way), size);
    private static Path Drawn(Geometry way, double size = 16) => new Path { Data = way, Width = size, Height = size, StrokeThickness = 1.3, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round }.Inked(Shape.StrokeProperty);

    private static Path Icon(SpaceKind kind) => kind switch
    {
        SpaceKind.Line => Drawn("M2,14 L14,2"),
        SpaceKind.Arrow => Drawn("M2,14 L14,2 M7.5,2 L14,2 L14,8.5"),
        SpaceKind.Arrows => Drawn("M1.5,8 L14.5,8 M5,4.5 L1.5,8 L5,11.5 M11,4.5 L14.5,8 L11,11.5"),
        SpaceKind.Oval => Drawn(SpaceArt.Shape(kind, new Rect(1.5, 1.5, 13, 13))),
        SpaceKind.Star => Drawn(SpaceArt.Shape(kind, new Rect(1, 1, 14, 14))),
        _ => Drawn(SpaceArt.Shape(kind, new Rect(1.5, 2.5, 13, 11.5))),
    };

    // Dots that get fainter to the edge
    private static Canvas Blurry()
    {
        var all = new Canvas { Width = 16, Height = 16 };
        for (int y = 0; y < 5; y++)
            for (int x = 0; x < 5; x++)
            {
                double away = Math.Sqrt((x - 2) * (x - 2) + (y - 2) * (y - 2)), size = Math.Max(0.9, 3 - away * 0.75);
                var dot = new Ellipse { Width = size, Height = size, Opacity = Math.Max(0.35, 1 - away * 0.22) }.Inked(Shape.FillProperty);
                Canvas.SetLeft(dot, 1.6 + x * 3.2 - size / 2);
                Canvas.SetTop(dot, 1.6 + y * 3.2 - size / 2);
                all.Children.Add(dot);
            }
        return all;
    }
}

internal static class BarHelp
{
    public static T Inked<T>(this T e, DependencyProperty property) where T : FrameworkElement { e.SetResourceReference(property, "App.Text"); return e; }
    public static TextBlock InIcons(this TextBlock e) { e.SetResourceReference(TextBlock.FontFamilyProperty, "Icons"); return e; }
    /// <summary>Leaves room for the strip of color below it.</summary>
    public static T Up<T>(this T e) where T : FrameworkElement { e.Margin = new Thickness(0, 0, 0, 4); return e; }
}

/// <summary>Windows' own window to pick any color.</summary>
internal static class ColorWindow
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Choice { public int Size; public nint Owner, Instance; public int Result; public nint Custom; public int Flags; public nint Data, Hook, Template; }

    [DllImport("comdlg32.dll", EntryPoint = "ChooseColorW")]
    private static extern int ChooseColor(ref Choice choice);

    private static readonly int[] Mine = [.. Enumerable.Repeat(0xFFFFFF, 16)];

    public static Color? Ask(Window? owner, Color? now)
    {
        const int startsWith = 1, all = 2;
        var custom = GCHandle.Alloc(Mine, GCHandleType.Pinned);
        try
        {
            var c = now ?? Colors.White;
            var choice = new Choice { Size = Marshal.SizeOf<Choice>(), Owner = owner == null ? 0 : new WindowInteropHelper(owner).Handle, Result = c.R | c.G << 8 | c.B << 16, Custom = custom.AddrOfPinnedObject(), Flags = startsWith | all };
            return ChooseColor(ref choice) == 0 ? null : Color.FromRgb((byte)choice.Result, (byte)(choice.Result >> 8), (byte)(choice.Result >> 16));
        }
        finally { custom.Free(); }
    }
}
