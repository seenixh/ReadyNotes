using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using ReadyNotes.Core;
using ReadyNotes.Services;

namespace ReadyNotes.Views;

/// <summary>
/// The app's settings on one page of cards, with a search box and the sections to go to beside it. Everything counts at once.
/// </summary>
public sealed partial class SettingsWindow : SmallWindow
{
    private const double LabelWidth = 190;

    /// <summary>Something the search can find: a setting, or a section by its title.</summary>
    private sealed record Findable(string Label, string About, string Section, FrameworkElement Target, bool IsSection);

    private readonly Workspace _work;
    private readonly AppSettings _s;
    private readonly MainWindow _main;
    private readonly StackPanel _cards = new() { MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ScrollViewer _scroller = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 14, 0) };
    private readonly ListBox _index = new() { Style = (Style)Application.Current.FindResource("NavList") };
    private readonly TextBox _search = new() { Height = 32, Padding = new Thickness(30, 0, 28, 0), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock _hint, _none, _next = Words("", dim: true), _formatNow = Words("", dim: true);
    private readonly Button _clear;
    private readonly List<Findable> _all = [];
    private readonly List<(string Title, FrameworkElement Card)> _sections = [];
    private ComboBox _font = null!, _size = null!;
    private StackPanel _card = null!;
    private FrameworkElement? _goal;
    private double _goalOffset;
    private bool _filling = true, _syncing;

    public event Action? Changed;
    public event Action? BackupNow;
    /// <summary>Whether when backups are made was changed.</summary>
    public bool BackupChanged { get; private set; }

    /// <param name="section">The title of the card to go to at once.</param>
    public SettingsWindow(Workspace work, string? section, MainWindow main) : base("Settings", 940)
    {
        (_work, _s, _main) = (work, work.Settings, main);
        SizeToContent = SizeToContent.Manual;
        (Height, MinHeight, MinWidth, ResizeMode) = (680, 420, 660, ResizeMode.CanResize);

        LookCard();
        FormatCard();
        PagesCard();
        TabsCard();
        WritingCard();
        PasswordsCard();
        BackupCard();
        UpdatesCard();
        LogsCard();
        AboutCard();

        // Beside the cards: a search box, and the sections (or the settings the search found) to go to
        _hint = new TextBlock { Text = "Find a setting", Margin = new Thickness(31, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        _hint.SetResourceReference(TextBlock.ForegroundProperty, "App.Dim");
        var glass = new TextBlock { Text = "\uE721", FontFamily = (FontFamily)Application.Current.FindResource("Icons"), FontSize = 13, Margin = new Thickness(10, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false };
        glass.SetResourceReference(TextBlock.ForegroundProperty, "App.Dim");
        _clear = new Button { Content = "\uE711", Style = (Style)Application.Current.FindResource("FlatIcon"), FontSize = 10, Width = 24, MinWidth = 24, Height = 24, Padding = new Thickness(0), Margin = new Thickness(0, 0, 4, 0), HorizontalAlignment = HorizontalAlignment.Right, Visibility = Visibility.Collapsed, ToolTip = "Clear the search (Esc)" };
        System.Windows.Automation.AutomationProperties.SetName(_clear, "Clear the search");
        System.Windows.Automation.AutomationProperties.SetName(_search, "Find a setting");
        System.Windows.Automation.AutomationProperties.SetName(_index, "Settings sections");
        _search.ToolTip = "Type a word or two to find a setting (Ctrl+F). Enter goes to the first one found, the arrow keys go through them, and Esc clears the search.";
        var searchBox = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        foreach (var e in new UIElement[] { _search, glass, _hint, _clear }) searchBox.Children.Add(e);
        _none = Words("No setting has those words. Try fewer words, or others.", dim: true);
        (_none.Margin, _none.Visibility) = (new Thickness(10, 2, 0, 0), Visibility.Collapsed);

        var left = new DockPanel { Width = 196, Margin = new Thickness(0, 0, 20, 0) };
        foreach (var e in new UIElement[] { searchBox, _none }) { DockPanel.SetDock(e, Dock.Top); left.Children.Add(e); }
        left.Children.Add(_index);
        _scroller.Content = _cards;
        var title = new TextBlock { Text = "Settings", FontSize = 26, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 14) };
        var page = new DockPanel();
        DockPanel.SetDock(title, Dock.Top);
        DockPanel.SetDock(left, Dock.Left);
        foreach (var e in new UIElement[] { title, left, _scroller }) page.Children.Add(e);
        Lay(page);
        AddButton("Close", Close, cancel: true);

        _search.TextChanged += (_, _) => ShowIndex();
        _search.PreviewKeyDown += SearchKey;
        _clear.Click += (_, _) => { _search.Clear(); _search.Focus(); };
        _index.SelectionChanged += (_, _) => { if (!_syncing && _index.SelectedItem is ListBoxItem { Tag: Findable f }) GoTo(f); };
        _index.PreviewMouseLeftButtonUp += (_, e) =>
        {
            // The one that is chosen already, to go back to it
            for (var at = e.OriginalSource as DependencyObject; at != null; at = at is Visual ? VisualTreeHelper.GetParent(at) : null) if (at is ListBoxItem { Tag: Findable f }) { GoTo(f); break; }
        };
        _index.PreviewKeyDown += (_, e) => { if (e.Key == Key.Up && _index.SelectedIndex <= 0 && Searching) { _search.Focus(); e.Handled = true; } };
        _scroller.ScrollChanged += (_, _) => Follow();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { _search.Focus(); _search.SelectAll(); e.Handled = true; } };
        ShowIndex();
        _filling = false;
        Loaded += (_, _) =>
        {
            Follow();
            if (section != null && _all.FirstOrDefault(f => f.IsSection && f.Label == section) is { } to) GoTo(to, light: false);
            else _search.Focus();
        };
    }

    // ---- The list beside the cards ------------------------------------------------------------------------------------

    private bool Searching => _search.Text.Trim().Length > 0;

    /// <summary>What the list shows now: sections, or what the search found.</summary>
    public IReadOnlyList<string> Listed => _index.Items.OfType<ListBoxItem>().Select(i => ((Findable)i.Tag).Label).ToList();
    public TextBox SearchBox => _search;
    public string? Current => (_index.SelectedItem as ListBoxItem)?.Tag is Findable f ? f.Label : null;

    private void ShowIndex()
    {
        bool typed = _search.Text.Length > 0;
        _hint.Visibility = typed ? Visibility.Collapsed : Visibility.Visible;
        _clear.Visibility = typed ? Visibility.Visible : Visibility.Collapsed;
        _syncing = true;
        _index.Items.Clear();
        foreach (var f in Searching ? Find(_search.Text) : _all.Where(f => f.IsSection))
        {
            var words = new StackPanel();
            words.Children.Add(new TextBlock { Text = f.Label, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 40 });
            if (Searching && !f.IsSection)
            {
                var hint = new TextBlock { Text = f.Section, FontSize = 12, Margin = new Thickness(0, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
                hint.SetResourceReference(TextBlock.ForegroundProperty, "App.Dim");
                words.Children.Add(hint);
            }
            var item = new ListBoxItem { Content = words, Tag = f, Style = (Style)Application.Current.FindResource("NavItem"), ToolTip = f.About.Length > 0 && Searching ? f.About : null };
            if (Searching) item.Padding = new Thickness(10, 6, 10, 6);
            System.Windows.Automation.AutomationProperties.SetName(item, f.Label);
            _index.Items.Add(item);
        }
        _syncing = false;
        _none.Visibility = Searching && _index.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Follow();
    }

    /// <summary>The settings that have all these words, in their name first.</summary>
    private IEnumerable<Findable> Find(string text)
    {
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        bool Has(string where, string word) => where.Contains(word, StringComparison.CurrentCultureIgnoreCase);
        return _all.Where(f => words.All(w => Has(f.Label, w) || Has(f.About, w) || Has(f.Section, w))).OrderByDescending(f => words.Count(w => Has(f.Label, w))).ThenBy(f => f.IsSection);
    }

    private void SearchKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Searching && _index.Items.Count > 0) { _index.SelectedIndex = -1; _index.SelectedIndex = 0; e.Handled = true; }
        else if (e.Key == Key.Down && _index.Items.Count > 0)
        {
            if (Searching || _index.SelectedIndex < 0) _index.SelectedIndex = 0;
            (_index.SelectedItem as ListBoxItem)?.Focus();
            e.Handled = true;
        }
    }

    protected override bool Escaped()
    {
        if (_search.Text.Length == 0) return false;
        _search.Clear();
        _search.Focus();
        return true;
    }

    private double TopOf(FrameworkElement e) => e.TranslatePoint(new Point(0, 0), _cards).Y;

    // Goes to a card, or to a setting that was found, which lights up for a moment
    private void GoTo(Findable f, bool light = true)
    {
        _scroller.UpdateLayout();
        _goal = f.IsSection ? f.Target : _sections.First(s => s.Title == f.Section).Card;
        _goalOffset = Math.Clamp(TopOf(f.Target) - (f.IsSection ? 0 : 60), 0, _scroller.ScrollableHeight);
        _scroller.ScrollToVerticalOffset(_goalOffset);
        Follow();
        if (light && !f.IsSection && f.Target is Border row)
        {
            var color = (Application.Current.TryFindResource("App.Accent") as SolidColorBrush)?.Color ?? Colors.Orange;
            var brush = new SolidColorBrush(Color.FromArgb(0x55, color.R, color.G, color.B));
            row.Background = brush;
            brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(0, color.R, color.G, color.B), TimeSpan.FromSeconds(1.6)) { BeginTime = TimeSpan.FromSeconds(0.5) });
        }
    }

    // The list shows which card is at the top
    private void Follow()
    {
        if (Searching || _index.Items.Count != _sections.Count || !_scroller.IsLoaded) return;
        double offset = _scroller.VerticalOffset;
        if (_goal != null && Math.Abs(offset - _goalOffset) > 1) _goal = null;
        int at = _goal != null ? _sections.FindIndex(s => s.Card == _goal) : _scroller.ScrollableHeight > 0 && offset >= _scroller.ScrollableHeight - 1 ? _sections.Count - 1 : Math.Max(0, _sections.FindLastIndex(s => TopOf(s.Card) <= offset + 40));
        _syncing = true;
        _index.SelectedIndex = at;
        _syncing = false;
    }

    // ---- The cards ----------------------------------------------------------------------------------------------------

    private void Card(string title, string about = "")
    {
        _card = new StackPanel();
        var head = new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };
        _card.Children.Add(head);
        var card = new Border { Child = _card, Style = (Style)Application.Current.FindResource("Card") };
        _cards.Children.Add(card);
        _sections.Add((title, card));
        _all.Add(new Findable(title, about, title, card, true));
    }

    // One setting: it can be found, and has a border that lights up then
    private Border Setting(string label, FrameworkElement control, string about = "", double bottom = 8)
    {
        var line = new Border { Child = control, CornerRadius = new CornerRadius(6), Margin = new Thickness(-6, 0, -6, bottom - 4), Padding = new Thickness(6, 2, 6, 2) };
        _card.Children.Add(line);
        _all.Add(new Findable(label, about, _sections[^1].Title, line, false));
        return line;
    }

    private T Labeled<T>(string label, T control, string about = "", double width = 200) where T : FrameworkElement
    {
        var row = new DockPanel();
        row.Children.Add(new Label { Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap }, Width = LabelWidth, Padding = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Target = control });
        System.Windows.Automation.AutomationProperties.SetName(control, label);
        if (width > 0) (control.Width, control.HorizontalAlignment) = (width, HorizontalAlignment.Left);
        row.Children.Add(control);
        Setting(label, row, about);
        return control;
    }

    private void Caption(string text, double left = 0) => Caption(Words(text, dim: true), left);
    private void Caption(TextBlock t, double left = 0) { t.Margin = new Thickness(left, 0, 0, 8); _card.Children.Add(t); }

    private WrapPanel ButtonRow(params (string Text, string Tip, Action Click)[] buttons)
    {
        var row = new WrapPanel();
        foreach (var (text, tip, click) in buttons)
        {
            var b = new Button { Content = text, ToolTip = tip.Length > 0 ? tip : null, Margin = new Thickness(0, 0, 8, 0) };
            b.Click += (_, _) => click();
            row.Children.Add(b);
        }
        Setting(string.Join(", ", buttons.Select(b => b.Text.TrimEnd('.'))), row, string.Join(" ", buttons.Select(b => b.Tip)));
        return row;
    }

    private void Set(Action change)
    {
        if (_filling) return;
        change();
        Changed?.Invoke();
    }

    private CheckBox Check(string text, bool on, Action<bool> set, string about = "")
    {
        var c = new CheckBox { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, IsChecked = on };
        c.Click += (_, _) => Set(() => set(c.IsChecked == true));
        Setting(text, c, about, 4);
        return c;
    }

    private ComboBox Pick(string label, IEnumerable<string> items, int now, Action<int> set, string about = "", double width = 200)
    {
        var b = new ComboBox { ItemsSource = items.ToList(), SelectedIndex = now };
        b.SelectionChanged += (_, _) => { if (b.SelectedIndex >= 0) Set(() => set(b.SelectedIndex)); };
        return Labeled(label, b, about, width);
    }

    private void LookCard()
    {
        Card("Look", "colors dark light window");
        Pick("Theme", ["Like Windows", "Light", "Dark", "Old letters", "Parchment", "Aged parchment", "Papyrus", "Candlelight", "Sealing wax", "Quill and ink"], (int)_s.Theme, i => _s.Theme = (AppTheme)i, "colors dark light");
        Check("Keep the app on top of other windows", _s.OnTop, on => _s.OnTop = on, "always in front pin");
        Check("Show the toolbar", _s.ShowToolbar, on => _s.ShowToolbar = on, "buttons");
        Check("Show the list of notes", _s.ShowList, on => _s.ShowList = on, "sidebar");
        Check("Show the headings beside the note", _s.ShowHeadings, on => _s.ShowHeadings = on, "outline table of contents");
        Check("Bring back desktop post-its when I sign in to Windows", _s.DeskWithWindows, on => _s.DeskWithWindows = on, "start startup sticky notes reminders");
        Check("List recent notes in the menu of the taskbar icon", _s.RecentInTaskbar, on => _s.RecentInTaskbar = on, "jump list recently opened pin right-click");
        Caption("Right-click the app's icon in the taskbar to open one. The pin beside a note keeps it there. Notes in a binder with a password are never listed. If nothing shows, jump lists are switched off in Windows: Settings > Personalization > Start.", 24);
        Pick("Binders in the sidebar", ["All in one list", "Tabs", "Drop-down menu", "Icons beside the notes"], (int)_s.BinderView, i => _s.BinderView = (BinderView)i, "list view tabbed dropdown column");
    }

    private static readonly double[] Sizes = [8, 9, 10, 11, 12, 13, 14, 16, 18, 20, 24];

    private void FormatCard()
    {
        Card("Format of the notes", "defaults");
        var fonts = MainWindow.FontNames();
        _font = Pick("Font", fonts, -1, i => _work.SetFont(fonts[i], _s.FontSize), "typeface letters text", 240);
        var sizes = Sizes.Contains(_s.FontSize) ? Sizes : [.. Sizes.Append(_s.FontSize).Order()];
        _size = Pick("Text size", sizes.Select(s => s.ToString(CultureInfo.CurrentCulture)), -1, i => _work.SetFont(_s.Font, sizes[i]), "font size larger smaller letters", 100);
        ShowFormat();
        Caption(_formatNow, LabelWidth);
        ButtonRow(("Set defaults...", "Give all notes the font, style, size, color and margins of the note you see, or go back to settings from before", () => { _main.SetDefaults(this); ShowFormat(); }));
    }

    private void ShowFormat()
    {
        bool filling = _filling;
        _filling = true;
        _font.SelectedItem = ((List<string>)_font.ItemsSource).FirstOrDefault(f => f.Equals(_s.Font, StringComparison.OrdinalIgnoreCase));
        _size.SelectedItem = _s.FontSize.ToString(CultureInfo.CurrentCulture);
        _filling = filling;
        _formatNow.Text = _work.HasOwnFormat(_work.Binder) ? $"The binder \"{_work.Binder.Name}\" has defaults of its own, so these two count in the other binders. Set defaults changes them too." : "For text that has no font or size of its own.";
    }

    private void PagesCard()
    {
        Card("Pages", "paper print");
        Check("Show page breaks while writing", _s.ShowPages, on => _s.ShowPages = on, "paper sheet print width");
        Caption("The text is then as wide as on paper, with a line where each page ends.");
        ButtonRow(("Margins, header and footer...", "The pages of the note you see: margins, paper, header and footer", () => { _main.SetUpPages(owner: this); Changed?.Invoke(); }));
    }

    private void TabsCard()
    {
        Card("Tabs");
        Pick("Tabs in each row", new[] { "As many as fit" }.Concat(Enumerable.Range(1, 20).Select(n => n.ToString())), _s.TabsPerRow, i => _s.TabsPerRow = i, "stack rows", 160);
        Pick("Rows before they scroll", Enumerable.Range(1, 12).Select(n => n.ToString()), _s.TabRowsShown - 1, i => _s.TabRowsShown = i + 1, "stack shown", 100);
        Check("Show the tab bar", _s.ShowTabs, on => _s.ShowTabs = on, "hide");
    }

    private void WritingCard()
    {
        Card("Writing", "editor");
        Check("Check spelling", _s.SpellCheck, on => _s.SpellCheck = on, "words dictionary");
        Check("Wrap long lines", _s.WordWrap, on => _s.WordWrap = on, "word wrap");
        Check("Number the rows", _s.LineNumbers, on => _s.LineNumbers = on, "line numbers numbering lines hide disable");
        Check("Red dots beside the numbers, to mark rows with", _s.LineDots, on => _s.LineDots = on, "marks marked line hide disable");
        Check("Format as I type: \"# \" starts a heading, \"- \" a bullet, \"[] \" a checkbox", _s.FormatAsTyped, on => _s.FormatAsTyped = on, "markdown automatic");
        Check("In a picture space, move annotations with their picture", _s.PiecesGoAlong, on => _s.PiecesGoAlong = on, "image photo shapes arrows blur attach");
        ButtonRow(("My words...", "The words you added to the spell checker", () => new WordsWindow(_work.Words) { Owner = this }.ShowDialog()));
    }

    private static readonly int[] LockTimes = [0, 1, 5, 15, 30, 60];

    private void PasswordsCard()
    {
        Card("Passwords", "binder lock private secret safe");
        int[] times = LockTimes.Contains(_s.LockAfter) ? LockTimes : [.. LockTimes.Append(_s.LockAfter).Order()];
        Pick("Lock binders again", times.Select(t => t == 0 ? "Only when the app is closed" : $"After {t} {(t == 1 ? "minute" : "minutes")} without use"), Array.IndexOf(times, _s.LockAfter), i => _s.LockAfter = times[i], "password time automatic", 240);
        Caption("This is for binders with a password. They are also locked when you close the app. To give a binder a password, right-click its name in the sidebar and pick \"Set a password\". Nobody can reset it: without it, the notes in that binder can't be read any more.");
    }

    private void BackupCard()
    {
        Card("Backup", "copy safe restore");
        Caption("Notes are saved in the app as you type. A backup is a copy somewhere else, for when something happens to this PC. A folder on another drive, or one that syncs to the cloud, is best.");

        var parts = new List<UIElement>();
        void Follow() { foreach (var p in parts) { p.IsEnabled = _s.AutoBackup; p.Opacity = _s.AutoBackup ? 1 : 0.5; } ShowNext(); }
        void Planned(Action change) => Set(() => { change(); _s.BackupSince = DateTime.Now; BackupChanged = true; ShowNext(); });

        var auto = new CheckBox { Content = "Back up automatically", IsChecked = _s.AutoBackup };
        auto.Click += (_, _) => { Planned(() => _s.AutoBackup = auto.IsChecked == true); Follow(); };
        Setting("Back up automatically", auto, "schedule");

        var time = new TimePick(_s.BackupMinute);
        time.Changed += () => Planned(() => _s.BackupMinute = time.Minutes);
        parts.Add(Labeled("Time", time, "hour minute when", 0));

        var days = new WrapPanel();
        var names = CultureInfo.CurrentCulture.DateTimeFormat;
        for (int i = 0; i < 7; i++)
        {
            int day = ((int)names.FirstDayOfWeek + i) % 7;
            var b = new ToggleButton { Content = names.AbbreviatedDayNames[day], Style = (Style)Application.Current.FindResource("Flat"), IsChecked = BackupSchedule.Has(_s.BackupDays, (DayOfWeek)day), MinWidth = 42, Focusable = true };
            b.SetResourceReference(BackgroundProperty, "App.Hover");
            b.Click += (_, _) => Planned(() => _s.BackupDays = b.IsChecked == true ? _s.BackupDays | 1 << day : _s.BackupDays & ~(1 << day));
            days.Children.Add(b);
        }
        parts.Add(Labeled("Days", days, "week when", 0));
        Caption(_next, LabelWidth);
        parts.Add(_next);

        var folder = new DockPanel();
        var path = new TextBox { Text = _s.BackupFolderOrUsual, IsReadOnly = true };
        var choose = new Button { Content = "Change...", Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(choose, Dock.Right);
        choose.Click += (_, _) =>
        {
            var d = new OpenFolderDialog { Title = "Where to keep the backups", InitialDirectory = Directory.Exists(_s.BackupFolderOrUsual) ? _s.BackupFolderOrUsual : "" };
            if (d.ShowDialog(this) == true) Set(() => path.Text = _s.BackupFolder = d.FolderName);
        };
        folder.Children.Add(choose);
        folder.Children.Add(path);
        Labeled("Folder", folder, "location where drive", 0);
        System.Windows.Automation.AutomationProperties.SetName(path, "Backup folder");

        int[] keep = [5, 10, 30, 60, 100, 0];
        Pick("Backups to keep", keep.Select(k => k == 0 ? "All of them" : $"The newest {k}"), Math.Max(0, Array.IndexOf(keep, _s.BackupsKept)), i => _s.BackupsKept = keep[i], "old", 160);
        Check("Also put each note in the backup as a Markdown file, to read without the app", _s.BackupReadable, on => _s.BackupReadable = on, "text files");
        ButtonRow(("Back up now", "", () => { Close(); BackupNow?.Invoke(); }),
            ("Open the folder", "", () =>
            {
                try { Directory.CreateDirectory(_s.BackupFolderOrUsual); System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_s.BackupFolderOrUsual) { UseShellExecute = true })?.Dispose(); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { Log.Warn("The backup folder couldn't be opened", e); Dialogs.Tell(this, "Backup", $"The folder couldn't be opened.\n\n{e.Message}"); }
            }));
        Follow();
    }

    private void LogsCard()
    {
        Card("Logs", "problem bug report error");
        Caption("The app keeps a log of what went wrong, for reporting a problem. Personal details are masked, and what your notes say is never in it.");
        ButtonRow(("Save logs...", "Puts the logs in one file that is easy to send", () => LogsWindow.SaveLogs(this, _work)), ("Show the logs...", "", () => new LogsWindow(_work) { Owner = this }.ShowDialog()),
            ("Report a problem...", "Opens a form on GitHub in your browser", () => MainWindow.ReportProblem(this)));
    }

    private void AboutCard()
    {
        Card("About", "version");
        Caption($"Ready Notes {Log.Version}\nYour notes are in one file on this PC:\n{_work.Store.FilePath}");
        ButtonRow(("Keyboard shortcuts...", "All keys (F1)", () => new KeysWindow { Owner = this }.ShowDialog()));
    }

    private void ShowNext() => _next.Text = !_s.AutoBackup ? "Off: backups are only made with \"Back up now\"."
        : BackupSchedule.Next(DateTime.Now, _s.BackupMinute, _s.BackupDays) is { } next ? $"The next backup is made {next:f}, also when the app isn't open. If the PC is off then, it is made as soon as it is on again." : "Pick at least one day.";
}
