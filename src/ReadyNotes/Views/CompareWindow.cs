using System.Globalization;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Editing;
using ReadyNotes.Services;

namespace ReadyNotes.Views;

/// <summary>One of the two that are compared: a note, or a file that was read for it.</summary>
public sealed record CompareSide(string Title, string Where, NoteDoc Doc, Note? Note = null);

/// <summary>What a row of the comparison shows: two lines beside each other, or how many equal ones were left out.</summary>
public sealed class CompareItem(DiffRow? row, int hidden, DiffLine? left, DiffLine? right, CompareWindow window)
{
    public DiffRow? Row => row;
    public int Hidden => hidden;
    public DiffLine? Left => left;
    public DiffLine? Right => right;
    public CompareWindow Window => window;
    public bool Differs => row is { Kind: not DiffKind.Same };

    // What a screen reader says
    public override string ToString() => row switch
    {
        null => HiddenText,
        { Kind: DiffKind.Left } => $"Only on the left, line {row.Left + 1}: {left!.Text}",
        { Kind: DiffKind.Right } => $"Only on the right, line {row.Right + 1}: {right!.Text}",
        { Kind: DiffKind.Changed } => $"Changed, line {row.Left + 1}: {left!.Text}. On the right, line {row.Right + 1}: {right!.Text}",
        { Kind: DiffKind.Look } => $"Different formatting, line {row.Left + 1}: {left!.Text}",
        _ => $"Line {row.Left + 1}: {left!.Text}",
    };

    public string HiddenText => $"{hidden:N0} equal lines";
}

/// <summary>Two notes or files side by side, line by line, with what is different between them in color.</summary>
public sealed class CompareWindow : SmallWindow
{
    private const int Around = 2; // equal lines that are shown on each side of a difference, when only those are shown
    private const int LargestFile = 10_000_000;

    private readonly Workspace _work;
    private readonly Action<Note, Note> _edit;
    private readonly CompareSide?[] _sides = new CompareSide?[2];
    private readonly Button[] _heads = new Button[2];
    private readonly TextBlock _count = new() { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _emptyWords = Words("", dim: true);
    private readonly StackPanel _empty = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 460 };
    private readonly ListBox _list = new() { SelectionMode = SelectionMode.Extended, BorderThickness = new Thickness(0), Padding = new Thickness(0) };
    private readonly CompareStrip _strip = new() { Width = 13 };
    private readonly CheckBox _only = Check("Only differences"), _case = Check("Ignore capitals"), _spaces = Check("Ignore spaces"), _look = Check("Ignore formatting");
    private readonly Button _back, _on, _editBoth, _swap;
    private readonly DispatcherTimer _later = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private List<CompareItem> _items = [];
    private List<int> _starts = []; // where each difference begins in the items
    private bool _copiesRight;

    public CompareWindow(Workspace work, Action<Note, Note> edit) : base("Compare notes", 1080)
    {
        (_work, _edit) = (work, edit);
        SizeToContent = SizeToContent.Manual;
        (Height, MinWidth, MinHeight) = (700, 560, 340);
        ResizeMode = ResizeMode.CanResize;
        AllowDrop = true;

        var heads = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        foreach (var width in new[] { new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(1, GridUnitType.Star) }) heads.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        for (int n = 0; n < 2; n++)
        {
            int side = n;
            var b = _heads[n] = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(12, 7, 10, 8) };
            b.Click += (_, _) => Choose(side);
            Grid.SetColumn(b, n * 2);
            heads.Children.Add(b);
        }
        _swap = IconButton("\uE8AB", "Swap sides", Swap);
        _swap.Margin = new Thickness(8, 0, 8, 0);
        Grid.SetColumn(_swap, 1);
        heads.Children.Add(_swap);

        var tools = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        _back = IconButton("\uE70E", "Previous difference (Shift+F8)", () => Go(-1));
        _on = IconButton("\uE70D", "Next difference (F8)", () => Go(1));
        var way = new StackPanel { Orientation = Orientation.Horizontal, Children = { _back, _on } };
        var options = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Children = { _only, _case, _spaces, _look } };
        foreach (var part in new UIElement[] { way, options }) { DockPanel.SetDock(part, part == way ? Dock.Left : Dock.Right); tools.Children.Add(part); }
        _count.Margin = new Thickness(8, 0, 12, 0);
        AutomationProperties.SetLiveSetting(_count, AutomationLiveSetting.Polite);
        tools.Children.Add(_count);

        VirtualizingPanel.SetIsVirtualizing(_list, true);
        VirtualizingPanel.SetVirtualizationMode(_list, VirtualizationMode.Recycling);
        VirtualizingPanel.SetScrollUnit(_list, ScrollUnit.Pixel);
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(_list, ScrollBarVisibility.Visible);
        AutomationProperties.SetName(_list, "Lines side by side");
        _list.SetResourceReference(BackgroundProperty, "App.Paper");
        _list.ItemTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(CompareLine)) };
        _list.ItemContainerStyle = RowStyle();
        _list.PreviewMouseDown += (_, e) => _copiesRight = e.GetPosition(_list).X > _list.ActualWidth / 2;
        _list.ContextMenu = new ContextMenu();
        _list.ContextMenuOpening += (_, _) => FillMenu();
        _list.SelectionChanged += (_, _) => ShowCount();
        _list.CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy, (_, _) => Copy(_copiesRight)));
        _strip.Clicked += at => { if (_items.Count > 0) Reveal(Math.Clamp((int)(at * _items.Count), 0, _items.Count - 1)); };

        var pickers = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var note = new Button { Content = "Choose note...", Padding = new Thickness(14, 6, 14, 7), Margin = new Thickness(4) };
        var file = new Button { Content = "Open file...", Padding = new Thickness(14, 6, 14, 7), Margin = new Thickness(4) };
        note.Click += (_, _) => Choose(FreeSide);
        file.Click += (_, _) => ChooseFile(FreeSide);
        pickers.Children.Add(note);
        pickers.Children.Add(file);
        _emptyWords.TextAlignment = TextAlignment.Center;
        _empty.Children.Add(_emptyWords);
        _empty.Children.Add(pickers);

        var body = new DockPanel();
        DockPanel.SetDock(_strip, Dock.Right);
        body.Children.Add(_strip);
        body.Children.Add(_list);
        var paper = new Border { BorderThickness = new Thickness(1), Child = new Grid { Children = { body, _empty } } };
        paper.SetResourceReference(Border.BorderBrushProperty, "App.Line");
        paper.SetResourceReference(Border.BackgroundProperty, "App.Paper");

        var legend = new WrapPanel { Margin = new Thickness(0, 9, 0, 0) };
        foreach (var kind in Kinds.Keys) legend.Children.Add(LegendOf(kind, _legend[kind] = Words("", dim: true)));

        var all = new DockPanel();
        foreach (var (part, dock) in new (UIElement, Dock)[] { (heads, Dock.Top), (tools, Dock.Top), (legend, Dock.Bottom), (paper, Dock.Top) }) { DockPanel.SetDock(part, dock); all.Children.Add(part); }
        Lay(all);
        _editBoth = AddButton("Edit side by side", () => { if (_sides is [{ Note: { } a }, { Note: { } b }]) { Close(); _edit(a, b); } });
        _editBoth.ToolTip = "Close this window and open both notes beside each other";
        AddButton("Close", Close, cancel: true);

        foreach (var box in new[] { _only, _case, _spaces, _look }) box.Click += (_, _) => Compare();
        PreviewKeyDown += (_, e) =>
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            int by = key == Key.F8 ? Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1 : Keyboard.Modifiers != ModifierKeys.Alt ? 0 : key switch { Key.Up => -1, Key.Down => 1, _ => 0 };
            if (by == 0) return;
            Go(by);
            e.Handled = true;
        };
        PreviewDragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
            e.Handled = true;
            int side = e.GetPosition(this).X > ActualWidth / 2 ? 1 : 0;
            Dispatcher.BeginInvoke(() => { if (files.Length > 1) { Open(files[0], 0); Open(files[1], 1); } else if (files.Length == 1) Open(files[0], side); });
        };

        // The notes can change while this is open, and go away behind a password
        _later.Tick += (_, _) => { _later.Stop(); Renew(); };
        _work.PageChanged += Written;
        _work.NotesChanged += Soon;
        _work.Reloaded += Renew;
        _work.Locking += Locked;
        Closed += (_, _) =>
        {
            _later.Stop();
            _work.PageChanged -= Written;
            _work.NotesChanged -= Soon;
            _work.Reloaded -= Renew;
            _work.Locking -= Locked;
        };
        ShowHeads();
        Compare();
    }

    // ---- What is compared -----------------------------------------------------------------------------------------------------

    public CompareSide? First => _sides[0];
    public CompareSide? Second => _sides[1];
    internal IReadOnlyList<CompareItem> Items => _items;
    internal string Says => _count.Text;
    internal ListBox List => _list;
    internal int Differences => _starts.Count;
    /// <summary>The boxes: only the differences, and what to pay no attention to.</summary>
    internal (CheckBox Only, CheckBox Case, CheckBox Spaces, CheckBox Look) Boxes => (_only, _case, _spaces, _look);

    private int FreeSide => _sides[0] == null ? 0 : 1;

    public void Show(Note? left, Note? right)
    {
        (_sides[0], _sides[1]) = (SideOf(left), SideOf(right));
        ShowHeads();
        Compare(fresh: true);
    }

    private CompareSide? SideOf(Note? n) => n == null || _work.Find(n.Id) != n ? null
        : new CompareSide(n.Title, _work.BinderOf(n).Name + (n.Place switch { NotePlace.Archive => ", in the archive", NotePlace.Bin => ", in the Recycle Bin", _ => "" }), _work.Read(n), n);

    private void Set(int side, CompareSide? what)
    {
        _sides[side] = what;
        ShowHeads();
        Compare(fresh: true);
    }

    private void Swap()
    {
        (_sides[0], _sides[1]) = (_sides[1], _sides[0]);
        ShowHeads();
        Compare(fresh: true);
    }

    /// <summary>Asks for a note, or null with whether a file is wanted instead. (Tests answer it themselves.)</summary>
    internal Func<Note?, (Note? Note, bool File)>? Ask { get; set; }

    private void Choose(int side)
    {
        var other = _sides[1 - side]?.Note;
        var (note, file) = Ask != null ? Ask(other) : NotePickWindow.ForComparing(_work, other, this);
        if (file) ChooseFile(side); else if (note != null) Set(side, SideOf(note));
    }

    private void ChooseFile(int side)
    {
        var d = new OpenFileDialog { Title = "Open a file to compare", Filter = Exporter.OpenFilter };
        if (d.ShowDialog(this) == true) Open(d.FileName, side);
    }

    /// <summary>Reads a file for one side. It doesn't become a note.</summary>
    internal void Open(string file, int side)
    {
        try
        {
            if (new FileInfo(file).Length > LargestFile) throw new InvalidDataException("It is too large to compare (over 10 MB).");
            Set(side, new CompareSide(Path.GetFileName(file), "File", Exporter.Open(file, _work.Look, new LoosePictures())));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException or System.Windows.Markup.XamlParseException)
        {
            Log.Warn("A file couldn't be opened for comparing", e);
            Dialogs.Tell(this, "The file couldn't be opened", $"{Path.GetFileName(file)}: {e.Message}");
        }
    }

    // The pictures of a file are only compared, by the same names that the store gives them
    private sealed class LoosePictures : INoteImages
    {
        public byte[]? Get(string id) => null;
        public string Add(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data))[..32];
    }

    private void Written(NotePage page) { if (_sides.Any(s => s?.Note == page.Note)) Soon(); }
    private void Soon() { _later.Stop(); _later.Start(); }

    private void Locked(Binder b)
    {
        for (int n = 0; n < 2; n++) if (_sides[n]?.Note is { } note && note.BinderId == b.Id) _sides[n] = null;
        ShowHeads();
        Compare(fresh: true);
    }

    // The notes as they are now; one that isn't there any more goes
    private void Renew()
    {
        if (!_sides.Any(s => s?.Note != null)) return;
        for (int n = 0; n < 2; n++) if (_sides[n]?.Note is { } note) _sides[n] = SideOf(_work.Find(note.Id));
        ShowHeads();
        Compare();
    }

    // ---- Comparing ------------------------------------------------------------------------------------------------------------

    private void Compare(bool fresh = false)
    {
        var scroll = fresh ? 0 : Scroller?.VerticalOffset ?? 0;
        int was = _list.SelectedIndex;
        _items = [];
        if (_sides is [{ } left, { } right])
        {
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                var (a, b) = (NoteDiff.Lines(left.Doc), NoteDiff.Lines(right.Doc));
                var rows = NoteDiff.Compare(a, b, new DiffOptions(_case.IsChecked == true, _spaces.IsChecked == true, _look.IsChecked == true));
                CompareItem Item(DiffRow r) => new(r, 0, r.Left < 0 ? null : a[r.Left], r.Right < 0 ? null : b[r.Right], this);
                if (_only.IsChecked != true) _items = rows.ConvertAll(Item);
                else
                    for (int i = 0, hidden = 0; i <= rows.Count; i++)
                    {
                        bool shown = i == rows.Count || Enumerable.Range(Math.Max(0, i - Around), Math.Min(rows.Count - 1, i + Around) - Math.Max(0, i - Around) + 1).Any(k => rows[k].Kind != DiffKind.Same);
                        if (!shown) { hidden++; continue; }
                        // One line takes as much room as saying that it was left out
                        if (hidden == 1) _items.Add(Item(rows[i - 1])); else if (hidden > 0) _items.Add(new CompareItem(null, hidden, null, null, this));
                        hidden = 0;
                        if (i < rows.Count) _items.Add(Item(rows[i]));
                    }
                NumberWidth = 12 + 7.2 * Math.Max(2, Math.Max(a.Count, b.Count).ToString(CultureInfo.InvariantCulture).Length);
            }
            finally { Mouse.OverrideCursor = null; }
        }
        _starts = [.. Enumerable.Range(0, _items.Count).Where(i => _items[i].Differs && (i == 0 || !_items[i - 1].Differs))];
        _list.ItemsSource = _items;
        _strip.Items = _items;
        if (!fresh && was >= 0 && was < _items.Count) _list.SelectedIndex = was;
        if (scroll > 0) { _list.UpdateLayout(); Scroller?.ScrollToVerticalOffset(scroll); }
        bool both = _sides[0] != null && _sides[1] != null;
        _empty.Visibility = both ? Visibility.Collapsed : Visibility.Visible;
        _list.Visibility = _strip.Visibility = both ? Visibility.Visible : Visibility.Hidden;
        _emptyWords.Text = _sides.All(s => s == null) ? "Choose two notes or files to see what is different between them. Files can also be dropped here." : "Choose what to compare it with: a note, or a file on this PC. A file can also be dropped here.";
        _editBoth.IsEnabled = _sides is [{ Note: { } one }, { Note: { } two }] && one != two;
        _swap.IsEnabled = _sides.Any(s => s != null);
        ShowCount();
    }

    internal double NumberWidth { get; private set; } = 26;

    private void ShowCount()
    {
        _back.IsEnabled = _on.IsEnabled = _starts.Count > 0;
        bool both = _sides.All(s => s != null);
        foreach (var (kind, says) in Kinds) _legend[kind].Text = both ? $"{says}: {_items.Count(i => i.Row?.Kind == kind):N0}" : says;
        if (!both) { _count.Text = ""; return; }
        if (_starts.Count == 0) { _count.Text = "No differences"; return; }
        int now = Now;
        _count.Text = now >= 0 ? $"Difference {now + 1:N0} of {_starts.Count:N0}" : _starts.Count == 1 ? "1 difference" : $"{_starts.Count:N0} differences";
    }

    // Which difference is selected, or -1
    private int Now => _list.SelectedIndex is >= 0 and var at && at < _items.Count && _items[at].Differs ? _starts.FindLastIndex(s => s <= at) : -1;

    /// <summary>Goes to the next difference (1) or the one before (-1), and round again after the last one.</summary>
    internal void Go(int by)
    {
        if (_starts.Count == 0) return;
        int at = _list.SelectedIndex, now = Now;
        int to = now >= 0 ? (now + by + _starts.Count) % _starts.Count
            : by > 0 ? Math.Max(0, _starts.FindIndex(s => s >= at)) : _starts.FindLastIndex(s => s < at) is >= 0 and var before ? before : _starts.Count - 1;
        int from = _starts[to], end = from;
        while (end + 1 < _items.Count && _items[end + 1].Differs) end++;
        Reveal(from, end);
        _list.SelectedIndex = from;
    }

    private void Reveal(int from, int? to = null)
    {
        // With some lines around it, and its start in any case
        foreach (int at in new[] { Math.Min(_items.Count - 1, Math.Min(to ?? from, from + 12) + 5), Math.Max(0, from - 3), from }) { _list.ScrollIntoView(_items[at]); _list.UpdateLayout(); }
    }

    private ScrollViewer? Scroller => Find(_list);

    private static ScrollViewer? Find(DependencyObject from)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
            if (VisualTreeHelper.GetChild(from, i) is var child && (child as ScrollViewer ?? Find(child)) is { } found) return found;
        return null;
    }

    // ---- Copying --------------------------------------------------------------------------------------------------------------

    private void FillMenu()
    {
        var menu = _list.ContextMenu!;
        menu.Items.Clear();
        menu.Add("Copy text on the _left", () => Copy(false), TextOf(false).Length > 0);
        menu.Add("Copy text on the _right", () => Copy(true), TextOf(true).Length > 0);
        menu.Line();
        menu.Add("_Next difference", () => Go(1), _starts.Count > 0, keys: "F8");
        menu.Add("_Previous difference", () => Go(-1), _starts.Count > 0, keys: "Shift+F8");
    }

    /// <summary>The selected lines of one side.</summary>
    internal string TextOf(bool right) => string.Join("\r\n", _list.SelectedItems.OfType<CompareItem>().OrderBy(i => i.Row == null ? -1 : _items.IndexOf(i)).Select(i => (right ? i.Right : i.Left)?.Text).OfType<string>());

    private void Copy(bool right)
    {
        if (TextOf(right) is not { Length: > 0 } text) return;
        try { Clipboard.SetDataObject(text, true); }
        catch (System.Runtime.InteropServices.ExternalException e) { Log.Warn("The clipboard was in use", e); }
    }

    // ---- How it looks ---------------------------------------------------------------------------------------------------------

    /// <summary>The color behind a different line, and that of the different words in it. See-through, so they suit every theme.</summary>
    internal static (Brush Line, Brush Words) ColorOf(DiffKind kind) => Colors[kind];
    private static readonly Dictionary<DiffKind, (Brush, Brush)> Colors = new()
    {
        [DiffKind.Same] = (Brushes.Transparent, Brushes.Transparent), [DiffKind.Look] = (Tint(0x3B82F6, 0x26), Tint(0x3B82F6, 0x60)), [DiffKind.Changed] = (Tint(0xF59E0B, 0x26), Tint(0xF59E0B, 0x78)),
        [DiffKind.Left] = (Tint(0xEF4444, 0x30), Tint(0xEF4444, 0x70)), [DiffKind.Right] = (Tint(0x22A55B, 0x30), Tint(0x22A55B, 0x70)),
    };

    private static SolidColorBrush Tint(int rgb, byte strong) { var b = new SolidColorBrush(Color.FromArgb(strong, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)); b.Freeze(); return b; }

    /// <summary>The sign beside a line: colors alone don't say it to everyone.</summary>
    internal static string SignOf(DiffKind kind) => kind switch { DiffKind.Left => "−", DiffKind.Right => "+", DiffKind.Changed => "≠", DiffKind.Look => "Aa", _ => "" };

    // What is said below about each kind of line, with how many there are
    private static readonly Dictionary<DiffKind, string> Kinds = new() { [DiffKind.Changed] = "Changed", [DiffKind.Left] = "Only on the left", [DiffKind.Right] = "Only on the right", [DiffKind.Look] = "Same text, different formatting" };
    private readonly Dictionary<DiffKind, TextBlock> _legend = [];
    internal string LegendNow => string.Join(", ", _legend.Values.Select(t => t.Text));

    private static StackPanel LegendOf(DiffKind kind, TextBlock words)
    {
        var sign = new TextBlock { Text = SignOf(kind), FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        (words.Margin, words.VerticalAlignment) = (new Thickness(6, 0, 18, 0), VerticalAlignment.Center);
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { new Border { Child = sign, Background = ColorOf(kind).Words, Width = 22, Height = 17, CornerRadius = new CornerRadius(3) }, words } };
    }

    private void ShowHeads()
    {
        for (int n = 0; n < 2; n++)
        {
            var side = _sides[n];
            var title = new TextBlock { Text = side?.Title ?? "Choose note or file...", FontWeight = side != null ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis };
            var where = new TextBlock { Text = side?.Where ?? (n == 0 ? "Left side" : "Right side"), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) };
            where.SetResourceReference(TextBlock.ForegroundProperty, "App.Dim");
            var arrow = new TextBlock { Text = "\uE70D", FontFamily = (FontFamily)Application.Current.FindResource("Icons"), FontSize = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            DockPanel.SetDock(arrow, Dock.Right);
            _heads[n].Content = new DockPanel { Children = { arrow, new StackPanel { Children = { title, where } } } };
            _heads[n].ToolTip = side == null ? null : $"{side.Title}\nClick to choose another note or a file";
            AutomationProperties.SetName(_heads[n], (n == 0 ? "Left: " : "Right: ") + title.Text);
        }
    }

    private static Button IconButton(string icon, string says, Action click)
    {
        var b = new Button { Content = icon, ToolTip = says, Style = (Style)Application.Current.FindResource("FlatIcon"), Focusable = true };
        AutomationProperties.SetName(b, says);
        b.Click += (_, _) => click();
        return b;
    }

    private static CheckBox Check(string says) => new() { Content = says, Margin = new Thickness(16, 3, 0, 3), VerticalAlignment = VerticalAlignment.Center };

    // A selected line has a bar beside it: another color behind it would hide what is different
    private static Style RowStyle()
    {
        var bar = new FrameworkElementFactory(typeof(Border), "Bar");
        bar.SetValue(Border.BorderThicknessProperty, new Thickness(3, 0, 0, 0));
        bar.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
        bar.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        bar.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var template = new ControlTemplate(typeof(ListBoxItem)) { VisualTree = bar };
        var picked = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
        picked.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("App.Accent"), "Bar"));
        template.Triggers.Add(picked);
        var style = new Style(typeof(ListBoxItem));
        style.Setters.Add(new Setter(TemplateProperty, template));
        style.Setters.Add(new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        style.Setters.Add(new Setter(FocusVisualStyleProperty, null));
        return style;
    }
}

/// <summary>A row of the comparison: number, sign and words of the line on the left, and the same of the one on the right.</summary>
internal sealed class CompareLine : Grid
{
    private const int MostShown = 20_000;

    public CompareLine()
    {
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
        ColumnDefinitions.Add(new ColumnDefinition());
        DataContextChanged += (_, _) => Fill();
    }

    private void Fill()
    {
        Children.Clear();
        if (DataContext is not CompareItem item) return;
        if (item.Row is not { } row)
        {
            var words = new TextBlock { Text = "···  " + item.HiddenText + "  ···", FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 4) };
            words.SetResourceReference(TextBlock.ForegroundProperty, "App.Dim");
            var strip = new Border { Child = words };
            strip.SetResourceReference(Border.BackgroundProperty, "App.Strip");
            SetColumnSpan(strip, 3);
            Children.Add(strip);
            return;
        }
        var line = new Border();
        line.SetResourceReference(Border.BackgroundProperty, "App.Line");
        SetColumn(line, 1);
        Children.Add(line);
        Put(0, item, row, item.Left, row.Left, row.LeftMarks);
        Put(2, item, row, item.Right, row.Right, row.RightMarks);
    }

    private void Put(int column, CompareItem item, DiffRow row, DiffLine? line, int number, IReadOnlyList<(int At, int Length)> marks)
    {
        var side = new DockPanel { Background = line == null ? null : CompareWindow.ColorOf(row.Kind).Line };
        SetColumn(side, column);
        Children.Add(side);
        // There is no line on this side
        if (line == null) { side.SetResourceReference(Panel.BackgroundProperty, "App.Strip"); return; }
        var count = new TextBlock { Text = (number + 1).ToString(CultureInfo.CurrentCulture), Width = item.Window.NumberWidth, FontSize = 11, TextAlignment = TextAlignment.Right, Padding = new Thickness(0, 4, 0, 0) };
        count.SetResourceReference(TextBlock.ForegroundProperty, "App.Dim");
        var sign = new TextBlock { Text = CompareWindow.SignOf(row.Kind), Width = 24, FontSize = 12, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, Padding = new Thickness(0, 3, 0, 0) };
        side.Children.Add(count);
        side.Children.Add(sign);
        var words = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13.5, Padding = new Thickness(0, 2, 8, 3), MinHeight = 22 };
        var text = line.Text.Length > MostShown ? line.Text[..MostShown] + "…" : line.Text;
        int at = 0;
        foreach (var (from, length) in marks.Where(m => m.At < text.Length))
        {
            if (from > at) words.Inlines.Add(new Run(text[at..from]));
            at = Math.Min(text.Length, from + length);
            // Spaces at the end of a line can't be seen, so they are drawn
            var part = text[from..at];
            words.Inlines.Add(new Run(string.IsNullOrWhiteSpace(part) ? part.Replace(' ', '·').Replace("\t", "→\t") : part) { Background = CompareWindow.ColorOf(row.Kind).Words });
        }
        if (at < text.Length) words.Inlines.Add(new Run(text[at..]));
        side.Children.Add(words);
    }
}

/// <summary>All of the comparison from top to bottom in a narrow strip, with a mark where something is different. A click goes there.</summary>
internal sealed class CompareStrip : FrameworkElement
{
    private IReadOnlyList<CompareItem> _items = [];
    public IReadOnlyList<CompareItem> Items { get => _items; set { _items = value; InvalidateVisual(); } }
    public event Action<double>? Clicked;

    public CompareStrip() { Cursor = Cursors.Hand; ToolTip = "Where the differences are. Click to go there."; }

    protected override void OnRender(DrawingContext d)
    {
        var all = new Rect(RenderSize);
        if (all.Width <= 0 || all.Height <= 0) return;
        d.DrawRectangle((Brush)FindResource("App.Strip"), null, all);
        if (_items.Count == 0) return;
        double each = all.Height / _items.Count;
        for (int i = 0; i < _items.Count; i++)
        {
            if (!_items[i].Differs) continue;
            var kind = _items[i].Row!.Kind;
            int from = i;
            while (i + 1 < _items.Count && _items[i + 1].Row?.Kind == kind) i++;
            var brush = CompareWindow.ColorOf(kind).Words;
            var (x, width) = kind switch { DiffKind.Left => (2.0, all.Width / 2 - 2), DiffKind.Right => (all.Width / 2, all.Width / 2 - 2), _ => (2.0, all.Width - 4) };
            var mark = new Rect(x, Math.Min(all.Height - 3, from * each), width, Math.Max(3, (i + 1 - from) * each));
            d.DrawRectangle(brush, null, mark);
            d.DrawRectangle(brush, null, mark); // twice, to be seen well in so little room
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (ActualHeight > 0) Clicked?.Invoke(e.GetPosition(this).Y / ActualHeight);
        e.Handled = true;
    }
}
