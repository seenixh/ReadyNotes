using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Editing;
using ReadyNotes.Services;

namespace ReadyNotes.Views;

/// <summary>
/// Makes the format of the note that is shown (font, size, color, margins and so on) that of all notes in the binder or
/// in the entire app. Beside it is what was set before, to go back to, and how the app comes.
/// </summary>
public sealed class DefaultsWindow : SmallWindow
{
    private readonly Workspace _work;
    private readonly ListBox _list;
    private readonly StackPanel _table = new();
    private readonly TextBlock _head = Head(""), _about = Words("", dim: true);
    private readonly TextBlock _sample = new() { TextWrapping = TextWrapping.Wrap, Text = "This is how the text of your notes will look." };
    private readonly CheckBox _lines = new() { Content = new TextBlock { Text = "Also set the header and footer of all notes to these", TextWrapping = TextWrapping.Wrap }, IsChecked = true, Margin = new Thickness(0, 4, 0, 4) };
    private readonly ComboBox _from = new() { ItemsSource = new[] { "Most of the text in the note", "The text at the cursor" }, SelectedIndex = 0 };
    private readonly FrameworkElement _fromRow;
    private readonly NoteFormat? _most, _here;

    /// <summary>The settings that are picked.</summary>
    public NoteFormat Picked { get; private set; } = NoteFormat.Original;

    public DefaultsWindow(Workspace work, NotePage? page) : base("Set defaults", 960)
    {
        _work = work;
        SizeToContent = SizeToContent.Manual;
        (Height, MinHeight, MinWidth, ResizeMode) = (680, 480, 720, ResizeMode.CanResize);
        if (page != null)
        {
            var look = MainText.LookOf(page.Editor.Read(), page.Editor.Look);
            _most = work.FormatOf(page.Note.BinderId).With(look) with { Page = page.Editor.Page };
            if (page.Editor.LookHere is { } here && here != look) _here = _most.With(here);
        }

        _list = new ListBox { Style = (Style)Application.Current.FindResource("NavList") };
        System.Windows.Automation.AutomationProperties.SetName(_list, "Settings to choose from");
        if (_most != null) AddItem("This note now", $"\"{page!.Note.Title}\"", _most);
        AddItem("Original settings", "How the app comes", NoteFormat.Original);
        AddHead("History");
        foreach (var c in work.FormatHistory) AddItem(When(c.When), $"{ScopeOf(c)}\n{string.Join("\n", c.After.ChangesFrom(c.Before))}", c.After);
        if (work.FormatHistory.Count == 0) AddHead("Nothing was changed yet. What you set here is listed with its date, to go back to.", small: true);
        else if (work.FormatHistory[^1].Before is var first && first != NoteFormat.Original) AddItem("Before that", "What was set first", first);

        var right = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
        right.Children.Add(_head);
        right.Children.Add(_about);
        _fromRow = Row("Take the text's look from", _from, 170);
        right.Children.Add(_fromRow);
        right.Children.Add(_table);
        var paper = new Border { Child = _sample, Padding = new Thickness(14, 10, 14, 12), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Margin = new Thickness(0, 10, 0, 10) };
        paper.SetResourceReference(Border.BackgroundProperty, "App.Paper");
        paper.SetResourceReference(Border.BorderBrushProperty, "App.Line");
        right.Children.Add(paper);
        right.Children.Add(_lines);
        right.Children.Add(Words($"OK sets this for every note in the binder \"{work.Binder.Name}\", or in all binders of the app: the notes you have now, those in the archive and the Recycle Bin, and new ones.", top: 6));
        right.Children.Add(Words("Words that were made different within a note, like a red word or a larger line, stay as they are, and so do headings and code. How each note was is kept in Tools > Version history.", dim: true));

        var all = new DockPanel();
        var left = new Border { Child = _list, Width = 270, Margin = new Thickness(0, 0, 18, 0) };
        DockPanel.SetDock(left, Dock.Left);
        all.Children.Add(left);
        all.Children.Add(new ScrollViewer { Content = right, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Lay(all);
        AddButton("OK, entire binder", () => Set(work.Binder), main: true).ToolTip = $"All notes in the binder \"{work.Binder.Name}\"";
        AddButton("OK, entire app", () => Set(null)).ToolTip = "All notes in all binders";
        AddButton("Cancel", Close, cancel: true);

        _list.SelectionChanged += (_, _) => Choose();
        _from.SelectionChanged += (_, _) => Choose();
        _list.SelectedIndex = 0;
    }

    /// <summary>What can be picked on the left, in order, with the settings it stands for.</summary>
    public IEnumerable<(string Name, NoteFormat Format)> Choices => _list.Items.OfType<ListBoxItem>().Where(i => i.Tag is NoteFormat).Select(i => (System.Windows.Automation.AutomationProperties.GetName(i), (NoteFormat)i.Tag));
    public void Pick(int choice) => _list.SelectedItem = _list.Items.OfType<ListBoxItem>().Where(i => i.Tag is NoteFormat).ElementAt(choice);

    private static string When(DateTime utc) => utc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
    private string ScopeOf(FormatChange c) => c.Binder == null ? "Entire app" : _work.Binders.FirstOrDefault(p => p.Id == c.Binder) is { } p ? $"Binder {p.Name}" : "A binder that is gone";

    private void AddItem(string name, string about, NoteFormat format)
    {
        var words = new StackPanel();
        words.Children.Add(new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis });
        var hint = new TextBlock { Text = about, FontSize = 12, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = ReferenceEquals(format, _most) ? 34 : 210, Margin = new Thickness(0, 1, 0, 0) };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "App.Dim");
        words.Children.Add(hint);
        var item = new ListBoxItem { Content = words, Tag = format, Style = (Style)Application.Current.FindResource("NavItem"), Padding = new Thickness(10, 6, 10, 6), ToolTip = about };
        System.Windows.Automation.AutomationProperties.SetName(item, name);
        _list.Items.Add(item);
    }

    private void AddHead(string text, bool small = false)
    {
        var t = Words(text, dim: small);
        t.Margin = new Thickness(10, small ? 0 : 12, 10, 4);
        if (!small) t.FontWeight = FontWeights.SemiBold;
        _list.Items.Add(new ListBoxItem { Content = t, IsEnabled = false, Focusable = false, Style = (Style)Application.Current.FindResource("NavItem"), Padding = new Thickness(0) });
    }

    private void Choose()
    {
        if (_list.SelectedItem is not ListBoxItem { Tag: NoteFormat format } item) return;
        bool now = ReferenceEquals(format, _most);
        _fromRow.Visibility = now && _here != null ? Visibility.Visible : Visibility.Collapsed;
        Picked = now && _here != null && _from.SelectedIndex == 1 ? _here : format;
        var name = System.Windows.Automation.AutomationProperties.GetName(item);
        _head.Text = now ? "The settings of this note" : ReferenceEquals(format, NoteFormat.Original) ? "The original settings" : name == "Before that" ? "The settings before the first change" : $"The settings of {name}";
        var used = _work.FormatOf(_work.Binder.Id);
        _about.Text = Picked == used ? "These are the defaults of this binder now. OK gives them to every note again, also those that were formatted otherwise."
            : now ? "This is how the note you see is formatted. With OK, all documents get these settings." : "With OK, all documents go back to these settings.";

        _table.Children.Clear();
        AddRow("", "Will be", "Default now", head: true);
        foreach (var (part, before) in Picked.Parts().Zip(used.Parts())) AddRow(part.Name, part.Value, before.Value);
        _sample.FontFamily = NoteStyles.Font(Picked.Font);
        _sample.FontSize = Math.Min(Picked.Size, 40) * NoteLook.PxPerPt;
        _sample.FontWeight = Picked.Bold ? FontWeights.Bold : FontWeights.Normal;
        _sample.FontStyle = Picked.Italic ? FontStyles.Italic : FontStyles.Normal;
        if (NoteColor.Brush(Picked.Color) is { } ink) _sample.Foreground = ink; else _sample.SetResourceReference(TextBlock.ForegroundProperty, "Note.Text");
        static (string, ParaAlign, string, ParaAlign) Of(NoteFormat f) => (f.Page.Header, f.Page.HeaderAlign, f.Page.Footer, f.Page.FooterAlign);
        _lines.Visibility = Of(Picked) != Of(used) || Of(Picked) != Of(NoteFormat.Original) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AddRow(string name, string value, string before, bool head = false)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        foreach (var width in new[] { new GridLength(110), new GridLength(3, GridUnitType.Star), new GridLength(2, GridUnitType.Star) }) row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        bool changes = !head && value != before;
        int column = 0;
        foreach (var text in new[] { name, value, before })
        {
            var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 10, 0), FontSize = head ? 12 : 13, FontWeight = column == 1 && changes ? FontWeights.SemiBold : FontWeights.Normal };
            t.SetResourceReference(TextBlock.ForegroundProperty, column == 1 && !head ? changes ? "App.Accent" : "App.Text" : "App.Dim");
            Grid.SetColumn(t, column++);
            row.Children.Add(t);
        }
        _table.Children.Add(row);
    }

    /// <summary>Sets what is picked: for one binder, or with null for the entire app.</summary>
    public void Set(Binder? binder)
    {
        bool lines = !_lines.IsVisible && _lines.Visibility != Visibility.Visible || _lines.IsChecked == true;
        var format = Picked;
        if (!lines)
        {
            var used = (binder == null ? _work.AppFormat : _work.FormatOf(binder.Id)).Page;
            format = format with { Page = format.Page with { Header = used.Header, HeaderAlign = used.HeaderAlign, Footer = used.Footer, FooterAlign = used.FooterAlign } };
        }
        Mouse.OverrideCursor = Cursors.Wait;
        try { _work.SetFormat(format, binder, lines); }
        finally { Mouse.OverrideCursor = null; }
        if (IsLoaded) DialogResult = true;
    }
}
