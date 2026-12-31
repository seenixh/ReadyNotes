using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ReadyNotes.Core;
using ReadyNotes.Data;

namespace ReadyNotes.Views;

/// <summary>A folder as the list shows it, above its notes.</summary>
public sealed class FolderRow(NoteFolder folder, int count, double left = 0) : ListRow
{
    public NoteFolder Folder { get; } = folder;
    public string Count { get; } = count.ToString();
    public Thickness Inset => new(left, 0, 0, 0);
    public string Arrow => Folder.Folded ? "\uE76C" : "\uE70D";
    public string Icon => Folder.Folded ? "\uE8B7" : "\uE838";
    public string Tip => $"{Folder.Name}\nClick to {(Folder.Folded ? "show" : "hide")} its notes ({count}). Right-click for more.";
    public override string Title => $"{Folder.Name}, folder, {count} {(count == 1 ? "note" : "notes")}, {(Folder.Folded ? "closed" : "open")}";
}

// The folders in the list, and dragging notes and folders to another place in it
public partial class MainWindow
{
    /// <summary>Asks for a name: title, text and what is in the box. (Tests answer it themselves.)</summary>
    public Func<string, string, string, string?> AskName { get; set; }

    // ---- Folders --------------------------------------------------------------------------------------------------------

    private void ToggleFolder(NoteFolder f)
    {
        bool keys = NoteList.IsKeyboardFocusWithin;
        _work.ChangeFolder(f, folded: !f.Folded);
        if (keys) FocusRow(f);
    }

    // The rows are made anew when something changes; the keyboard stays with the one it was on
    private void FocusRow(object what)
    {
        if (Rows().FirstOrDefault(r => What(r) == what) is not { } row) return;
        NoteList.SelectedItem = row;
        NoteList.ScrollIntoView(row);
        NoteList.UpdateLayout();
        (NoteList.ItemContainerGenerator.ContainerFromItem(row) as UIElement)?.Focus();
    }

    private static object What(ListRow row) => row switch { BinderRow b => b.Binder, FolderRow f => f.Folder, _ => ((NoteRow)row).Note };

    private Binder BinderOf(ListRow row) => row switch { BinderRow b => b.Binder, FolderRow f => _work.BinderOf(f.Folder), _ => _work.BinderOf(((NoteRow)row).Note) };

    private List<ListRow> Rows() => NoteList.ItemsSource as List<ListRow> ?? [];

    private string FreshFolderName(Binder binder)
    {
        var name = "New folder";
        for (int n = 2; _work.FolderNamed(binder, name) != null; n++) name = $"New folder {n}";
        return name;
    }

    /// <summary>Asks for the name of a new folder and puts the notes in it. With none it starts empty. It goes in the binder given, that of the notes, or the one that is shown.</summary>
    private void NewFolder(IReadOnlyList<Note> notes, Note? where = null, Binder? binder = null)
    {
        var to = binder ?? (where != null ? _work.BinderOf(where) : _work.Binder);
        if (!Unlocks(to)) return;
        var text = notes.Count switch { 0 => "Name of the folder. Drag notes onto it to put them in.", 1 => $"Name of the folder for \"{notes[0].Title}\".", 2 => $"Name of the folder for \"{notes[0].Title}\" and \"{notes[1].Title}\".", _ => $"Name of the folder for these {notes.Count} notes." };
        if (AskName("New folder", text, FreshFolderName(to)) is not { } name) return;
        Moving(notes, to, () =>
        {
            var f = _work.NewFolder(string.IsNullOrWhiteSpace(name) ? FreshFolderName(to) : name, notes, where, to);
            if (f.Folded) _work.ChangeFolder(f, folded: false); // to see that they are in there
        });
        ShowInList(to);
    }

    private void RenameFolder(NoteFolder f)
    {
        if (AskName("Rename the folder", "Name of the folder.", f.Name) is not { } name || string.IsNullOrWhiteSpace(name) || name == f.Name) return;
        if (_work.FolderNamed(_work.BinderOf(f), name) is { } other && other != f) { Dialogs.Tell(this, "Rename the folder", $"There is a folder \"{other.Name}\" already."); return; }
        _work.ChangeFolder(f, name);
    }

    private void RemoveFolder(NoteFolder f)
    {
        int count = _work.NotesIn(f).Count;
        if (count > 0 && !Sure("Remove the folder", $"Are you sure you want to remove the folder \"{f.Name}\"? {(count == 1 ? "The note in it stays" : $"The {count} notes in it stay")} in the list.", "Remove")) return;
        _work.RemoveFolder(f);
    }

    private void FolderMenu(NoteFolder f)
    {
        var menu = new ContextMenu { PlacementTarget = NoteList, Placement = PlacementMode.MousePoint };
        menu.Add(f.Folded ? "Show its notes" : "Hide its notes", () => ToggleFolder(f));
        menu.Add("New note in this folder", () => { var n = _work.NewNote(binder: _work.BinderOf(f)); _work.PutIn([n], f); if (f.Folded) _work.ChangeFolder(f, folded: false); Show(n); });
        menu.Add("Rename...", () => RenameFolder(f), keys: "F2");
        menu.Line();
        menu.Add("Move up", () => _work.MoveBy(f, -1), keys: "Alt+Up");
        menu.Add("Move down", () => _work.MoveBy(f, 1), keys: "Alt+Down");
        menu.Line();
        menu.Add("Remove the folder (its notes stay)...", () => RemoveFolder(f), keys: "Del");
        menu.IsOpen = true;
    }

    private void AddFolders(MenuItem menu, List<Note> notes)
    {
        var now = notes.Select(_work.FolderOf).Distinct().ToList();
        // The folders of their binder; for notes from several, those of the one that is shown
        var binder = notes.Select(_work.BinderOf).Distinct().ToList() is [var one] ? one : _work.Binder;
        foreach (var f in _work.FoldersIn(binder).OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase))
            menu.Add(MenuHelp.Plain(f.Name), () => Moving(notes, binder, () => _work.PutIn(notes, f)), isChecked: now is [{ } only] && only == f);
        menu.Line();
        menu.Add("New folder...", () => NewFolder(notes, notes.FirstOrDefault(n => _work.BinderOf(n) == binder) ?? notes[0]));
        if (now.Any(f => f != null)) menu.Add("Take out of the folder", () => _work.PutIn(notes, null));
    }

    // ---- Dragging in the list -------------------------------------------------------------------------------------------

    private sealed class Drag(IReadOnlyList<object> what, string title, Point grip)
    {
        public IReadOnlyList<object> What { get; } = what;
        public string Title { get; } = title;
        /// <summary>Where in the row it was taken hold of.</summary>
        public Point Grip { get; } = grip;
        public LiftLayer? Layer;
        public Point At;
        public Landing? Landing;
        public (object What, long Since)? Over;
    }

    /// <summary>
    /// Where what is dragged would land in a binder: beside others (in a folder or not), in a folder or just in the binder,
    /// or together with a note. A binder itself lands beside others, before one of them or at the end.
    /// </summary>
    private sealed record Landing(Binder In, NoteFolder? Into, object? Before, bool Beside, Note? With = null);

    private Drag? _grip; // the mouse is down on a row
    private Drag? _lift; // and has moved: the row floats
    private Point _gripAt;
    private readonly DispatcherTimer _liftTimer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(20) };

    public bool IsDragging => _lift != null;
    /// <summary>What the floating note says would happen if it was let go here.</summary>
    public string? DropHint => _lift?.Layer?.Hint;

    /// <summary>Where the mouse is, over the list. (Tests move a mouse of their own.)</summary>
    public Func<MouseEventArgs, Point> MouseAt { get; set; } = _ => default;

    private void StartDragging()
    {
        MouseAt = e => e.GetPosition(NoteList);
        NoteList.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _grip = null;
            if (Keyboard.Modifiers == ModifierKeys.None && !IsButton(e.OriginalSource) && RowAt(e.OriginalSource) is { } row) Grip(row, MouseAt(e));
        };
        // The list takes the mouse when it is pressed, and what it does is seen here too; once a note floats, it is taken from the list
        ListPane.PreviewMouseMove += (_, e) =>
        {
            if (_grip == null && _lift == null) return;
            if (e.LeftButton != MouseButtonState.Pressed) { EndDrag(false); return; }
            DragTo(MouseAt(e));
            if (_lift != null) e.Handled = true;
        };
        ListPane.PreviewMouseLeftButtonUp += (_, e) => { if (_lift != null) { DragTo(MouseAt(e)); EndDrag(true); e.Handled = true; } _grip = null; };
        ListPane.LostMouseCapture += (_, e) => { if (e.OriginalSource == ListPane && _lift != null) EndDrag(false); };
        _liftTimer.Tick += (_, _) => WhileDragging();
    }

    /// <summary>Takes hold of a row. It only floats when the mouse moves on from there.</summary>
    public void Grip(ListRow row, Point at)
    {
        _grip = null;
        if (!CanArrange) return;
        var top = ContainerOf(row)?.TranslatePoint(new Point(), NoteList) ?? at;
        // Several notes that are selected go together, in the order they have in the list
        var selected = Rows().OfType<NoteRow>().Where(r => NoteList.SelectedItems.Contains(r)).ToList();
        List<object> what = row is NoteRow n && selected.Count > 1 && selected.Contains(n) ? [.. selected.Select(r => r.Note)] : [What(row)];
        _grip = new Drag(what, What(row) switch { Binder b => b.Name, NoteFolder f => f.Name, var note => ((Note)note).Title }, new Point(at.X - top.X, at.Y - top.Y));
        _gripAt = at;
    }

    // A binder is taken by its tab
    private void GripTab(Binder b, Point at)
    {
        _grip = new Drag([b], b.Name, new Point(30, 0));
        _gripAt = at;
    }

    private FrameworkElement? ContainerOf(ListRow row) => NoteList.ItemContainerGenerator.ContainerFromItem(row) as FrameworkElement;

    /// <summary>The mouse moved, with the button down, to this place in the list.</summary>
    public void DragTo(Point at)
    {
        if (_lift == null)
        {
            if (_grip == null || Math.Abs(at.X - _gripAt.X) < 6 && Math.Abs(at.Y - _gripAt.Y) < 6) return;
            (_lift, _grip) = (_grip, null);
            ShowNames(false);
            var root = (FrameworkElement)Content;
            _lift.Layer = new LiftLayer(root, _lift.Title, _lift.What.Count, OneBinder && _lift.What[0] is Binder ? 150 : Math.Max(120, NoteList.ActualWidth - 24));
            AdornerLayer.GetAdornerLayer(root)?.Add(_lift.Layer);
            Mouse.Capture(ListPane);
            if (_lift == null) return; // the mouse couldn't be taken
            RefreshList(); // the rows that are lifted turn pale
            NoteList.UpdateLayout();
            _liftTimer.Start();
        }
        _lift.At = at;
        ShowDrop();
    }

    private void ShowDrop()
    {
        if (_lift is not { Layer: { } layer } lift) return;
        var corner = NoteList.TranslatePoint(new Point(), (UIElement)Content);
        if (!_spread && _view == BinderView.Menu && lift.What[0] is not Binder && OverStrip(lift.At))
        {
            // The menu makes room for the binders to drop this on, and the list below it goes down a little
            _spread = true;
            ShowStrip();
            ((UIElement)Content).UpdateLayout();
            var now = NoteList.TranslatePoint(new Point(), (UIElement)Content);
            lift.At = new Point(lift.At.X + corner.X - now.X, lift.At.Y + corner.Y - now.Y);
            corner = now;
        }
        // It hangs just below the mouse, so that the row the mouse is on, and the line where it would go, can be seen
        layer.FloatAt(new Point(Math.Max(6, corner.X + lift.At.X - lift.Grip.X + 22), corner.Y + lift.At.Y + 14));

        Rect? line = null, ring = null;
        var tab = TabDrop(lift);
        var (drop, row, edge) = tab is { } t ? (t.Landing, null, t.After) : OverStrip(lift.At) ? default : DropAt(lift.At);
        lift.Landing = drop;
        if (tab is { Box: var place })
        {
            var strip = StripBox;
            if (drop!.Beside && _view == BinderView.Icons) line = new Rect(corner.X + place.Left + 3, corner.Y + Math.Clamp(edge ? place.Bottom - 1.5 : place.Top - 1.5, strip.Top, strip.Bottom - 3), place.Width - 6, 3);
            else if (drop.Beside) line = new Rect(corner.X + Math.Clamp(edge ? place.Right - 2 : place.Left - 1.5, strip.Left - 2, strip.Right - 1), corner.Y + place.Top, 3, place.Height);
            else if (Rect.Intersect(place, strip) is { IsEmpty: false } seen) ring = new Rect(corner.X + seen.X, corner.Y + seen.Y, seen.Width, seen.Height);
        }
        else if (drop != null)
        {
            var item = row == null ? null : ContainerOf(row);
            var box = item == null ? new Rect(0, 2, NoteList.ActualWidth, 0) : new Rect(item.TranslatePoint(new Point(), NoteList), item.RenderSize);
            if (drop.Beside)
            {
                double inset = (drop.Into != null ? 28 : 10) + (OneBinder ? 0 : lift.What[0] is Binder ? -2 : ListRow.Step), y = Math.Clamp((edge ? box.Bottom : box.Top) - 1.5, 0, Math.Max(0, NoteList.ActualHeight - 3));
                line = new Rect(corner.X + inset, corner.Y + y, Math.Max(20, NoteList.ActualWidth - inset - 10), 3);
            }
            else if (Rect.Intersect(new Rect(5, box.Top, NoteList.ActualWidth - 10, box.Height), new Rect(NoteList.RenderSize)) is { IsEmpty: false } seen)
                ring = new Rect(corner.X + seen.X, corner.Y + seen.Y, seen.Width, seen.Height);
        }
        layer.ShowTarget(line, ring, drop switch
        {
            { With: { } n } => $"New folder with \"{n.Title}\"",
            { Beside: false, Into: { } f } => $"Into \"{f.Name}\"",
            { Beside: false } => $"Into the binder \"{drop.In.Name}\"",
            // Said only when it changes: these lines look the same in every binder
            { Beside: true } when lift.What.Any(w => w is Note n && n.BinderId != drop.In.Id || w is NoteFolder f && f.BinderId != drop.In.Id) => $"To the binder \"{drop.In.Name}\"",
            _ => null,
        });
    }

    // The tab or icon something would be dropped on; for a binder, the one it would go before or after
    private (Landing Landing, Rect Box, bool After)? TabDrop(Drag lift)
    {
        if (!Picks.IsVisible) return null;
        var (at, tabs) = (lift.At, TabBoxes());
        if (lift.What[0] is not Binder)
            return OverStrip(at) && tabs.FirstOrDefault(t => t.Box.Contains(at)) is { Binder: { } on } hit ? (new Landing(on, null, null, false), hit.Box, false) : null;
        var strip = StripBox;
        strip.Inflate(_view == BinderView.Icons ? 240 : 40, 24); // it can be taken by its name too, beside the icon
        if (tabs.Count == 0 || !strip.Contains(at)) return null;
        // In the row of tabs the mouse is at, the nearest one
        static double Away(double at, double from, double to) => at < from ? from - at : at > to ? at - to : 0;
        var near = tabs.OrderBy(t => Away(at.Y, t.Box.Top, t.Box.Bottom)).ThenBy(t => Away(at.X, t.Box.Left, t.Box.Right)).First();
        bool after = _view == BinderView.Icons ? at.Y > near.Box.Top + near.Box.Height / 2 : at.X > near.Box.Left + near.Box.Width / 2;
        var before = !after ? near.Binder : _work.Binders.IndexOf(near.Binder) + 1 is var next && next < _work.Binders.Count ? _work.Binders[next] : null;
        return (new Landing(near.Binder, null, before, true), near.Box, after);
    }

    // What letting go at this place means, the row it is shown at, and whether that is at its lower edge
    private (Landing? Landing, ListRow? Row, bool Below) DropAt(Point at)
    {
        if (at.X < -40 || at.X > NoteList.ActualWidth + 60 || at.Y < -40 || at.Y > NoteList.ActualHeight + 12) return default;
        var rows = Rows();
        var seen = rows.Select(r => (Row: r, Item: ContainerOf(r))).Where(r => r.Item is { ActualHeight: > 0 })
            .Select(r => (r.Row, Box: new Rect(r.Item!.TranslatePoint(new Point(), NoteList), r.Item.RenderSize))).ToList();
        if (OneBinder && _lift!.What[0] is Binder) return default; // that goes among the tabs
        if (seen.Count == 0) return OneBinder && at.Y >= 0 ? (new Landing(_work.Binder, null, null, true), null, false) : default;
        bool notes = _lift!.What.All(w => w is Note), below = at.Y >= seen[^1].Box.Bottom;
        var (row, box) = below ? seen[^1] : seen.First(r => at.Y < r.Box.Bottom);
        var binder = BinderOf(row);
        if (_lift.What is [Binder]) return BesideBinder();
        if (below) return IsFolded(binder) ? (new Landing(binder, null, null, false), row, false) : (new Landing(binder, null, null, true), row, true);
        double part = Math.Clamp((at.Y - box.Top) / box.Height, 0, 1);
        bool lifted = _lift.What.Contains(What(row));

        var top = _work.Outline(binder);
        object? After(object what) => top.IndexOf(what) + 1 is var next && next < top.Count ? top[next] : null;
        if (row is BinderRow)
        {
            // Into it, or to the top of it for what is in it already
            bool there = !IsFolded(binder) && _lift.What.All(top.Contains);
            return there ? (new Landing(binder, null, top[0], true), row, true) : (new Landing(binder, null, null, false), row, false);
        }
        if (row is FolderRow { Folder: var f })
        {
            if (notes) return part < 0.25 ? (new Landing(binder, null, f, true), row, false) : (new Landing(binder, f, null, false), row, false);
            return BesideFolder(f, part);
        }
        var n = ((NoteRow)row).Note;
        if (_work.FolderOf(n) is { } inside)
        {
            if (!notes) return BesideFolder(inside, part);
            if (part < 0.5) return (new Landing(binder, inside, n, true), row, false);
            var beside = _work.NotesIn(inside);
            return (new Landing(binder, inside, beside.IndexOf(n) + 1 is var next && next < beside.Count ? beside[next] : null, true), row, true);
        }
        if (notes && !lifted && part is >= 0.28 and <= 0.72) return (new Landing(binder, null, null, false, n), row, false);
        return part < 0.5 ? (new Landing(binder, null, n, true), row, false) : (new Landing(binder, null, After(n), true), row, true);

        // A folder goes above or below another one, never into it
        (Landing?, ListRow?, bool) BesideFolder(NoteFolder f, double part)
        {
            var own = seen.Where(r => r.Row is FolderRow x ? x.Folder == f : r.Row is NoteRow x2 && _work.FolderOf(x2.Note) == f).ToList();
            bool below = own.Count > 1 ? at.Y > (own[0].Box.Top + own[^1].Box.Bottom) / 2 : part >= 0.5;
            return (new Landing(binder, null, below ? After(f) : f, true), below ? own[^1].Row : own[0].Row, below);
        }

        // A binder goes above or below another one with all that is in it: the half of it that can be seen counts
        (Landing?, ListRow?, bool) BesideBinder()
        {
            var own = seen.Where(r => BinderOf(r.Row) == binder).ToList();
            bool after = at.Y > (Math.Max(0, own[0].Box.Top) + Math.Min(NoteList.ActualHeight, own[^1].Box.Bottom)) / 2;
            var before = !after ? binder : _work.Binders.IndexOf(binder) + 1 is var next && next < _work.Binders.Count ? _work.Binders[next] : null;
            return (new Landing(binder, null, before, true), after ? own[^1].Row : own[0].Row, after);
        }
    }

    // Near the ends the list scrolls along, and a closed folder or binder opens when a note stays above it. So does a tab.
    private void WhileDragging()
    {
        if (_lift == null) { _liftTimer.Stop(); return; }
        bool picks = OverStrip(_lift.At) || OneBinder && _lift.What[0] is Binder; // the icons scroll too when there are many, and the tabs don't
        var part = !picks ? Scroller(NoteList) : _view == BinderView.Icons ? BinderIconScroll : null;
        if (part is { ScrollableHeight: > 0 } scroll && _lift.At.X > (picks ? -80 : -40) && _lift.At.X < NoteList.ActualWidth + 60)
        {
            double by = _lift.At.Y < 26 ? _lift.At.Y - 26 : _lift.At.Y > NoteList.ActualHeight - 26 ? _lift.At.Y - NoteList.ActualHeight + 26 : 0;
            if (by != 0) { scroll.ScrollToVerticalOffset(scroll.VerticalOffset + Math.Clamp(by / 3, -12, 12)); NoteList.UpdateLayout(); ShowDrop(); }
        }
        if (_lift.Landing is { Beside: false, With: null } to && !to.In.IsLocked && (to.Into is { } f ? f.Folded : IsFolded(to.In) || OneBinder && to.In != _work.Binder))
        {
            object over = (object?)to.Into ?? to.In;
            if (_lift.Over?.What != over) _lift.Over = (over, Environment.TickCount64);
            else if (Environment.TickCount64 - _lift.Over.Value.Since > 800)
            {
                _lift.Over = null;
                if (to.Into != null) _work.ChangeFolder(to.Into, folded: false); else if (OneBinder) SwitchTo(to.In); else Fold(to.In, false);
                NoteList.UpdateLayout();
                ShowDrop();
            }
        }
        else _lift.Over = null;
    }

    private static ScrollViewer? Scroller(DependencyObject d)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            if (VisualTreeHelper.GetChild(d, i) is var c && (c as ScrollViewer ?? Scroller(c)) is { } found) return found;
        return null;
    }

    /// <summary>The mouse was let go, or the drag was given up.</summary>
    public void EndDrag(bool drop)
    {
        _grip = null;
        if (_lift is not { } lift) return;
        _lift = null;
        _liftTimer.Stop();
        _spread = false; // the list is shown anew below
        if (lift.Layer != null) AdornerLayer.GetAdornerLayer((Visual)Content)?.Remove(lift.Layer);
        if (Mouse.Captured == ListPane) Mouse.Capture(null);
        if (!drop || lift.Landing is not { } to) { RefreshList(); return; }
        if (to.With is { } with)
        {
            RefreshList();
            // The name is asked for when the mouse is done with this
            Dispatcher.BeginInvoke(() => NewFolder([with, .. lift.What.OfType<Note>()], with));
        }
        else if (lift.What is [Binder binder]) _work.PlaceBinder(binder, (Binder?)to.Before);
        else if (to.In.IsLocked) // its password is asked for when the mouse is done with this
            Dispatcher.BeginInvoke(() =>
            {
                if (Unlocks(to.In)) Moving(lift.What.SelectMany(w => w is NoteFolder f ? _work.NotesIn(f) : [(Note)w]).ToList(), to.In, () => _work.PutIn(lift.What, to.In));
            });
        else
            // A folder takes its notes along
            Moving(lift.What.SelectMany(w => w is NoteFolder f ? _work.NotesIn(f) : [(Note)w]).ToList(), to.In, () =>
            {
                if (to.Beside) _work.Arrange(lift.What, to.Into, to.Before, to.In);
                else if (to.Into != null) _work.PutIn([.. lift.What.OfType<Note>()], to.Into);
                else _work.PutIn(lift.What, to.In);
            });
        RefreshList();
    }
}
