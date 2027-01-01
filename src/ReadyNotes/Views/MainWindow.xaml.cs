using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ReadyNotes.Controls;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Editing;
using ReadyNotes.Services;

namespace ReadyNotes.Views;

public partial class MainWindow : Window
{
    private readonly Workspace _work;
    private readonly DispatcherTimer _tick;
    private TabRowsPanel? _tabPanel;
    private bool _updating;
    private bool _failing;

    /// <summary>What the app has on the desktop.</summary>
    public Desk Desk { get; }
    /// <summary>Whether the app goes on without the window when that is closed.</summary>
    public Func<bool>? StaysBehind { get; set; }
    private bool _exiting;

    public MainWindow(Workspace work, Desk? desk = null, Updates? updates = null)
    {
        Desk = desk ?? new Desk(work);
        Updates = updates ?? new Updates(work);
        CompactMenus.Start();
        Documents.NoteFormat.NamedColors = Inks;
        _work = work;
        _view = work.Settings.BinderView;
        InitializeComponent();
        SourceInitialized += (_, _) => Theme.Frame(this);
        Sure = (title, text, yes) => Dialogs.Confirm(this, title, text, yes);
        AskBinder = AskInWindow;
        AskName = (title, text, value) => Dialogs.Ask(this, title, text, value);
        AskFolders = w => { w.Owner = this; w.ShowDialog(); };
        AskWhere = (files, tab) => new BringInWindow(files, tab) { Owner = this } is var w && w.ShowDialog() == true ? w.Choice : BringIn.Cancel;
        AskNote = AskNoteInWindow;
        AskUnlock = AskUnlockInWindow;
        AskPassword = AskPasswordInWindow;
        TellOfBackups = (b, count) => new OldBackupsWindow(b.Name, count, _work.Settings.BackupFolderOrUsual) { Owner = this }.ShowDialog();
        Unused = () => TimeSpan.FromMilliseconds(Environment.TickCount64 - _used);
        Place();

        AddHandler(MenuItem.ClickEvent, new RoutedEventHandler((_, e) => { if (e.OriginalSource is MenuItem { Tag: string tag } m && m.IsDescendantOfMenu(MainMenu)) Do(tag); }));
        AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, e) =>
        {
            if (e.OriginalSource is not ButtonBase { Tag: string tag } b) return;
            if (tag == "close" && b.DataContext is Note n) { CloseTab(n); e.Handled = true; return; }
            if (tag == "binrow" && b.DataContext is NoteRow row) { Delete([row.Note]); e.Handled = true; return; }
            if (Mouse.Captured == MainMenu) Mouse.Capture(null); // a menu that was open is done
            Do(tag);
            UpdateToolbar(); // a toggle shows what is so, not that it was clicked
        }));

        StartSides();
        StartTabs();
        StartToolbar();
        StartList();
        StartFind();
        StartFiles();
        StartStickies();
        StartSpaces();
        StartStickers();
        StartDesk();
        StartLocks();
        StartUpdates();
        ApplyLayout();

        _work.PageChanged += p => { _savedPending = true; ShowSaving(); if (p == _page) { ShowTitle(); UpdateCount(); FindAgain(); } RefreshListSoon(); };
        _work.PageFailed += e => ShowSaveProblem(e);
        _work.NotesChanged += () => { ShowTitle(); RefreshList(); ShowLocks(); };
        _work.Store.Saved += (_, at) => Dispatcher.BeginInvoke(() => ShowSaved(at), DispatcherPriority.Background);
        _work.Store.Failed += e => Dispatcher.BeginInvoke(() => ShowSaveProblem(e));

        _tick = new DispatcherTimer(TimeSpan.FromSeconds(20), DispatcherPriority.Background, (_, _) => Tick(), Dispatcher);
        ShowBinder();
        if (!ShowSidesAgain()) Show(_work.Tabs.FirstOrDefault(t => t.Id == _work.Binder.ActiveNote) ?? _work.Tabs.FirstOrDefault());
        RefreshList();
        ShowBackupState();
    }

    public NotePage? Page => _page;
    public Workspace Work => _work;
    private NoteEditor? Editor => _page?.Editor;
    /// <summary>The note that is shown, when it can be written in.</summary>
    private NoteEditor? Writable => _page is { Editor.IsReadOnly: false } p ? p.Editor : null;

    // ---- The window -----------------------------------------------------------------------------------------------------

    private void Place()
    {
        var s = _work.Settings;
        if (s.Window is not [var x, var y, var w, var h] || w < 200 || h < 200) { WindowStartupLocation = WindowStartupLocation.CenterScreen; return; }
        // Only where a screen still is
        var screens = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (!screens.IntersectsWith(new Rect(x + 40, y, Math.Max(1, w - 80), 30))) { WindowStartupLocation = WindowStartupLocation.CenterScreen; return; }
        (WindowStartupLocation, Left, Top, Width, Height) = (WindowStartupLocation.Manual, x, y, w, h);
        if (s.Maximized) WindowState = WindowState.Maximized;
    }

    private void KeepPlace()
    {
        var s = _work.Settings;
        var b = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        if (!b.IsEmpty && double.IsFinite(b.X) && double.IsFinite(b.Y)) s.Window = [b.X, b.Y, b.Width, b.Height];
        s.Maximized = WindowState == WindowState.Maximized;
        if (ListPane.IsVisible) s.ListWidth = ListColumn.ActualWidth;
        if (Headings.IsVisible) s.HeadingsWidth = HeadingsColumn.ActualWidth;
        KeepShare();
        _work.SaveSettings();
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        _work.SaveAll();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;
        KeepPlace();
        if (SaveEverything())
        {
            _work.LockAll(); // whoever opens the window again has to give the password
            if (_exiting || StaysBehind?.Invoke() != true) return;
            e.Cancel = true;
            Hide();
            return;
        }
        _exiting = false;
        e.Cancel = MessageBox.Show(this, "Some of what you typed couldn't be written to the disk yet. Close anyway and lose it?\n\nIf the disk is full, make some room and try again.", "Ready Notes",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes;
    }

    /// <summary>Writes whatever isn't on the disk yet and waits until it is.</summary>
    public bool SaveEverything()
    {
        _work.SaveAll();
        return _work.Store.Flush();
    }

    public void ComeToFront()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Editor?.Focus();
    }

    private void ApplyLayout()
    {
        var s = _work.Settings;
        ToolbarBox.Visibility = s.ShowToolbar ? Visibility.Visible : Visibility.Collapsed;
        TabBar.Visibility = s.ShowTabs ? Visibility.Visible : Visibility.Collapsed;
        var list = s.ShowList ? Visibility.Visible : Visibility.Collapsed;
        if (!s.ShowList && ListPane.IsVisible && ListColumn.ActualWidth > 0) s.ListWidth = ListColumn.ActualWidth;
        ListPane.Visibility = ListSplitter.Visibility = ListLine.Visibility = list;
        ListColumn.MinWidth = s.ShowList ? 180 : 0;
        ListColumn.Width = s.ShowList ? new GridLength(s.ListWidth) : new GridLength(0);
        if (Headings.IsVisible && HeadingsColumn.ActualWidth > 0) s.HeadingsWidth = HeadingsColumn.ActualWidth;
        Headings.Visibility = HeadingsSplitter.Visibility = HeadingsLine.Visibility = Shown(s.ShowHeadings);
        HeadingsColumn.MinWidth = s.ShowHeadings ? 120 : 0;
        HeadingsColumn.Width = new GridLength(s.ShowHeadings ? s.HeadingsWidth : 0);
        HeadingsItem.IsChecked = s.ShowHeadings;
        HeadingsButton.IsChecked = s.ShowHeadings;
        _first.Spaces.Carries = _second.Spaces.Carries = s.PiecesGoAlong;
        Topmost = s.OnTop;
        PinButton.IsChecked = s.OnTop;
        PinButton.Content = s.OnTop ? "\uE840" : "\uE718";
        PinButton.ToolTip = s.OnTop ? "On top of other windows. Click to let others cover it." : "Keep on top of other windows";
        TabScroll.MaxHeight = s.TabRowsShown * 35 + 1;
        if (_tabPanel != null) _tabPanel.PerRow = s.TabsPerRow;
        WrapItem.IsChecked = s.WordWrap;
        WrapButton.IsChecked = s.WordWrap;
        (WrapOnShape.Visibility, WrapOffShape.Visibility) = (Shown(s.WordWrap), Shown(!s.WordWrap));
        WrapButton.ToolTip = s.WordWrap ? "Word wrap is on. Click to turn it off (Alt+Z)" : "Word wrap is off. Click to turn it on (Alt+Z)";
        LinesItem.IsChecked = s.LineNumbers;
        DotsItem.IsChecked = s.LineDots;
        DotsItem.IsEnabled = s.LineNumbers; // they are beside the numbers
        MarkLine.Visibility = MarkItem.Visibility = NextMarkItem.Visibility = s.LineDots ? Visibility.Visible : Visibility.Collapsed;
        PagesItem.IsChecked = s.ShowPages;
        ListItemShown.IsChecked = s.ShowList;
        ToolbarItem.IsChecked = s.ShowToolbar;
        TabsItem.IsChecked = s.ShowTabs;
        OnTopItem.IsChecked = s.OnTop;
        SpellItem.IsChecked = s.SpellCheck;
        foreach (var m in BinderViewMenu.Items.OfType<MenuItem>()) m.IsChecked = (string)m.Tag == "binders" + (int)s.BinderView;
        if (_view != s.BinderView) { _view = s.BinderView; RefreshList(); }
        foreach (var m in ThemeMenu.Items.OfType<MenuItem>()) m.IsChecked = (string)m.Tag == "theme" + (int)s.Theme;
        ZoomButton.Content = $"{s.Zoom:P0}";
        FillPerRowMenu();
    }

    private void Changed()
    {
        _work.SaveSettings();
        _work.DressAll();
        foreach (var side in Sides) side.PostIts.Dress();
        Desk.Dress();
        ApplyLayout();
        UpdateToolbar();
    }

    // ---- What is saved --------------------------------------------------------------------------------------------------

    private bool _savedPending;

    private void ShowSaving()
    {
        if (_failing) return;
        // Usually it is saved before this could be read, so it only shows when it takes longer
        Dispatcher.BeginInvoke(async () =>
        {
            await Task.Delay(400);
            if (_savedPending && !_failing) SavedText.Text = "Saving…";
        });
    }

    private void ShowSaved(DateTime at)
    {
        if (_work.Store.HasWaiting) return;
        _savedPending = _failing = false;
        SavedText.Text = $"Saved {at:T}";
        SavedDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "App.Good");
        SavedText.SetResourceReference(TextBlock.ForegroundProperty, "App.Dim");
        SavedText.ToolTip = "Everything is on the disk. It is saved as you type.";
    }

    private void ShowSaveProblem(Exception e)
    {
        _failing = true;
        SavedText.Text = "Not saved: " + (e is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 13 } ? "the disk is full" : e.Message) + " Trying again…";
        SavedDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "App.Bad");
        SavedText.SetResourceReference(TextBlock.ForegroundProperty, "App.Bad");
    }

    private void UpdateCount()
    {
        if (_page == null) { CountText.Text = ""; return; }
        var text = _page.Note.Text;
        var selected = Editor!.Selection.IsEmpty ? null : Editor.Selection.Text;
        int pages = Editor.PageStarts.Count + 1;
        CountText.Text = (Editor.Paged ? $"{pages:N0} {(pages == 1 ? "page" : "pages")}, " : "") + (selected == null ? $"{Words(text):N0} words, {Characters(text):N0} characters" : $"{Words(selected):N0} of {Words(text):N0} words, {Characters(selected):N0} of {Characters(text):N0} characters");
    }

    public static int Words(string text)
    {
        int n = 0;
        bool inside = false;
        foreach (char c in text)
        {
            bool word = char.IsLetterOrDigit(c) || inside && c is '\'' or '’' or '-' or '_';
            if (word && !inside) n++;
            inside = word;
        }
        return n;
    }

    private static int Characters(string text) => text.Count(c => c is not ('\n' or '\r'));

    // ---- What is shown --------------------------------------------------------------------------------------------------

    /// <summary>Shows a note: in its tab, or only to read when it is in the archive or the recycle bin.</summary>
    public void Show(Note? n)
    {
        if (n != null && Two && Other.Page?.Note == n) // it is there already, on the other side
        {
            var before = _pane;
            WriteIn(Other);
            if (before.Page == null) CloseSide(before);
            _work.Opened(n);
            return;
        }
        var side = _pane;
        if (_page != null)
        {
            _page.SaveNow();
            if (!_page.Editor.IsReadOnly && _work.Find(_page.Note.Id) != null && _page.KeepPlace()) _work.Store.SaveNote(_page.Note);
            LetGoOf(_page.Editor);
        }
        if (n != null && n.BinderId != _work.Binder.Id) Enter(_work.BinderOf(n)); // its tab is among those of its binder
        bool tab = n is { Place: NotePlace.Notes };
        if (tab) _work.OpenTab(n!);
        _page = n == null ? null : tab ? _work.PageOf(n) : new NotePage(n, _work.Store, _work.LookOf(n));
        if (_page != null)
        {
            var e = _page.Editor;
            if (!tab) { _work.Dress(_page); e.IsReadOnly = true; e.SpellCheck.IsEnabled = false; }
            e.SelectionChanged += EditorSelectionChanged;
            e.TextChanged += EditorTextChanged;
            e.PreviewMouseWheel += EditorWheel;
            e.ContextMenu ??= new ContextMenu();
            e.ContextMenuOpening += EditorMenuOpening;
            e.GutterMenu += GutterMenu;
            e.PagesCounted += UpdateCount;
            Undoes(e);
            System.Windows.Automation.AutomationProperties.SetName(e, "Note");
            e.NoteWanted += GoToLink;
            e.NoteLinkTyped += LinkTyped;
            e.NameOfNote ??= NameOfNote;
            side.Host.Content = e;
            e.StickyBack += StickyBack;
            PostIts.Editor = Spaces.Editor = Stamps.Editor = e;
            // Back to where it was left, once it is laid out
            var (caret, scroll) = (n!.Caret, n.Scroll);
            if (!e.IsLoaded || e.CaretOffset <= 2) e.CaretOffset = caret;
            Dispatcher.BeginInvoke(() =>
            {
                if (side.Page?.Editor != e) return;
                e.ScrollToVerticalOffset(scroll);
                if (side == _pane && IsActive && !SearchBox.IsKeyboardFocused && !FindBox.IsKeyboardFocused) e.Focus();
            }, DispatcherPriority.Loaded);
            if (tab) e.Focus();
        }
        else { side.Host.Content = null; PostIts.Editor = Spaces.Editor = Stamps.Editor = null; Undoes(null); }
        if (n != null) { _seen.Remove(n.Id); _seen.Insert(0, n.Id); if (_seen.Count > 30) _seen.RemoveAt(30); _work.Opened(n); }
        ShowAround();
    }

    // What the window shows about the note that is written in: its tab, its row in the list, the toolbar, the headings
    private void ShowAround()
    {
        var n = _page?.Note;
        bool tab = n is { Place: NotePlace.Notes };
        if (n != null && n.BinderId != _work.Binder.Id)
        {
            _updating = true;
            _work.Switch(_work.BinderOf(n));
            _updating = false;
            ShowBinder();
        }
        Undoes(Editor);
        FollowSticky();
        Headings.Editor = Editor;
        KeepSides();

        ShowLocks();
        Banner.Visibility = _page != null && !tab ? Visibility.Visible : Visibility.Collapsed;
        if (n is { Place: NotePlace.Archive }) { BannerText.Text = "This note is in the archive. Restore it to write in it."; BannerDelete.Visibility = Visibility.Collapsed; }
        if (n is { Place: NotePlace.Bin }) { BannerText.Text = "This note is in the Recycle Bin."; BannerDelete.Visibility = Visibility.Visible; }

        if (tab && _work.Binder.ActiveNote != n!.Id) { _work.Binder.ActiveNote = n.Id; _work.Store.SaveBinder(_work.Binder); }
        _updating = true;
        TabList.SelectedItem = tab ? n : null;
        _updating = false;
        if (tab) ShowTab();
        ShowTitle();
        UpdateCount();
        UpdateToolbar();
        MarkShown();
        if (FindBar.IsVisible) FindAll();
    }

    private void LetGoOf(NoteEditor e)
    {
        e.SelectionChanged -= EditorSelectionChanged;
        e.TextChanged -= EditorTextChanged;
        e.PreviewMouseWheel -= EditorWheel;
        e.ContextMenuOpening -= EditorMenuOpening;
        e.GutterMenu -= GutterMenu;
        e.PagesCounted -= UpdateCount;
        e.StickyBack -= StickyBack;
        e.NoteWanted -= GoToLink;
        e.NoteLinkTyped -= LinkTyped;
    }

    private void LinkTyped(NoteEditor e) => LinkToNote(e, typed: true);

    // Undo and redo ask this note whether there is something to undo. On their own the buttons would ask themselves.
    private void Undoes(Control? e)
    {
        UndoButton.CommandTarget = RedoButton.CommandTarget = UndoItem.CommandTarget = RedoItem.CommandTarget = e;
        CommandManager.InvalidateRequerySuggested();
    }

    // They follow what is written at once, not only when a key is let go of
    private void EditorTextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender == Editor && sender is NoteEditor editor && (editor.CanUndo != UndoButton.IsEnabled || editor.CanRedo != RedoButton.IsEnabled)) CommandManager.InvalidateRequerySuggested();
    }

    private void ShowTitle()
    {
        Title = _page == null ? "Ready Notes" : $"{_page.Note.Title} - Ready Notes";
        foreach (var side in Sides) if (side.Page is { } p) p.Editor.Title = p.Note.Title;
        ShowHeads();
        ShowReminder();
    }

    private void EditorSelectionChanged(object sender, RoutedEventArgs e) { if (sender == Editor) { UpdateToolbar(); UpdateCount(); } }

    private void Tick()
    {
        foreach (var side in Sides) if (side.Page is { Editor.IsReadOnly: false } p && p.KeepPlace()) _work.Store.SaveNote(p.Note);
        CheckBackup();
        LockUnused();
    }

    // ---- Commands -------------------------------------------------------------------------------------------------------

    /// <summary>Does what a menu item, button or key stands for.</summary>
    public void Do(string command)
    {
        if (DoOnSticky(command) || DoOnSpace(command)) return;
        var s = _work.Settings;
        switch (command)
        {
            case "new" or "newnote" or "newfolder" or "import" when !Unlocks(_work.Binder): break;
            case "unlock": Unlocks(_work.Binder); break;
            case "new": Show(_work.NewNote()); break;
            case "newnote": // from the list, so the list shows it
                ShowInList(_work.Binder);
                Show(_work.NewNote());
                break;
            case "close": if (_page is { } p && _work.Tabs.Contains(p.Note)) CloseTab(p.Note); break;
            case "reopen": if (_work.Reopen() is { } again) Show(again); break;
            case "exit": _exiting = true; Close(); _exiting = false; break;
            case "import": Import(); break;
            case "bin": if (_page is { Note.Place: not NotePlace.Bin } open) Delete([open.Note]); break;
            case "save": SaveToFile(); break;
            case "savepdf": SaveToFile(kind: ".pdf"); break;
            case "saveword": SaveToFile(kind: ".docx"); break;
            case "saveall": SaveAllToFiles(); break;
            case "backup": BackUpNow(); break;
            case "restore": RestoreBackup(); break;
            case "print": Print(); break;

            case "pastetext": Writable?.PasteText(); break;
            case "pastemd": Writable?.PasteMarkdown(); break;
            case "find": OpenFind(false); break;
            case "replace": OpenFind(true); break;
            case "search": OpenSearch(); break;
            case "findnext": GoToMatch(1); break;
            case "findprevious": GoToMatch(-1); break;
            case "findclose": CloseFind(); break;
            case "replaceone": ReplaceOne(); break;
            case "replaceall": ReplaceAll(); break;

            case "wrap": s.WordWrap = !s.WordWrap; Changed(); break;
            case "linenumbers": s.LineNumbers = !s.LineNumbers; Changed(); break;
            case "linedots": s.LineDots = !s.LineDots; Changed(); break;
            case "pages": s.ShowPages = !s.ShowPages; Changed(); UpdateCount(); break;
            case "pagesetup": SetUpPages(); break;
            case "defaults": SetDefaults(); break;
            case "postit": AddSticky(); break;
            case "sticker": PickSticker(); break;
            case "remind": if (_page is { } about) Desk.Remind(this, about.Note); break;
            case "reminders": new RemindersWindow(_work, Desk) { Owner = this }.ShowDialog(); break;
            case "deskfront": Desk.BringToFront(); break;
            case "mark" or "nextmark" when !s.LineDots: break;
            case "mark": if (Writable is { } marking) { ShowNumbers(); marking.UpdateLayout(); marking.ToggleMark(marking.RowHere); } break;
            case "nextmark": if (Editor is { } marks) { ShowNumbers(); marks.GoToNextMark(); } break;
            case "spell": s.SpellCheck = !s.SpellCheck; Changed(); break;
            case "headings": s.ShowHeadings = !s.ShowHeadings; Changed(); break;
            case "beside": if (Two) CloseSide(Other); else if (_page != null) ShowBeside(NoteForSide()); Arrange(); break;
            case "list": s.ShowList = !s.ShowList; Changed(); break;
            case "newfolder": NewFolder([]); break;
            case "newbinder": NewBinder(); break;
            case "tabs": s.ShowTabs = !s.ShowTabs; Changed(); ShowTab(); break;
            case "toolbar": s.ShowToolbar = !s.ShowToolbar; Changed(); break;
            case "ontop": s.OnTop = !s.OnTop; Changed(); break;
            case ['t', 'h', 'e', 'm', 'e', >= '0' and <= '9']: s.Theme = (AppTheme)(command[5] - '0'); Theme.Use(s.Theme); Changed(); break;
            case ['b', 'i', 'n', 'd', 'e', 'r', 's', >= '0' and <= '3']: s.BinderView = (BinderView)(command[7] - '0'); Changed(); break;
            case "zoomin": SetZoom(s.Zoom + 0.1); break;
            case "zoomout": SetZoom(s.Zoom - 0.1); break;
            case "zoom0": SetZoom(1); break;

            case "words": new WordsWindow(_work.Words) { Owner = this }.ShowDialog(); break;
            case "history": ShowHistory(); break;
            case "compare": Compare(); break;
            case "logs": new LogsWindow(_work) { Owner = this }.ShowDialog(); break;
            case "savelogs": LogsWindow.SaveLogs(this, _work); break;
            case "settings": OpenSettings(null); break;
            case "backupsettings": OpenSettings("Backup"); break;
            case "keys": new KeysWindow { Owner = this }.ShowDialog(); break;
            case "updatesettings": OpenSettings("Updates"); break;
            case "updates": _ = Updates.Check(); OpenSettings("Updates"); break;
            case "github": Browse(Updates.Repository); break;
            case "report": ReportProblem(this); break;
            case "about": Dialogs.Tell(this, "About Ready Notes", $"Ready Notes {Log.Version}\n\nNotes in tabs that save themselves as you type.\n\nYour notes are in one file on this PC:\n{_work.Store.FilePath}\n\nMade by seenixh, with Claude.\n{Updates.Repository}"); break;

            case "restoreshown": if (_page is { } shown) { _work.Restore([shown.Note]); Show(shown.Note); } break;
            case "deleteshown": if (_page is { } gone) DeleteForGood([gone.Note]); break;
            default: Format(command); break;
        }
    }

    // Marks are beside the numbers, so they show with them
    private void ShowNumbers()
    {
        if (_work.Settings.LineNumbers) return;
        _work.Settings.LineNumbers = true;
        Changed();
    }

    private void GutterMenu(NoteEditor e, System.Windows.Documents.TextPointer? row)
    {
        var menu = new ContextMenu { PlacementTarget = e, Placement = PlacementMode.MousePoint };
        bool any = e.HasMarks;
        if (e.Dotted)
        {
            if (row != null) menu.Add(e.IsMarked(row) ? "Take the mark away" : "Mark this row", () => e.ToggleMark(row), !e.IsReadOnly);
            menu.Add("Go to the next marked row", () => e.GoToNextMark(), any, keys: "Ctrl+Shift+M");
            menu.Add("Take all marks away", e.ClearMarks, any && !e.IsReadOnly);
            menu.Line();
        }
        menu.Add(e.Dotted ? "Turn the red dots off" : "Turn the red dots on", () => Do("linedots"));
        menu.Add("Hide the line numbers", () => Do("linenumbers"), keys: "F8");
        menu.IsOpen = true;
    }

    private void SetZoom(double zoom)
    {
        _work.Settings.Zoom = Math.Round(Math.Clamp(zoom, 0.5, 4), 1);
        Changed();
    }

    private void EditorWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        SetZoom(_work.Settings.Zoom + (e.Delta > 0 ? 0.1 : -0.1));
        e.Handled = true;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (Command(key, Keyboard.Modifiers) is { } command)
        {
            Do(command);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Alt && key is >= Key.D1 and <= Key.D9)
        {
            int at = key - Key.D1;
            if (at < _work.Binders.Count) SwitchTo(_work.Binders[at]);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && key is >= Key.D1 and <= Key.D9)
        {
            int at = key == Key.D9 ? _work.Tabs.Count - 1 : key - Key.D1;
            if (at >= 0 && at < _work.Tabs.Count) Show(_work.Tabs[at]);
            e.Handled = true;
        }
        else if (key == Key.Tab && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            NextTab((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1);
            e.Handled = true;
        }
        else if (key == Key.Escape && PostIts.IsMoving) { PostIts.LetGo(false); e.Handled = true; }
        else if (key == Key.Escape && Stamps.Stamping != null) { Stamps.Stop(); e.Handled = true; }
        else if (key == Key.Escape && Stamps.Picked != null && Stamps.IsKeyboardFocused) { } // the sticker is let go of first
        else if (key == Key.Escape && InSpace) { } // steps back there first
        else if (key == Key.Escape && Editor is { IsSizing: true }) { } // the line of a table goes back
        else if (key == Key.Escape && IsDragging) { EndDrag(false); e.Handled = true; }
        else if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (SearchBox.IsKeyboardFocused) { SearchBox.Text = ""; Editor?.Focus(); e.Handled = true; }
            else if (FindBar.IsVisible) { CloseFind(); e.Handled = true; }
        }
    }

    /// <summary>The command a key stands for, if any.</summary>
    public static string? Command(Key key, ModifierKeys mods) => (mods, key) switch
    {
        (ModifierKeys.Control, Key.T or Key.N) => "new",
        (ModifierKeys.Control, Key.W or Key.F4) => "close",
        (ModifierKeys.Control | ModifierKeys.Shift, Key.T) => "reopen",
        (ModifierKeys.Control, Key.O) => "import",
        (ModifierKeys.Control, Key.S) => "save",
        (ModifierKeys.Control, Key.P) => "print",
        (ModifierKeys.Control | ModifierKeys.Shift, Key.P) => "pages",
        (ModifierKeys.Control, Key.F) => "find",
        (ModifierKeys.Control, Key.H) => "replace",
        (ModifierKeys.Control | ModifierKeys.Shift, Key.F) => "search",
        (ModifierKeys.None, Key.F3) => "findnext",
        (ModifierKeys.Shift, Key.F3) => "findprevious",
        (ModifierKeys.Control | ModifierKeys.Shift, Key.V) => "pastetext",
        (ModifierKeys.Control | ModifierKeys.Alt, Key.V) => "pastemd",
        (ModifierKeys.Control, Key.U) => "underline",
        (ModifierKeys.Control | ModifierKeys.Shift, Key.S) => "strike",
        (ModifierKeys.Control, Key.E) => "codetext",
        (ModifierKeys.Control, Key.K) => "link",
        (ModifierKeys.Control | ModifierKeys.Shift, Key.K) => "notelink",
        (ModifierKeys.Control | ModifierKeys.Shift, Key.R) => "remind",
        (ModifierKeys.None, Key.F4) => "beside",
        (ModifierKeys.Control, Key.F9) => "headings",
        (ModifierKeys.Control, Key.Space) => "clear",
        (ModifierKeys.Control | ModifierKeys.Shift, Key.X) => "checks",
        (ModifierKeys.Control | ModifierKeys.Shift, Key.H) => "history",
        (ModifierKeys.Control | ModifierKeys.Shift, Key.D) => "compare",
        (ModifierKeys.Control | ModifierKeys.Alt, >= Key.D0 and <= Key.D5) => "kind" + (key - Key.D0),
        (ModifierKeys.None, Key.F5) => "datetime",
        (ModifierKeys.Shift, Key.F5) => "date",
        (ModifierKeys.None, Key.F1) => "keys",
        (ModifierKeys.None, Key.F2) => "rename",
        (ModifierKeys.None, Key.F6) => "postit",
        (ModifierKeys.Shift, Key.F6) => "sticker",
        (ModifierKeys.None, Key.F7) => "spell",
        (ModifierKeys.None, Key.F8) => "linenumbers",
        (ModifierKeys.Control, Key.M) => "mark",
        (ModifierKeys.Control | ModifierKeys.Shift, Key.M) => "nextmark",
        (ModifierKeys.None, Key.F9) => "list",
        (ModifierKeys.Shift, Key.F9) => "tabs",
        (ModifierKeys.Alt, Key.Z) => "wrap",
        (ModifierKeys.Control, Key.OemComma) => "settings",
        (ModifierKeys.Control, Key.OemPlus or Key.Add) => "zoomin",
        (ModifierKeys.Control | ModifierKeys.Shift, Key.OemPlus) => "zoomin",
        (ModifierKeys.Control, Key.OemMinus or Key.Subtract) => "zoomout",
        (ModifierKeys.Control, Key.D0 or Key.NumPad0) => "zoom0",
        _ => null,
    };
}

internal static class MenuHelp
{
    public static bool IsDescendantOfMenu(this MenuItem item, Menu menu)
    {
        for (DependencyObject? e = item; e != null; e = LogicalTreeHelper.GetParent(e)) if (e == menu) return true;
        return false;
    }

    public static MenuItem Add(this ItemsControl menu, string header, Action? click = null, bool enabled = true, bool? isChecked = null, string? keys = null)
    {
        var m = new MenuItem { Header = header, IsEnabled = enabled, InputGestureText = keys ?? "" };
        if (isChecked is { } on) (m.IsCheckable, m.IsChecked) = (true, on);
        if (click != null) m.Click += (_, e) => { e.Handled = true; click(); };
        menu.Items.Add(m);
        return m;
    }

    /// <summary>Gives a menu new items while it opens. It is never empty in between: a menu that is closes itself.</summary>
    public static void Refill(this ItemsControl menu, Action<ItemsControl> fill)
    {
        int old = menu.Items.Count;
        fill(menu);
        while (old-- > 0) menu.Items.RemoveAt(0);
    }

    public static void Line(this ItemsControl menu) { if (menu.Items.Count > 0 && menu.Items[^1] is not Separator) menu.Items.Add(new Separator()); }

    /// <summary>A name as a menu shows it: its underscores aren't keys to press.</summary>
    public static string Plain(string name) => name.Replace("_", "__");
}
