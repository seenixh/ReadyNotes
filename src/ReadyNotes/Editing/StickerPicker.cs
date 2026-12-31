using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

/// <summary>The stickers to pick one from, in a box below a button: by topic, or by words that are typed.</summary>
public sealed class StickerPicker
{
    internal const string RecentTopic = "Recently used";
    private const double Cell = 44, Across = 8 * Cell + 18, TopicsWide = 178;
    private const int MostFound = 160;

    private readonly Popup _popup = new() { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom };
    private readonly TextBox _search = new() { Padding = new Thickness(28, 5, 24, 5), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly StackPanel _topics = new();
    private readonly TextBlock _title = new() { FontSize = 12, Margin = new Thickness(5, 0, 0, 4), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly ScrollViewer _scroller = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    private ScrollViewer? _topicScroller;
    private WrapPanel _stickers = new();
    private string? _topic;
    private IInputElement? _before;

    public StickerPicker() => _popup.Closed += (_, _) => { GiveBack(); Closed?.Invoke(); };

    /// <summary>One was clicked.</summary>
    public event Action<Sticker>? Picked;
    public event Action? Closed;
    /// <summary>The names of those that were used last, the latest first.</summary>
    public Func<IEnumerable<string>> Recent { get; set; } = () => [];

    public bool IsOpen { get => _popup.IsOpen; set => _popup.IsOpen = value; }
    internal Popup Popup => _popup;
    internal TextBox Search => _search;
    internal string? Topic => _topic;
    internal string Title => _title.Text;
    internal IEnumerable<ToggleButton> Topics => _topics.Children.OfType<ToggleButton>();
    internal IReadOnlyList<Button> Shown => [.. _stickers.Children.OfType<Button>()];

    public void Open(UIElement at, PlacementMode where = PlacementMode.Bottom)
    {
        _popup.IsOpen = false;
        (_popup.PlacementTarget, _popup.Placement) = (at, where);
        _popup.Child ??= Make();
        _search.Text = "";
        var recent = RecentOnes();
        Topics.First().Visibility = recent.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // Where it was the last time; the first time with those that were used last
        Show(_topic == null || _topic == RecentTopic ? recent.Count > 0 ? RecentTopic : Stickers.Topics[0].Name : _topic);
        _before = Keyboard.FocusedElement;
        _popup.IsOpen = true;
        _search.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => { if (_popup.IsOpen) Keyboard.Focus(_search); });
    }

    // The keyboard goes back to where it was before
    private void GiveBack()
    {
        if (_before is { } before && (Keyboard.FocusedElement == null || _popup.Child?.IsKeyboardFocusWithin == true)) Keyboard.Focus(before);
        _before = null;
    }

    private void Pick(Sticker sticker)
    {
        GiveBack();
        _popup.IsOpen = false;
        Picked?.Invoke(sticker);
    }

    private List<Sticker> RecentOnes() => [.. Recent().Select(Stickers.Of).OfType<Sticker>()];

    // ---- What is in the box -------------------------------------------------------------------------------------------

    private Grid Make()
    {
        AutomationProperties.SetName(_search, "Search the stickers");
        _title.SetResourceReference(TextBlock.ForegroundProperty, "App.Dim");
        var hint = new TextBlock { Text = "Search the stickers: car, happy, bridge...", Margin = new Thickness(30, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        var glass = new TextBlock { Text = "\uE721", FontFamily = (FontFamily)Application.Current.FindResource("Icons"), FontSize = 13, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false };
        foreach (var dim in new[] { hint, glass }) dim.SetResourceReference(TextBlock.ForegroundProperty, "App.Dim");
        var clear = new Button { Style = (Style)Application.Current.FindResource("FlatIcon"), Content = "\uE711", FontSize = 10, Width = 22, MinWidth = 22, Height = 22, Padding = default, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 5, 0), Visibility = Visibility.Collapsed, ToolTip = "Clear (Esc)" };
        AutomationProperties.SetName(clear, "Clear the search");
        clear.Click += (_, _) => { _search.Text = ""; Keyboard.Focus(_search); };
        _search.TextChanged += (_, _) =>
        {
            bool some = _search.Text.Length > 0;
            (hint.Visibility, clear.Visibility) = (some ? Visibility.Collapsed : Visibility.Visible, some ? Visibility.Visible : Visibility.Collapsed);
            if (_topic != null) Fill();
        };

        AddTopic(RecentTopic, "\uE81C", null);
        foreach (var (name, stickers) in Stickers.Topics) AddTopic(name, null, stickers[0]);
        KeyboardNavigation.SetDirectionalNavigation(_topics, KeyboardNavigationMode.Contained);
        KeyboardNavigation.SetTabNavigation(_topics, KeyboardNavigationMode.Once);

        _topicScroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = _topics, Margin = new Thickness(0, 0, 6, 0) };
        var right = new DockPanel();
        DockPanel.SetDock(_title, Dock.Top);
        right.Children.Add(_title);
        right.Children.Add(_scroller);

        var all = new Grid { Width = TopicsWide + Across, Height = Math.Min(436, SystemParameters.WorkArea.Height - 60), ColumnDefinitions = { new() { Width = new GridLength(TopicsWide) }, new() }, RowDefinitions = { new() { Height = GridLength.Auto }, new() } };
        var top = new Grid { Margin = new Thickness(0, 0, 0, 8), Children = { _search, glass, hint, clear } };
        Grid.SetColumnSpan(top, 2);
        Grid.SetRow(_topicScroller, 1);
        Grid.SetRow(right, 1);
        Grid.SetColumn(right, 1);
        all.Children.Add(top);
        all.Children.Add(_topicScroller);
        all.Children.Add(right);
        all.PreviewKeyDown += Key;

        // The shadow is that of an empty box behind: it would be drawn anew with every sticker the mouse goes over
        var style = (Style)Application.Current.FindResource("PopupBox");
        var front = new Border { Style = style, Effect = null, BorderBrush = Brushes.Transparent, Background = Brushes.Transparent, Child = all };
        return new Grid { Children = { new Border { Style = style }, front } };
    }

    private void AddTopic(string name, string? icon, Sticker? first)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(icon != null ? new TextBlock { Text = icon, FontFamily = (FontFamily)Application.Current.FindResource("Icons"), FontSize = 13, Width = 20, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center } : new Image { Source = PictureOf(first!), Width = 20, Height = 18 });
        row.Children.Add(new TextBlock { Text = name, Margin = new Thickness(7, 0, 0, 0), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
        var b = new ToggleButton { Style = (Style)Application.Current.FindResource("Flat"), Content = row, Tag = name, Height = 26, Margin = new Thickness(0, 0, 2, 1), Padding = new Thickness(5, 0, 5, 0), HorizontalContentAlignment = HorizontalAlignment.Left, Focusable = true, FocusVisualStyle = null };
        AutomationProperties.SetName(b, name);
        b.Click += (_, e) => { e.Handled = true; _search.Text = ""; Show(name); };
        _topics.Children.Add(b);
    }

    private static DrawingImage PictureOf(Sticker sticker)
    {
        var picture = new DrawingImage(sticker.Drawing);
        picture.Freeze();
        return picture;
    }

    // ---- What is shown ------------------------------------------------------------------------------------------------

    internal void Show(string topic)
    {
        _topic = topic;
        Fill();
        Topics.First(t => (string)t.Tag == topic).BringIntoView();
    }

    private void Fill()
    {
        bool searched = !string.IsNullOrWhiteSpace(_search.Text);
        IReadOnlyList<Sticker> stickers = searched ? Stickers.Find(_search.Text) : _topic == RecentTopic ? RecentOnes() : Stickers.Topics.First(t => t.Name == _topic).Stickers;
        foreach (var t in Topics) t.IsChecked = !searched && (string)t.Tag == _topic;
        _title.Text = !searched ? _topic : stickers.Count switch
        {
            0 => "No sticker is called that. Try another word.",
            1 => "1 sticker",
            > MostFound => $"The first {MostFound} of {stickers.Count:N0} stickers",
            var many => $"{many} stickers",
        };
        _stickers = new WrapPanel { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 14, 0) };
        KeyboardNavigation.SetDirectionalNavigation(_stickers, KeyboardNavigationMode.Contained);
        KeyboardNavigation.SetTabNavigation(_stickers, KeyboardNavigationMode.Once);
        var style = (Style)Application.Current.FindResource("Flat");
        foreach (var sticker in stickers.Take(MostFound))
        {
            // Words are as wide as they are, everything else is one next to the other
            var b = new Button { Style = style, Content = new Image { Source = PictureOf(sticker), Height = sticker.HasWords ? Math.Min(35, 24 * sticker.Size.Height / 58) : 36 }, ToolTip = sticker.Says, Tag = sticker, Padding = new Thickness(3, sticker.HasWords ? 2 : 3, 3, sticker.HasWords ? 2 : 3), Margin = default, Height = sticker.HasWords ? 42 : Cell, MinWidth = Cell, Focusable = true, FocusVisualStyle = null };
            if (!sticker.HasWords) b.Width = Cell;
            AutomationProperties.SetName(b, sticker.Says);
            b.Click += (_, e) => { e.Handled = true; Pick(sticker); };
            _stickers.Children.Add(b);
        }
        _scroller.Content = _stickers;
        _scroller.ScrollToTop();
    }

    // ---- The keyboard -------------------------------------------------------------------------------------------------

    private void Key(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case System.Windows.Input.Key.Escape:
                if (_search.Text.Length > 0) { _search.Text = ""; Keyboard.Focus(_search); }
                else _popup.IsOpen = false;
                break;
            case System.Windows.Input.Key.Enter when e.OriginalSource == _search:
                if (Shown is [var first, ..]) Pick((Sticker)first.Tag);
                break;
            case System.Windows.Input.Key.Down when e.OriginalSource == _search:
                if (Shown is [var one, ..]) Keyboard.Focus(one);
                break;
            case System.Windows.Input.Key.Up when e.OriginalSource is Button { Tag: Sticker } b && b.TranslatePoint(default, _stickers).Y < 1:
                Keyboard.Focus(_search);
                break;
            default: return;
        }
        e.Handled = true;
    }
}
