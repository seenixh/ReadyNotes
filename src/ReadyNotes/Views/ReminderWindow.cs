using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using ReadyNotes.Core;
using ReadyNotes.Services;

namespace ReadyNotes.Views;

/// <summary>The message of a reminder, at the lower right of the screen and in front of everything. It stays until it is answered.</summary>
public sealed class ReminderWindow : Window
{
    private readonly Desk _desk;
    private readonly StackPanel _cards = new();
    private List<Reminding> _shown = [];

    internal ReminderWindow(Desk desk)
    {
        _desk = desk;
        (WindowStyle, AllowsTransparency, Background, ResizeMode) = (WindowStyle.None, true, Brushes.Transparent, ResizeMode.NoResize);
        (Topmost, ShowActivated, UseLayoutRounding, FontSize) = (true, false, true, 13); // it doesn't take the keyboard from what is being typed elsewhere
        (Width, SizeToContent, WindowStartupLocation) = (400, SizeToContent.Height, WindowStartupLocation.Manual);
        Title = "Reminder - Ready Notes";
        Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/ReadyNotes;component/Assets/app.ico"));
        SetResourceReference(ForegroundProperty, "App.Text");
        var head = new DockPanel { Margin = new Thickness(16, 12, 12, 2) };
        head.Children.Add(new Image { Source = Icon, Width = 16, Height = 16, Margin = new Thickness(0, 1, 8, 0) });
        head.Children.Add(new TextBlock { Text = "Reminder", FontWeight = FontWeights.SemiBold });
        var all = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        all.Children.Add(head);
        all.Children.Add(new ScrollViewer { Content = _cards, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Math.Max(200, SystemParameters.WorkArea.Height - 120), Focusable = false });
        var paper = new Border { Margin = new Thickness(14), CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.35, Direction = 270 } };
        paper.SetResourceReference(Border.BackgroundProperty, "App.Back");
        paper.SetResourceReference(Border.BorderBrushProperty, "App.Line");
        var inside = new Border { Margin = new Thickness(14), Child = all, Padding = new Thickness(0, 0, 0, 4) }; // beside the shadow, not in it: words in an effect are blurred
        Content = new Grid { Children = { paper, inside } };
        if (_desk.AnyPlace) (Left, Top) = (-30000, -30000);
        SizeChanged += (_, _) => { var area = SystemParameters.WorkArea; if (!_desk.AnyPlace) (Left, Top) = (area.Right - ActualWidth, area.Bottom - ActualHeight); };
    }

    /// <summary>What it says now.</summary>
    public IReadOnlyList<Reminding> Shown => _shown;

    internal void Show(List<Reminding> due, DateTime now)
    {
        if (!due.SequenceEqual(_shown))
        {
            _shown = due;
            _cards.Children.Clear();
            foreach (var one in due) _cards.Children.Add(Card(one, now));
        }
        if (!IsVisible) Show();
    }

    private FrameworkElement Card(Reminding one, DateTime now)
    {
        var card = new StackPanel { Margin = new Thickness(16, 6, 16, 10) };
        var at = one.Reminder.Due.ToLocalTime();
        TextBlock Line(string text, string color, double size, FontWeight weight, double most, double below)
        {
            var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = size, FontWeight = weight, MaxHeight = most, Margin = new Thickness(0, 0, 0, below) };
            t.SetResourceReference(TextBlock.ForegroundProperty, color);
            card.Children.Add(t);
            return t;
        }
        Line(one.Title, "App.Text", 15, FontWeights.SemiBold, 42, 1);
        Line(Times.Say(at, now) + (now - at > TimeSpan.FromMinutes(5) ? " (it's past that)" : ""), "App.Dim", 12, FontWeights.Normal, 20, 5);
        if (one.Text.Length > 0) Line(one.Text.Length > 600 ? one.Text[..600] : one.Text, "App.Text", 13, FontWeights.Normal, 92, 4);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        Button Add(string text, Action<Button> click)
        {
            var b = new Button { Content = text, MinWidth = 76, Padding = new Thickness(10, 4, 10, 5), Margin = new Thickness(8, 0, 0, 0) };
            AutomationProperties.SetName(b, $"{text}: {one.Title}");
            b.Click += (_, _) => click(b);
            buttons.Children.Add(b);
            return b;
        }
        Add(one.Note == null ? "Unlock..." : "Open the note", _ => _desk.Open(one));
        Add("Later", b => LaterMenu(one, b).IsOpen = true);
        Add("Done", _ => _desk.Done(one));
        card.Children.Add(buttons);
        return card;
    }

    internal ContextMenu LaterMenu(Reminding one, UIElement below)
    {
        var menu = new ContextMenu { PlacementTarget = below, Placement = PlacementMode.Top };
        var now = _desk.Now();
        menu.Add("In 10 minutes", () => _desk.Later(one, _desk.Now().AddMinutes(10)));
        menu.Add("In 1 hour", () => _desk.Later(one, _desk.Now().AddHours(1)));
        menu.Add("In 3 hours", () => _desk.Later(one, _desk.Now().AddHours(3)));
        menu.Add("Tomorrow at " + now.Date.AddHours(9).ToString("t"), () => _desk.Later(one, now.Date.AddDays(1).AddHours(9)));
        menu.Line();
        menu.Add("Another time...", () => { if (_desk.AskWhen(this, one.Title, null) is (true, { } due)) _desk.Later(one, due); });
        return menu;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key != Key.System || e.SystemKey != Key.F4) return;
        // Closed without an answer: again in a while
        e.Handled = true;
        foreach (var one in _shown.ToList()) _desk.Later(one, _desk.Now().AddMinutes(10));
    }
}

/// <summary>Hour and minute, as this PC writes them.</summary>
public sealed class TimePick : StackPanel
{
    private readonly ComboBox _hour = new() { Width = 92 }, _minute = new() { Width = 76, Margin = new Thickness(8, 0, 0, 0) };

    public event Action? Changed;

    public TimePick(int minutes)
    {
        Orientation = Orientation.Horizontal;
        _hour.ItemsSource = Enumerable.Range(0, 24).Select(h => DateTime.Today.AddHours(h).ToString(Times.Is24 ? "HH" : "h tt")).ToList();
        _minute.ItemsSource = Enumerable.Range(0, 60).Select(m => m.ToString("00")).ToList();
        Minutes = minutes;
        AutomationProperties.SetName(_hour, "Hour");
        AutomationProperties.SetName(_minute, "Minute");
        _hour.SelectionChanged += (_, _) => Changed?.Invoke();
        _minute.SelectionChanged += (_, _) => Changed?.Invoke();
        Children.Add(_hour);
        Children.Add(_minute);
    }

    /// <summary>Minutes after midnight.</summary>
    public int Minutes { get => _hour.SelectedIndex * 60 + _minute.SelectedIndex; set => (_hour.SelectedIndex, _minute.SelectedIndex) = (value / 60, value % 60); }
}

/// <summary>Asks when there should be a reminder.</summary>
public sealed class RemindWindow : SmallWindow
{
    private readonly DatePicker _day = new() { Width = 180, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TimePick _time;
    private readonly TextBlock _problem = Words("That time has passed. Pick a later one.");

    /// <summary>When, or null to have none any more.</summary>
    public DateTime? Due { get; private set; }

    public RemindWindow(string about, DateTime? now) : base("Reminder", 470)
    {
        var text = Words($"When should a message remind you of \"{(about.Length > 90 ? about[..90] + "…" : about)}\"?");
        Body.Children.Add(text);
        var soon = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        foreach (var (name, at) in Soon(DateTime.Now))
        {
            var b = new Button { Content = name, Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(10, 4, 10, 5), ToolTip = Times.Say(at, DateTime.Now) };
            b.Click += (_, _) => { Due = at; DialogResult = true; };
            soon.Children.Add(b);
        }
        Body.Children.Add(soon);
        var start = now ?? NextHalfHour(DateTime.Now);
        _day.SelectedDate = start.Date;
        _day.DisplayDateStart = DateTime.Today;
        _time = new TimePick((int)start.TimeOfDay.TotalMinutes);
        Body.Children.Add(Row("Day", _day, 60));
        Body.Children.Add(Row("Time", _time, 60));
        _problem.Visibility = Visibility.Collapsed;
        _problem.SetResourceReference(TextBlock.ForegroundProperty, "App.Bad");
        Body.Children.Add(_problem);
        Body.Children.Add(Words("It also comes when the app is closed. If the PC is off at that time, it comes when the PC is on again.", dim: true, top: 2));
        if (now != null) AddButton("No reminder", () => { Due = null; DialogResult = true; });
        OkCancel("Remind me", () =>
        {
            if (_day.SelectedDate is not { } day) { _day.Focus(); return false; }
            Due = day.Date.AddMinutes(_time.Minutes);
            _problem.Visibility = Due <= DateTime.Now ? Visibility.Visible : Visibility.Collapsed;
            return Due > DateTime.Now;
        });
    }

    internal static DateTime NextHalfHour(DateTime now) => now.Date.AddMinutes(Math.Ceiling((now.TimeOfDay.TotalMinutes + 15) / 30) * 30);

    /// <summary>The times that are one click away.</summary>
    internal static List<(string Name, DateTime At)> Soon(DateTime now)
    {
        var list = new List<(string, DateTime)> { ("In 1 hour", now.AddHours(1)) };
        if (now.Hour < 17) list.Add(("This evening", now.Date.AddHours(18)));
        list.Add(("Tomorrow morning", now.Date.AddDays(1).AddHours(9)));
        var monday = now.Date.AddDays((8 - (int)now.DayOfWeek - 1) % 7 + 1);
        if (now.DayOfWeek != DayOfWeek.Sunday) list.Add(("Monday morning", monday.AddHours(9)));
        return list;
    }
}

/// <summary>All reminders there are, the next one first.</summary>
public sealed class RemindersWindow : SmallWindow
{
    private readonly Workspace _work;
    private readonly Desk _desk;
    private readonly ListBox _list = new() { Height = 260 };
    private readonly TextBlock _none = Words("There are no reminders. Set one with the bell above a note, or in the menu of a post-it.", dim: true);
    private readonly Button _open, _change, _remove;

    public RemindersWindow(Workspace work, Desk desk) : base("Reminders", 540)
    {
        (_work, _desk) = (work, desk);
        AutomationProperties.SetName(_list, "Reminders");
        _list.SetResourceReference(BackgroundProperty, "App.Back");
        _list.SetResourceReference(ForegroundProperty, "App.Text");
        Body.Children.Add(_none);
        Body.Children.Add(_list);
        _open = AddButton("Open the note", Open);
        _change = AddButton("Change...", () => { if (Picked is { Note: { } n } one) _desk.Remind(this, n, one.Reminder.Sticky, SayWhat(one)); });
        _remove = AddButton("Remove", () => { if (Picked is { } one) _work.Remind(one.Reminder.NoteId, one.Reminder.Sticky, null); });
        AddButton("Close", Close, cancel: true);
        _list.SelectionChanged += (_, _) => Follow();
        _list.MouseDoubleClick += (_, e) => { if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(_list, d) is ListBoxItem) Open(); };
        _list.KeyDown += (_, e) => { if (e.Key == Key.Delete && Picked is { } one) { _work.Remind(one.Reminder.NoteId, one.Reminder.Sticky, null); e.Handled = true; } };
        _work.RemindersChanged += Fill;
        Closed += (_, _) => _work.RemindersChanged -= Fill;
        Fill();
    }

    private Reminding? Picked => (_list.SelectedItem as ListBoxItem)?.Tag as Reminding;
    /// <summary>What is in the list.</summary>
    public IReadOnlyList<Reminding> Listed => _list.Items.OfType<ListBoxItem>().Select(i => (Reminding)i.Tag).ToList();

    // Of a post-it, its first line
    private static string SayWhat(Reminding one) => one.Reminder.Sticky.Length > 0 && one.Note != null && one.Text.Split('\n')[0].Trim() is { Length: > 0 } line ? line : one.Title;

    private void Open()
    {
        if (Picked is not { Note: { } n } one) return;
        Close();
        _desk.ShowNote(n, one.Reminder.Sticky);
    }

    private void Fill()
    {
        int at = _list.SelectedIndex;
        var all = _work.Due(DateTime.MaxValue); // may drop some, which comes back here
        _list.Items.Clear();
        foreach (var one in all)
        {
            var time = new TextBlock { Text = Times.Say(one.Reminder.Due.ToLocalTime(), DateTime.Now), Width = 170, TextTrimming = TextTrimming.CharacterEllipsis };
            time.SetResourceReference(TextBlock.ForegroundProperty, one.Reminder.Due <= DateTime.UtcNow ? "App.Bad" : "App.Dim");
            var row = new DockPanel();
            row.Children.Add(time);
            row.Children.Add(new TextBlock { Text = SayWhat(one) is var what && what != one.Title ? $"{what} ({one.Title})" : what, TextTrimming = TextTrimming.CharacterEllipsis });
            var item = new ListBoxItem { Content = row, Tag = one, Padding = new Thickness(8, 4, 8, 4), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(item, $"{time.Text}: {one.Title}");
            _list.Items.Add(item);
        }
        _list.SelectedIndex = Math.Min(Math.Max(0, at), _list.Items.Count - 1);
        _none.Visibility = _list.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        _list.Visibility = _list.Items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        Follow();
    }

    private void Follow()
    {
        _open.IsEnabled = _change.IsEnabled = Picked?.Note != null;
        _remove.IsEnabled = Picked != null;
    }
}
