using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ReadyNotes.Documents;
using ReadyNotes.Editing;

namespace ReadyNotes.Views;

/// <summary>The headings of the note that is shown, to get around in it: a click goes to one, and the one that is read now is marked.</summary>
public sealed class HeadingsView : DockPanel
{
    public sealed record Heading(Paragraph At, int Level, string Text);

    private readonly ListBox _list = new();
    private readonly TextBlock _none = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 6, 12, 0) };
    private readonly DispatcherTimer _later = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
    private NoteEditor? _editor;
    private List<Heading> _all = [];
    private bool _marking;
    // The one that was gone to: near the end of a note it doesn't come to the top, but it is meant all the same
    private Heading? _went;
    private double _wentTo;

    public event Action? CloseWanted;

    public HeadingsView()
    {
        var head = new DockPanel { Margin = new Thickness(12, 7, 5, 3) };
        var close = new Button { Content = "\uE711", FontSize = 9.5, Width = 22, MinWidth = 22, Height = 22, Padding = new Thickness(0), ToolTip = "Hide the headings (Ctrl+F9)" };
        close.SetResourceReference(StyleProperty, "FlatIcon");
        close.Click += (_, e) => { e.Handled = true; CloseWanted?.Invoke(); };
        AutomationProperties.SetName(close, "Hide the headings");
        SetDock(close, Dock.Right);
        head.Children.Add(close);
        head.Children.Add(new TextBlock { Text = "Headings", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        SetDock(head, Dock.Top);
        SetDock(_none, Dock.Top);
        _none.SetResourceReference(TextBlock.ForegroundProperty, "App.Dim");
        _none.FontSize = 12;
        _list.SetResourceReference(StyleProperty, "NavList");
        _list.Margin = new Thickness(5, 0, 4, 6);
        AutomationProperties.SetName(_list, "Headings");
        foreach (var e in new UIElement[] { head, _none, _list }) Children.Add(e);
        SetResourceReference(BackgroundProperty, "App.Back");

        _later.Tick += (_, _) => { _later.Stop(); Fill(); };
        _list.SelectionChanged += (_, _) => { if (!_marking && _list.SelectedItem is ListBoxItem { Tag: Heading h } && !Keyboard.IsKeyDown(Key.Down) && !Keyboard.IsKeyDown(Key.Up)) GoTo(h, focus: false); };
        _list.PreviewMouseLeftButtonUp += (_, e) => { if (ItemAt(e.OriginalSource) is { } h) GoTo(h); }; // also the one that is marked already
        _list.PreviewKeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space && _list.SelectedItem is ListBoxItem { Tag: Heading h }) { GoTo(h); e.Handled = true; } };
        IsVisibleChanged += (_, _) => { if (IsVisible) Fill(); };
    }

    private static Heading? ItemAt(object source)
    {
        for (var e = source as DependencyObject; e != null; e = e is Visual ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e)) if (e is ListBoxItem { Tag: Heading h }) return h;
        return null;
    }

    public IReadOnlyList<Heading> Headings => _all;
    /// <summary>The one whose part of the note is at the top of what is seen.</summary>
    public Heading? Now => (_list.SelectedItem as ListBoxItem)?.Tag as Heading;

    /// <summary>The note whose headings are listed.</summary>
    public NoteEditor? Editor
    {
        get => _editor;
        set
        {
            if (_editor == value) return;
            if (_editor != null) { _editor.TextChanged -= TextChanged; _editor.RemoveHandler(ScrollViewer.ScrollChangedEvent, (ScrollChangedEventHandler)Scrolled); }
            _editor = value;
            _went = null;
            if (_editor != null) { _editor.TextChanged += TextChanged; _editor.AddHandler(ScrollViewer.ScrollChangedEvent, (ScrollChangedEventHandler)Scrolled); }
            Fill();
        }
    }

    private void TextChanged(object sender, TextChangedEventArgs e) { if (IsVisible && !_later.IsEnabled) _later.Start(); }
    private void Scrolled(object sender, ScrollChangedEventArgs e) { if (IsVisible && (e.VerticalChange != 0 || e.ExtentHeightChange != 0)) Follow(); }

    /// <summary>Reads the headings again.</summary>
    public void Fill()
    {
        if (!IsVisible) return;
        var all = _editor == null ? [] : _editor.AllParagraphs().Select(p => (At: p, Level: DocXml.KindOf(NoteStyles.GetKind(p)) switch { ParaKind.Heading1 => 1, ParaKind.Heading2 => 2, ParaKind.Heading3 => 3, _ => 0 })).Where(p => p.Level > 0)
            .Select(p => new Heading(p.At, p.Level, string.Join(" ", new TextRange(p.At.ContentStart, p.At.ContentEnd).Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))).Where(h => h.Text.Length > 0).ToList();
        _none.Visibility = all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        _none.Text = _editor == null ? "" : "This note has no headings yet. Pick \"Heading 1\" at the left of the toolbar for a line, or type \"# \" in front of it, and it shows up here.";
        if (!all.SequenceEqual(_all) || _list.Items.Count != all.Count)
        {
            _all = all;
            int least = all.Select(h => h.Level).DefaultIfEmpty(1).Min();
            _marking = true;
            _list.Items.Clear();
            foreach (var h in all)
            {
                var item = new ListBoxItem { Tag = h, Content = new TextBlock { Text = h.Text, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = h.Level == 3 ? 12 : 12.5, FontWeight = h.Level == least ? FontWeights.SemiBold : FontWeights.Normal }, ToolTip = h.Text.Length > 24 ? h.Text : null };
                item.SetResourceReference(StyleProperty, "NavItem");
                (item.Padding, item.Margin) = (new Thickness(9 + 13 * (h.Level - least), 3, 6, 4), new Thickness(0));
                AutomationProperties.SetName(item, h.Text);
                _list.Items.Add(item);
            }
            _marking = false;
        }
        Follow();
    }

    /// <summary>Puts a heading at the top, with the caret in it.</summary>
    public void GoTo(Heading h, bool focus = true)
    {
        if (_editor is not { } e || !h.At.ContentStart.IsInSameDocument(e.Document.ContentStart)) { Fill(); return; }
        e.UpdateLayout();
        e.CaretPosition = h.At.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
        var box = e.CaretPosition.GetCharacterRect(LogicalDirection.Forward);
        if (!box.IsEmpty) e.ScrollToVerticalOffset(e.VerticalOffset + (box.Top - 14) / e.Zoom);
        e.UpdateLayout();
        (_went, _wentTo) = (h, e.VerticalOffset);
        Follow();
        if (focus) e.Focus();
    }

    private void Follow()
    {
        if (_editor is not { IsLoaded: true } e || _all.Count == 0) return;
        if (_went != null && Math.Abs(e.VerticalOffset - _wentTo) > 2) _went = null;
        int at = -1;
        if (_went != null) at = _all.FindIndex(h => h.At == _went.At);
        if (at < 0)
        {
            // They stand in order, so the last one above this height can be looked up quickly
            int low = 0, high = _all.Count;
            while (low < high)
            {
                int middle = (low + high) / 2;
                var box = _all[middle].At.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetCharacterRect(LogicalDirection.Forward);
                if (!box.IsEmpty && box.Top <= 40 * e.Zoom) low = middle + 1; else high = middle;
            }
            at = low - 1;
        }
        _marking = true;
        _list.SelectedIndex = at;
        if (at >= 0 && !_list.IsMouseOver) _list.ScrollIntoView(_list.Items[at]);
        _marking = false;
    }
}
