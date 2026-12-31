using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ReadyNotes.Controls;
using ReadyNotes.Data;
using ReadyNotes.Services;

namespace ReadyNotes.Views;

// The rows of tabs of the binder that is shown
public partial class MainWindow
{
    private Note? _pressed;
    private Point _pressedAt;
    private bool _dragging;
    private readonly Popup _rowsPopup = new() { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom };

    private void TabPanel_Loaded(object sender, RoutedEventArgs e)
    {
        _tabPanel = (TabRowsPanel)sender;
        _tabPanel.PerRow = _work.Settings.TabsPerRow;
    }

    private void StartTabs()
    {
        TabList.ItemsSource = _work.Tabs;
        TabList.SelectionChanged += (_, _) => { if (!_updating && TabList.SelectedItem is Note n && n != _page?.Note) Show(n); };
        TabList.PreviewMouseDown += (_, e) =>
        {
            if (NoteAt(e.OriginalSource) is not { } n) { if (e.ChangedButton == MouseButton.Left && e.ClickCount == 2) Do("new"); return; }
            if (e.ChangedButton == MouseButton.Middle) { CloseTab(n); e.Handled = true; }
            else if (e.ChangedButton == MouseButton.Right) { TabMenu(n); e.Handled = true; }
            else if (e.ChangedButton == MouseButton.Left && !IsButton(e.OriginalSource))
            {
                if (e.ClickCount == 2) { Rename(n); e.Handled = true; return; }
                (_pressed, _pressedAt, _dragging) = (n, e.GetPosition(TabList), false);
                // Done here because the list itself only selects tabs that can take the keyboard, and these leave it to the note
                if (n != _page?.Note) Show(n);
            }
        };
        TabList.PreviewMouseMove += (_, e) =>
        {
            if (_pressed == null) return;
            if (e.LeftButton != MouseButtonState.Pressed) { EndTabDrag(); return; }
            var at = e.GetPosition(TabList);
            if (!_dragging && Math.Abs(at.X - _pressedAt.X) < 8 && Math.Abs(at.Y - _pressedAt.Y) < 8) return;
            if (!_dragging) { _dragging = true; TabList.CaptureMouse(); TabList.Cursor = Cursors.SizeAll; }
            if (_tabPanel == null) return;
            // The tab goes along as the mouse moves over the others
            _updating = true;
            _work.MoveTab(_work.Tabs.IndexOf(_pressed), _tabPanel.IndexAt(e.GetPosition(_tabPanel)));
            TabList.SelectedItem = _page is { Editor.IsReadOnly: false } ? _page.Note : null;
            _updating = false;
        };
        TabList.PreviewMouseLeftButtonUp += (_, _) => EndTabDrag();

        _rowsPopup.PlacementTarget = RowsButton;
        _rowsPopup.Closed += (_, _) => RowsButton.IsChecked = false;
        RowsButton.Click += (_, _) => { _rowsPopup.Child = RowsBox(); _rowsPopup.IsOpen = true; };
        StartBinders();
        TableMenu.SubmenuOpened += (_, e) => { if (e.OriginalSource == TableMenu) TableMenu.Refill(m => FillTableMenu(m, Writable)); };
        TableMenu.Items.Add(new MenuItem()); // filled when it opens
    }

    private void EndTabDrag()
    {
        _pressed = null;
        if (!_dragging) return;
        _dragging = false;
        TabList.ReleaseMouseCapture();
        TabList.Cursor = null;
    }

    private static Note? NoteAt(object source)
    {
        for (var e = source as DependencyObject; e != null; e = e is Visual ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e))
            if (e is ListBoxItem item) return item.DataContext as Note ?? (item.DataContext as NoteRow)?.Note;
        return null;
    }

    private static bool IsButton(object source)
    {
        for (var e = source as DependencyObject; e is not (null or ListBoxItem); e = e is Visual ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e))
            if (e is ButtonBase) return true;
        return false;
    }

    public void NextTab(int by)
    {
        int n = _work.Tabs.Count;
        if (n == 0) return;
        int at = _page == null ? -1 : _work.Tabs.IndexOf(_page.Note);
        Show(_work.Tabs[((at < 0 ? 0 : at + by) % n + n) % n]);
    }

    public void CloseTab(Note n)
    {
        int at = _work.Tabs.IndexOf(n);
        bool shown = _page?.Note == n;
        if (shown) LeavePage(); else if (Two && Other.Page?.Note == n) CloseSide(Other);
        _work.CloseTab(n);
        if (shown) ShowTabAt(at);
    }

    private void CloseTabs(IEnumerable<Note> notes)
    {
        foreach (var n in notes.ToList()) CloseTab(n);
    }

    // Before the shown note is moved or deleted: what was typed goes to the store, and the window lets go of it
    private void LeavePage()
    {
        _page?.SaveNow();
        _page?.KeepPlace();
        if (_page != null) LetGoOf(_page.Editor);
        _page = null;
        Headings.Editor = null;
        Undoes(null);
    }

    /// <summary>Does something with notes that may take the shown one away, and then shows the one beside it.</summary>
    /// <param name="stay">They only go to another binder: one on the other side is still a note to read.</param>
    private void WithNotes(IEnumerable<Note> notes, Action<List<Note>> change, bool stay = false)
    {
        var list = notes.ToList();
        if (list.Count == 0) return;
        if (!stay && Two && Other.Page is { } beside && list.Contains(beside.Note)) CloseSide(Other);
        bool shown = _page != null && list.Contains(_page.Note);
        int at = shown ? _work.Tabs.IndexOf(_page!.Note) : -1;
        if (shown) LeavePage();
        change(list);
        if (shown) ShowTabAt(at);
    }

    private void Rename(Note n)
    {
        if (Dialogs.Ask(this, "Rename the note", "Name of the note. Leave it empty to use the note's first line.", n.CustomTitle ?? n.AutoTitle) is not { } title) return;
        _work.Rename(n, title == n.AutoTitle ? null : title);
        if (_page?.Note == n) ShowTitle();
    }

    // ---- Menus of notes -------------------------------------------------------------------------------------------------

    private void TabMenu(Note n)
    {
        var menu = new ContextMenu { PlacementTarget = TabList, Placement = PlacementMode.MousePoint };
        menu.Add("Rename...", () => Rename(n), keys: "F2");
        AddColors(menu.Add("Color"), n.Color, color => _work.SetColor([n], color));
        menu.Add(n.Pinned ? "Unpin in the list" : "Pin to the top of the list", () => _work.SetPinned([n], !n.Pinned));
        AddFolders(menu.Add("Move to folder"), [n]);
        AddBinders(menu.Add("Move to binder"), [n]);
        menu.Add("Duplicate", () => Show(_work.Duplicate(n)));
        menu.Add(RemindText(n), () => Desk.Remind(this, n));
        menu.Add("Open beside the other note", () => ShowBeside(n), _page != null && PaneOf(n) == null);
        AddCompare(menu, [n]);
        menu.Line();
        menu.Add("Save to a file...", () => SaveToFile(n));
        menu.Add("Print...", () => Print(n));
        menu.Add("Version history...", () => ShowHistory(n));
        menu.Line();
        menu.Add("Move to the archive", () => WithNotes([n], _work.Archive));
        menu.Add("Move to the Recycle Bin...", () => Delete([n]));
        menu.Line();
        menu.Add("Close tab", () => CloseTab(n), keys: "Ctrl+W");
        menu.Add("Close the other tabs", () => CloseTabs(_work.Tabs.Where(t => t != n)), _work.Tabs.Count > 1);
        menu.Add("Reopen closed tab", () => Do("reopen"), keys: "Ctrl+Shift+T");
        menu.IsOpen = true;
    }

    private static void AddColors(MenuItem menu, string? now, Action<string?> pick)
    {
        var none = menu.Add("None", () => pick(null), isChecked: now == null);
        foreach (var (color, name) in Workspace.Colors.Zip(new[] { "Red", "Orange", "Yellow", "Green", "Teal", "Blue", "Purple", "Pink" }))
            menu.Add(name, () => pick(color)).Icon = Dot(color, 12);
    }

    private static System.Windows.Shapes.Ellipse Dot(string? color, double size) => new() { Width = size, Height = size, Fill = (Brush)ColorConverter.One.Convert(color, typeof(Brush), null, null!) };

    // ---- How many tabs in a row -----------------------------------------------------------------------------------------

    private FrameworkElement RowsBox()
    {
        var s = _work.Settings;
        var box = new StackPanel { Width = 236 };
        box.Children.Add(new TextBlock { Text = "Tabs in each row", FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 2, 4, 6) });
        var grid = new UniformGrid { Columns = 5 };
        for (int n = 1; n <= 15; n++)
        {
            int count = n;
            var b = new ToggleButton { Content = n.ToString(), Style = (Style)FindResource("Flat"), IsChecked = s.TabsPerRow == n };
            b.Click += (_, _) => SetPerRow(count);
            grid.Children.Add(b);
        }
        box.Children.Add(grid);
        var fit = new ToggleButton { Content = "As many as fit in the window", Style = (Style)FindResource("Flat"), IsChecked = s.TabsPerRow == 0 };
        fit.Click += (_, _) => SetPerRow(0);
        box.Children.Add(fit);
        box.Children.Add(new Border { Height = 1, Background = (Brush)FindResource("App.Line"), Margin = new Thickness(4, 6, 4, 6) });
        var row = new DockPanel { Margin = new Thickness(4, 0, 0, 0) };
        var more = new Button { Content = "\uE710", Style = (Style)FindResource("FlatIcon"), FontSize = 11 };
        var fewer = new Button { Content = "\uE738", Style = (Style)FindResource("FlatIcon"), FontSize = 11 };
        var rows = new TextBlock { Text = s.TabRowsShown.ToString(), VerticalAlignment = VerticalAlignment.Center, MinWidth = 18, TextAlignment = TextAlignment.Center };
        void SetRows(int n) { s.TabRowsShown = Math.Clamp(n, 1, 12); rows.Text = s.TabRowsShown.ToString(); Changed(); }
        more.Click += (_, _) => SetRows(s.TabRowsShown + 1);
        fewer.Click += (_, _) => SetRows(s.TabRowsShown - 1);
        foreach (var e in new FrameworkElement[] { more, rows, fewer }) { DockPanel.SetDock(e, Dock.Right); row.Children.Add(e); }
        row.Children.Add(new TextBlock { Text = "Rows shown at once", VerticalAlignment = VerticalAlignment.Center });
        box.Children.Add(row);
        return Boxed(box);
    }

    private Border Boxed(UIElement content) => new() { Style = (Style)FindResource("PopupBox"), Child = content };

    public void SetPerRow(int n)
    {
        _work.Settings.TabsPerRow = n;
        _rowsPopup.IsOpen = false;
        Changed();
    }

    private void FillPerRowMenu()
    {
        PerRowMenu.Items.Clear();
        PerRowMenu.Add("As many as fit", () => SetPerRow(0), isChecked: _work.Settings.TabsPerRow == 0);
        for (int n = 2; n <= 12; n++) { int count = n; PerRowMenu.Add(n.ToString(), () => SetPerRow(count), isChecked: _work.Settings.TabsPerRow == n); }
    }

    // Scrolls to the tab of the note that is shown
    private void ShowTab() => Dispatcher.BeginInvoke(() => { if (TabList.SelectedItem is { } now) TabList.ScrollIntoView(now); }, DispatcherPriority.Loaded);
}
