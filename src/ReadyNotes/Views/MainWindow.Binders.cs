using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Services;

namespace ReadyNotes.Views;

/// <summary>A binder as the list shows it, above its folders and notes.</summary>
public sealed class BinderRow(Binder binder, int count, bool shown, bool folded, bool folds) : ListRow
{
    public Binder Binder { get; } = binder;
    public string Count { get; } = binder.IsLocked ? "" : count.ToString();
    /// <summary>A closed lock, or an open one as long as its notes can be seen.</summary>
    public string Lock { get; } = LockOf(binder);
    public static string LockOf(Binder b) => b.IsLocked ? "\uE72E" : "\uE785";
    /// <summary>Whether its tabs are the ones that are shown.</summary>
    public bool Shown { get; } = shown;
    /// <summary>In a search, the archive and the recycle bin it only says whose notes these are.</summary>
    public bool Folds { get; } = folds;
    public string Arrow { get; } = folded ? "\uE76C" : "\uE70D";
    public string Tip => !Folds ? Binder.Name : Binder.IsLocked ? $"{Binder.Name}\nLocked. Click to give its password and see its notes. Drag it up or down to move it. Right-click for more." : $"{Binder.Name}\nClick to {(Shown ? (folded ? "show" : "hide") + " its notes" : "go to its notes and tabs")} ({count}). Drag it up or down to move it. Right-click for more.";
    public override string Title => Binder.IsLocked ? $"{Binder.Name}, binder, locked" : $"{Binder.Name}, binder, {count} {(count == 1 ? "note" : "notes")}{(Folds ? folded ? ", closed" : ", open" : "")}{(Shown ? ", its tabs are shown" : "")}";
}

// The binders: sets of notes, each with tabs of its own. The list shows them all, the tabs are those of one.
public partial class MainWindow
{
    private readonly Popup _binderPopup = new() { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom };

    /// <summary>Asks for a binder's name and color; for a new one with none. No name means it was given up. (Tests answer it themselves.)</summary>
    public Func<Binder?, (string? Name, string? Color)> AskBinder { get; set; }

    private (string? Name, string? Color) AskInWindow(Binder? b)
    {
        var w = new BinderWindow(b?.Name ?? "", b == null ? Workspace.Colors.FirstOrDefault(c => _work.Binders.All(x => x.Color != c)) : b.Color, b == null) { Owner = this };
        return w.ShowDialog() == true ? (w.BinderName, w.Color) : (null, null);
    }

    private void StartBinders()
    {
        long closed = 0; // a click on the button closes what it opened, and doesn't open it again
        _binderPopup.Closed += (_, _) => closed = Environment.TickCount64;
        void Drop(FrameworkElement from, bool notes)
        {
            if (Environment.TickCount64 - closed < 250 && _binderPopup.PlacementTarget == from) return;
            _binderPopup.PlacementTarget = from;
            _binderPopup.Child = BinderBox(notes, notes ? from.ActualWidth : 0);
            _binderPopup.IsOpen = true;
        }
        BinderButton.Click += (_, _) => Drop(BinderButton, notes: false);
        BinderPick.Click += (_, _) => Drop(BinderPick, notes: true);
        BinderPick.PreviewMouseRightButtonUp += (_, e) => { MenuOf(_work.Binder); e.Handled = true; };
        BinderViewButton.Click += (_, _) =>
        {
            var menu = new ContextMenu { PlacementTarget = BinderViewButton, Placement = PlacementMode.Bottom };
            AddViews(menu);
            menu.IsOpen = true;
        };
        StartBinderTabs();
        BinderMenu.SubmenuOpened += (_, e) => { if (e.OriginalSource == BinderMenu) BinderMenu.Refill(FillBinderMenu); };
        FillBinderMenu(BinderMenu);
    }

    private void ShowBinder()
    {
        BinderName.Text = _work.Binder.Name;
        BinderDot.Fill = Dot(_work.Binder.Color, 10).Fill;
        BinderDot.Visibility = _work.Binder.Color == null ? Visibility.Collapsed : Visibility.Visible;
        (PickName.Text, PickIcon.Color) = (_work.Binder.Name, _work.Binder.Color);
        System.Windows.Automation.AutomationProperties.SetName(BinderPick, "Binder: " + _work.Binder.Name);
        ShowLocks();
        bool updating = _updating;
        _updating = true;
        BinderTabs.SelectedItem = BinderIcons.SelectedItem = _work.Binder;
        _updating = updating;
        if (BinderTabs.IsVisible || BinderIcons.IsVisible) Dispatcher.BeginInvoke(() => Picks.ScrollIntoView(_work.Binder), DispatcherPriority.Loaded);
    }

    /// <summary>Shows the tabs of another binder, with the note that was shown last. For one that is locked, the password is asked for first.</summary>
    public void SwitchTo(Binder b)
    {
        _binderPopup.IsOpen = false;
        if (!Unlocks(b)) { ShowBinder(); return; }
        if (b == _work.Binder) return;
        var tabs = _work.In(b).Where(n => n.Place == NotePlace.Notes && n.Tab != null).OrderBy(n => n.Tab).ToList();
        if (Two && Other.Page is { } beside && beside.Note == (tabs.FirstOrDefault(t => t.Id == b.ActiveNote) ?? tabs.FirstOrDefault())) { WriteIn(Other); return; }
        Enter(b);
        Show(_work.Tabs.FirstOrDefault(t => t.Id == b.ActiveNote) ?? _work.Tabs.FirstOrDefault());
    }

    private void Enter(Binder b)
    {
        LeavePage();
        _updating = true;
        _work.Switch(b);
        _updating = false;
        ShowBinder();
    }

    // ---- How the list shows them ----------------------------------------------------------------------------------------

    private BinderView _view;

    /// <summary>Whether the list has only the notes of the binder that is shown, beside the tabs, the menu or the icons. A search, the archive and the bin have those of all.</summary>
    private bool OneBinder => CanArrange && _view != BinderView.List;

    private void AddViews(ItemsControl menu)
    {
        foreach (var (view, name) in new[] { (BinderView.List, "All in one list"), (BinderView.Tabs, "Tabs"), (BinderView.Menu, "Drop-down menu"), (BinderView.Icons, "Icons beside the notes") })
            menu.Add(name, () => Do("binders" + (int)view), isChecked: view == _view);
    }

    private void ShowStrip()
    {
        BinderViewButton.Visibility = _place == NotePlace.Notes ? Visibility.Visible : Visibility.Collapsed;
        BinderViewButton.ToolTip = "How the binders are shown: " + _view switch { BinderView.Tabs => "tabs", BinderView.Menu => "drop-down menu", BinderView.Icons => "icons beside the notes", _ => "all in one list" } + ". Click to change it.";
        BinderViewShape.Data = (Geometry)FindResource("BindersIn" + _view);
        BinderStrip.Visibility = OneBinder && _view != BinderView.Icons ? Visibility.Visible : Visibility.Collapsed;
        BinderColumn.Visibility = OneBinder && _view == BinderView.Icons ? Visibility.Visible : Visibility.Collapsed;
        // While something is dragged over the menu, it shows the binders to drop it on
        bool tabs = _view == BinderView.Tabs || _spread;
        BinderTabScroll.Visibility = tabs ? Visibility.Visible : Visibility.Collapsed;
        BinderPickBox.Visibility = tabs ? Visibility.Collapsed : Visibility.Visible;
    }

    // ---- The tabs above the list, and the icons beside it -----------------------------------------------------------------

    private bool _spread;
    private Binder? _tabDown;

    // What the binders are picked from now, and the part of the window that is for it
    private ListBox Picks => _view == BinderView.Icons ? BinderIcons : BinderTabs;
    private FrameworkElement Strip => _view == BinderView.Icons ? BinderColumn : BinderStrip;
    private Rect StripBox => new(Strip.TranslatePoint(new Point(), NoteList), Strip.RenderSize);

    private void StartBinderTabs()
    {
        foreach (var picks in new[] { BinderTabs, BinderIcons }) StartPicks(picks);
        _namesTimer.Tick += (_, _) => ShowNames(BinderIcons.IsMouseOver);
        BinderIcons.MouseMove += (_, e) =>
        {
            if (BinderIcons.Tag != null || _namesTimer.IsEnabled || _grip != null || IsDragging || TabAt(e.OriginalSource) is not { } b || b == _justPicked) return;
            _justPicked = null;
            if (NamesAfter == TimeSpan.Zero) { ShowNames(true); return; }
            _namesTimer.Interval = NamesAfter;
            _namesTimer.Start();
        };
        BinderIcons.MouseLeave += (_, _) => { _justPicked = null; ShowNames(false); };
    }

    /// <summary>How long the mouse is on an icon before the names of all binders appear, so that they don't when it only passes. (Tests don't wait.)</summary>
    public TimeSpan NamesAfter { get; set; } = TimeSpan.FromMilliseconds(120);
    private readonly DispatcherTimer _namesTimer = new(DispatcherPriority.Input);
    // The names go when a binder is picked, so that its notes can be seen, and come back at another icon or the next time the mouse comes
    private Binder? _justPicked;

    private void ShowNames(bool on)
    {
        _namesTimer.Stop();
        BinderIcons.Tag = on ? "names" : null;
        BinderNamesBack.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    private void StartPicks(ListBox picks)
    {
        picks.ItemsSource = _work.Binders;
        picks.SelectionChanged += (_, _) => { if (!_updating && picks.SelectedItem is Binder b) SwitchTo(b); }; // from a screen reader
        picks.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _tabDown = null;
            if (TabAt(e.OriginalSource) is not { } b) return;
            e.Handled = true; // it is shown when the button is let go of: until then it can be dragged
            if (e.ClickCount == 2) { ChangeBinder(b); return; }
            _tabDown = b;
            GripTab(b, MouseAt(e));
        };
        picks.PreviewMouseLeftButtonUp += (_, e) => { var b = _tabDown; _tabDown = null; if (b == null || TabAt(e.OriginalSource) != b) return; _justPicked = b; ShowNames(false); SwitchTo(b); };
        picks.PreviewMouseRightButtonDown += (_, e) => e.Handled = true;
        picks.PreviewMouseRightButtonUp += (_, e) => { if (TabAt(e.OriginalSource) is { } b) { MenuOf(b); e.Handled = true; } };
    }

    private static Binder? TabAt(object source)
    {
        for (var e = source as DependencyObject; e != null; e = e is Visual ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e))
            if (e is ListBoxItem item) return item.DataContext as Binder;
        return null;
    }

    // Each tab or icon and where it is, measured from the corner of the list like the mouse
    private List<(Binder Binder, Rect Box)> TabBoxes() =>
        [.. _work.Binders.Select(b => (b, Picks.ItemContainerGenerator.ContainerFromItem(b) as FrameworkElement)).Where(t => t.Item2 is { ActualWidth: > 0 }).Select(t => (t.b, new Rect(t.Item2!.TranslatePoint(new Point(), NoteList), t.Item2.RenderSize)))];

    private bool OverStrip(Point at) => Strip.IsVisible && StripBox.Contains(at);

    // ---- In the list ----------------------------------------------------------------------------------------------------

    private bool IsFolded(Binder b) => _view == BinderView.List && (b.IsLocked || _work.Settings.Folded.Contains(b.Id));

    private void Fold(Binder b, bool folded)
    {
        if (b.IsLocked || folded == IsFolded(b)) return;
        if (folded) _work.Settings.Folded.Add(b.Id); else _work.Settings.Folded.Remove(b.Id);
        _work.SaveSettings();
        RefreshList();
    }

    // The arrow opens and closes a binder. Its name does too, and first goes to it when another one is shown.
    private void ClickBinder(Binder b, bool arrow)
    {
        if (!CanArrange && !b.IsLocked) { MarkShown(); return; }
        if (b.IsLocked)
        {
            if (!Unlocks(b)) { MarkShown(); return; }
            Fold(b, false);
            SwitchTo(b);
            return;
        }
        if (arrow || b == _work.Binder) { Fold(b, !IsFolded(b)); return; }
        Fold(b, false);
        SwitchTo(b);
    }

    private static bool IsArrow(object source)
    {
        for (var e = source as DependencyObject; e is not (null or ListBoxItem); e = e is Visual ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e))
            if (e is FrameworkElement { Tag: "arrow" }) return true;
        return false;
    }

    // Before something new comes: the list shows the binders, and this one open
    private void ShowInList(Binder b)
    {
        if (SearchBox.Text.Length > 0) SearchBox.Text = "";
        if (_place != NotePlace.Notes) ShowPlace(NotePlace.Notes);
        Fold(b, false);
        if (OneBinder) SwitchTo(b);
    }

    private void MenuOf(Binder b)
    {
        var menu = new ContextMenu { PlacementTarget = NoteList, Placement = PlacementMode.MousePoint };
        if (b != _work.Binder) menu.Add("Go to this binder", () => SwitchTo(b), keys: _work.Binders.IndexOf(b) is < 9 and var at ? $"Alt+{at + 1}" : null);
        if (CanArrange && !b.IsLocked)
        {
            if (!OneBinder) menu.Add(IsFolded(b) ? "Show its notes" : "Hide its notes", () => Fold(b, !IsFolded(b)));
            menu.Add("New note in this binder", () => { ShowInList(b); Show(_work.NewNote(binder: b)); });
            menu.Add("New folder in this binder...", () => NewFolder([], binder: b));
        }
        bool rows = !OneBinder, across = _view == BinderView.Tabs && OneBinder; // the keys are for a row of the list
        menu.Add("Change name and color...", () => ChangeBinder(b), keys: rows ? "F2" : null);
        AddLocks(menu, b);
        menu.Line();
        if (CanArrange)
        {
            int place = _work.Binders.IndexOf(b);
            menu.Add(across ? "Move left" : "Move up", () => _work.MoveBinder(b, -1), place > 0, keys: rows ? "Alt+Up" : null);
            menu.Add(across ? "Move right" : "Move down", () => _work.MoveBinder(b, 1), place < _work.Binders.Count - 1, keys: rows ? "Alt+Down" : null);
            menu.Line();
            menu.Add("Remove the binder (its notes stay)...", () => RemoveBinder(b), _work.Binders.Count > 1, keys: rows ? "Del" : null);
            menu.Line();
            AddViews(menu.Add("Show the binders as"));
        }
        if (_place == NotePlace.Bin) menu.Add("Delete its notes in the Recycle Bin for good...", () => DeleteForGood([.. _work.In(b).Where(n => n.Place == NotePlace.Bin)]));
        menu.IsOpen = true;
    }

    private void AddBinders(MenuItem menu, List<Note> notes)
    {
        foreach (var b in _work.Binders)
            menu.Add(MenuHelp.Plain(b.Name), () => MoveTo(notes, b), notes.Any(n => n.BinderId != b.Id)).Icon = Dot(b.Color, 10);
        menu.Line();
        menu.Add("New binder...", () => { if (AskBinder(null) is ({ } name, var color)) MoveTo(notes, _work.NewBinder(name, color)); });
    }

    private void MoveTo(List<Note> notes, Binder b) { if (Unlocks(b)) Moving(notes, b, () => _work.MoveTo(notes, b)); }

    // Does something that takes notes to a binder. When the one that is shown leaves its tabs, the one beside it is shown.
    private void Moving(IEnumerable<Note> notes, Binder to, Action change)
    {
        var away = notes.Where(n => n.BinderId != to.Id).ToList();
        if (away.Count > 0) WithNotes(away, _ => change(), stay: true); else change();
    }

    // ---- The button beside the tabs, and the menu ------------------------------------------------------------------------

    // The binders to pick from, with how many tabs or notes each has
    private FrameworkElement BinderBox(bool notes, double width)
    {
        var box = new StackPanel { MinWidth = Math.Max(220, width - 14) };
        int at = 0;
        foreach (var b in _work.Binders)
        {
            at++;
            var line = new DockPanel();
            var dot = Dot(b.Color, 10);
            dot.Margin = new Thickness(2, 1, 9, 0);
            line.Children.Add(dot);
            int count = _work.In(b).Count(n => n.Place == NotePlace.Notes && (notes || n.Tab != null));
            var hint = new TextBlock { Text = $"{(b.IsLocked ? "locked" : $"{count} {(notes ? "note" : "tab")}{(count == 1 ? "" : "s")}")}{(at <= 9 ? $"   Alt+{at}" : "")}", Style = (Style)FindResource("Dim"), Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(hint, Dock.Right);
            line.Children.Add(hint);
            line.Children.Add(new TextBlock { Text = b.Name, MaxWidth = 260, TextTrimming = TextTrimming.CharacterEllipsis });
            var button = new ToggleButton { Content = line, Style = (Style)FindResource("Flat"), HorizontalContentAlignment = HorizontalAlignment.Stretch, IsChecked = b == _work.Binder };
            System.Windows.Automation.AutomationProperties.SetName(button, b.Name);
            button.Click += (_, _) => { _binderPopup.IsOpen = false; SwitchTo(b); };
            box.Children.Add(button);
        }
        box.Children.Add(new Border { Height = 1, Background = (Brush)FindResource("App.Line"), Margin = new Thickness(4) });
        void Link(string text, Action click)
        {
            var button = new Button { Content = text, Style = (Style)FindResource("Flat"), HorizontalContentAlignment = HorizontalAlignment.Left };
            button.Click += (_, _) => { _binderPopup.IsOpen = false; click(); };
            box.Children.Add(button);
        }
        Link("New binder...", NewBinder);
        Link("Change this binder...", () => ChangeBinder(_work.Binder));
        if (_work.Binder.HasPassword && !_work.Binder.IsLocked) Link("Lock this binder now", () => LockNow(_work.Binder));
        if (_work.Binders.Count > 1) Link("Remove this binder...", () => RemoveBinder(_work.Binder));
        return Boxed(box);
    }

    private void FillBinderMenu(ItemsControl menu)
    {
        int at = 0;
        foreach (var b in _work.Binders)
        {
            var item = menu.Add(MenuHelp.Plain(b.Name) + (b.IsLocked ? " (locked)" : ""), () => SwitchTo(b), isChecked: b == _work.Binder, keys: ++at <= 9 ? $"Alt+{at}" : null);
            if (b != _work.Binder) item.Icon = Dot(b.Color, 10);
        }
        menu.Line();
        menu.Add("_New binder...", NewBinder);
        menu.Add("_Change this binder...", () => ChangeBinder(_work.Binder));
        menu.Add("Move _up in the list", () => _work.MoveBinder(_work.Binder, -1), _work.Binders.IndexOf(_work.Binder) > 0);
        menu.Add("Move _down in the list", () => _work.MoveBinder(_work.Binder, 1), _work.Binders.IndexOf(_work.Binder) < _work.Binders.Count - 1);
        menu.Add("_Remove this binder...", () => RemoveBinder(_work.Binder), _work.Binders.Count > 1);
        AddLocks(menu, _work.Binder);
    }

    // ---- New ones, and changing them -------------------------------------------------------------------------------------

    private void NewBinder()
    {
        if (AskBinder(null) is not ({ } name, var color)) return;
        var b = _work.NewBinder(name, color);
        ShowInList(b);
        SwitchTo(b);
        Show(_work.NewNote()); // it starts with a note to write in
        if (!OneBinder && Rows().LastOrDefault() is { } last) NoteList.ScrollIntoView(last);
    }

    private void ChangeBinder(Binder b)
    {
        if (AskBinder(b) is not ({ } name, var color)) return;
        _work.ChangeBinder(b, name, color);
        ShowBinder();
    }

    private void RemoveBinder(Binder b)
    {
        if (_work.Binders.Count < 2 || !Unlocks(b)) return;
        var to = _work.Binders.First(x => x != b);
        int count = _work.In(b).Count();
        if (count > 0)
        {
            var w = new PickWindow("Remove the binder", $"\"{b.Name}\" has {count} {(count == 1 ? "note" : "notes")}, counting the archive and the Recycle Bin. No note is deleted: they all move to the binder you pick here.{(b.HasPassword ? " The password of this one doesn't go with them." : "")}", _work.Binders.Where(x => x != b).ToList(), "Remove the binder") { Owner = this };
            if (w.ShowDialog() != true || w.Picked is not { } picked || !Unlocks(picked)) return;
            to = picked;
        }
        else if (!Sure("Remove the binder", $"Remove the empty binder \"{b.Name}\"?", "Remove")) return;
        bool shown = b == _work.Binder;
        if (shown) LeavePage();
        _updating = true;
        _work.RemoveBinder(b, to);
        _updating = false;
        if (!shown) return;
        ShowBinder();
        Show(_work.Tabs.FirstOrDefault(t => t.Id == _work.Binder.ActiveNote) ?? _work.Tabs.FirstOrDefault());
    }
}
