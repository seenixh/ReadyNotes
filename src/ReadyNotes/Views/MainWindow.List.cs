using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Services;

namespace ReadyNotes.Views;

/// <summary>A row of the list: a binder, a folder or a note.</summary>
public abstract class ListRow
{
    /// <summary>What a screen reader says.</summary>
    public abstract string Title { get; }
    /// <summary>Paler while it is dragged somewhere else.</summary>
    public double Shade { get; init; } = 1;
    public override string ToString() => Title;
    /// <summary>How far what is in a binder stands to the right of its name.</summary>
    public const double Step = 13;
}

/// <summary>A note as the list shows it.</summary>
public sealed class NoteRow(Note note, string line, string when, bool open, bool found = false, NoteFolder? folder = null, double left = 0) : ListRow
{
    public Note Note { get; } = note;
    public string Line { get; } = line;
    /// <summary>A note takes one line. Only a search adds a second one, with the words it found.</summary>
    public bool HasLine => found && Line.Length > 0;
    public string Tip => Note.Title + (Line.Length > 0 && !found ? "\n" + Line : "") + (Due is { } due ? $"\nReminder: {Core.Times.Say(due, DateTime.Now)}" : "") + (found && folder != null ? "\nIn the folder " + folder.Name : "");
    /// <summary>The notes of a folder stand a little further to the right, below its name.</summary>
    public Thickness Inset => new(folder != null && !found ? left + 18 : left, 0, 0, 0);
    public string When { get; } = when;
    public bool HasColor => Note.Color != null;
    /// <summary>When the next reminder is about it, or about a post-it on it.</summary>
    public DateTime? Due { get; init; }
    public bool HasDue => Due != null;
    public bool CanBin => Note.Place != NotePlace.Bin;
    public FontWeight Weight => open ? FontWeights.SemiBold : FontWeights.Normal;
    public override string Title => Note.Title;
}

// The list on the left: the binders with their folders and notes, searching, the archive and the recycle bin
public partial class MainWindow
{
    private NotePlace _place = NotePlace.Notes;
    private readonly DispatcherTimer _listTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };

    private void StartList()
    {
        _listTimer.Tick += (_, _) => { _listTimer.Stop(); RefreshList(); };
        SearchBox.TextChanged += (_, _) =>
        {
            bool any = SearchBox.Text.Length > 0;
            SearchHint.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            SearchClear.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            RefreshList();
        };
        SearchClear.Click += (_, _) => SearchBox.Text = "";
        SearchBox.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Rows().OfType<NoteRow>().FirstOrDefault() is { } first) { OpenRow(first); e.Handled = true; }
            if (e.Key == Key.Down && Rows() is { Count: > 0 } rows) { FocusRow(What(CanArrange ? rows[0] : rows.OfType<NoteRow>().First())); e.Handled = true; }
        };
        NotesView.Checked += (_, _) => ShowPlace(NotePlace.Notes);
        ArchiveView.Checked += (_, _) => ShowPlace(NotePlace.Archive);
        BinView.Checked += (_, _) => ShowPlace(NotePlace.Bin);
        ListAction.Click += (_, _) =>
        {
            if (_place == NotePlace.Bin) EmptyBin();
            else { _work.UseOrder(_work.Settings.ListOrder switch { ListOrder.Newest => ListOrder.Name, ListOrder.Name => ListOrder.Own, _ => ListOrder.Newest }); RefreshList(); }
        };
        NoteList.PreviewMouseLeftButtonUp += (_, e) => { if (Keyboard.Modifiers == ModifierKeys.None && !IsButton(e.OriginalSource) && RowAt(e.OriginalSource) is { } row) { if (row is BinderRow b) ClickBinder(b.Binder, IsArrow(e.OriginalSource)); else if (row is FolderRow f) ToggleFolder(f.Folder); else OpenRow((NoteRow)row); } };
        NoteList.PreviewMouseRightButtonDown += (_, e) =>
        {
            if (RowAt(e.OriginalSource) is not { } row) return;
            if (!NoteList.SelectedItems.Contains(row)) NoteList.SelectedItem = row;
            e.Handled = true;
        };
        NoteList.PreviewMouseRightButtonUp += (_, e) => { if (RowAt(e.OriginalSource) is { } row) { if (row is BinderRow b) MenuOf(b.Binder); else if (row is FolderRow f) FolderMenu(f.Folder); else RowMenu(); e.Handled = true; } };
        // Before the list sees them: it would take Left and Right to go to another row. (F2 is a command of the window.)
        NoteList.PreviewKeyDown += (_, e) =>
        {
            if (NoteList.SelectedItem is BinderRow { Binder: var b } && NoteList.SelectedItems.Count == 1)
            {
                if (e.Key == Key.Enter) { ClickBinder(b, false); FocusRow(b); }
                else if (CanArrange && (e.Key == Key.Space || e.Key == Key.Left && !IsFolded(b) || e.Key == Key.Right && IsFolded(b))) { Fold(b, !IsFolded(b)); FocusRow(b); }
                else if (e.Key == Key.Delete && CanArrange) RemoveBinder(b);
                else if (e.Key is not (Key.Left or Key.Right)) return;
                e.Handled = true;
                return;
            }
            if (NoteList.SelectedItem is FolderRow { Folder: var f } && NoteList.SelectedItems.Count == 1)
            {
                if (e.Key is Key.Enter or Key.Space || e.Key == Key.Left && !f.Folded || e.Key == Key.Right && f.Folded) ToggleFolder(f);
                else if (e.Key == Key.Delete) RemoveFolder(f);
                else if (e.Key is not (Key.Left or Key.Right)) return;
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Enter && NoteList.SelectedItem is NoteRow row) { OpenRow(row); e.Handled = true; }
            else if (e.Key == Key.Delete && Selected() is { Count: > 0 } notes) { if (_place == NotePlace.Bin) DeleteForGood(notes); else Delete(notes); e.Handled = true; }
        };
        NoteList.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.System || e.SystemKey is not (Key.Up or Key.Down) || Keyboard.Modifiers != ModifierKeys.Alt || !CanArrange || NoteList.SelectedItem is not ListRow row) return;
            _work.MoveBy(What(row), e.SystemKey == Key.Up ? -1 : 1);
            FocusRow(What(row));
            e.Handled = true;
        };
        ElsewhereButton.Click += (_, _) => Elsewhere();
        ListPane.SizeChanged += (_, _) => ShowListAction();
        ListTitleBox.SizeChanged += (_, e) => ListTitle.Visibility = e.NewSize.Width < 40 ? Visibility.Hidden : Visibility.Visible; // a letter or two say nothing
        StartDragging();
    }

    private static ListRow? RowAt(object source)
    {
        for (var e = source as DependencyObject; e != null; e = e is System.Windows.Media.Visual ? System.Windows.Media.VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e))
            if (e is ListBoxItem item) return item.DataContext as ListRow;
        return null;
    }

    private List<Note> Selected() => NoteList.SelectedItems.OfType<NoteRow>().Select(r => r.Note).ToList();

    public void ShowPlace(NotePlace place)
    {
        _place = place;
        (place switch { NotePlace.Archive => ArchiveView, NotePlace.Bin => BinView, _ => NotesView }).IsChecked = true;
        RefreshList();
    }

    private void RefreshListSoon() { if (!_listTimer.IsEnabled) _listTimer.Start(); }

    public static string[] SearchWords(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    public static bool Matches(Note n, string[] words) =>
        words.All(w => n.Title.Contains(w, StringComparison.CurrentCultureIgnoreCase) || n.Text.Contains(w, StringComparison.CurrentCultureIgnoreCase));

    private void RefreshList()
    {
        var words = SearchWords(SearchBox.Text);
        var selected = Selected().ToHashSet();
        double Shade(params object?[] what) => _lift != null && what.Any(_lift.What.Contains!) ? 0.35 : 1;
        var rows = new List<ListRow>();
        int count = 0;
        double left = OneBinder ? 0 : ListRow.Step;
        foreach (var b in OneBinder ? [_work.Binder] : _work.Binders.ToList())
        {
            var here = _work.In(b).Where(n => n.Place == _place && Matches(n, words)).ToList();
            count += here.Count;
            if (here.Count == 0 && !CanArrange) continue; // a search, the archive and the bin show only the binders that have something
            ListRow Row(Note n) => new NoteRow(n, LineOf(n, words), When(n), _work.Tabs.Contains(n), words.Length > 0, CanArrange || words.Length > 0 ? _work.FolderOf(n) : null, left) { Shade = Shade(n, _work.FolderOf(n), b), Due = _work.NextOf(n)?.ToLocalTime() };
            bool folded = CanArrange && IsFolded(b);
            if (!OneBinder) rows.Add(new BinderRow(b, here.Count, b == _work.Binder, folded, CanArrange) { Shade = Shade(b) });
            if (folded) continue;
            if (!CanArrange) // what a search finds, or is put away, isn't in folders
                rows.AddRange((_place switch
                {
                    NotePlace.Archive => here.OrderByDescending(n => n.Archived),
                    NotePlace.Bin => here.OrderByDescending(n => n.Deleted),
                    _ => _work.Sorted(here),
                }).Select(Row));
            else
                foreach (var what in _work.Outline(b))
                    if (what is NoteFolder f)
                    {
                        var inside = _work.NotesIn(f);
                        rows.Add(new FolderRow(f, inside.Count, left) { Shade = Shade(f, b) });
                        if (!f.Folded) rows.AddRange(inside.Select(Row));
                    }
                    else rows.Add(Row((Note)what));
        }
        NoteList.ItemsSource = rows;
        foreach (var r in rows.OfType<NoteRow>()) if (selected.Contains(r.Note)) NoteList.SelectedItems.Add(r);

        NotesCount.Text = Count(NotePlace.Notes);
        ArchiveCount.Text = Count(NotePlace.Archive);
        BinCount.Text = Count(NotePlace.Bin);
        ListTitle.Text = words.Length > 0 ? $"{count} found" : _place switch { NotePlace.Archive => "Archived notes", NotePlace.Bin => "Deleted notes", _ => "Binders" };
        ShowListAction();
        ShowStrip();
        PickCount.Text = _work.In(_work.Binder).Count(n => n.Place == NotePlace.Notes).ToString();
        ListAction.Visibility = _place == NotePlace.Archive || _place == NotePlace.Bin && BinCount.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        ListEmpty.Visibility = count == 0 && (!CanArrange || OneBinder && rows.Count == 0 || _work.Binders.Count == 1 && rows.Count == 1 && !IsFolded(_work.Binder)) ? Visibility.Visible : Visibility.Collapsed;
        ListEmpty.Text = words.Length > 0 ? "No note has this." + (_work.Binders.Any(b => b.IsLocked) ? " Binders that are locked aren't searched." : "") : OneBinder && _work.Binder.IsLocked ? "This binder is locked." : _place switch { NotePlace.Archive => "The archive is empty. Right-click a note or its tab to move it here.", NotePlace.Bin => "The Recycle Bin is empty. Deleted notes stay here until you empty it.", _ => "No notes yet." };

        // A search also says what it finds in the other places
        int elsewhere = words.Length == 0 ? 0 : _work.Notes.Count(n => IsElsewhere(n, words));
        ElsewhereButton.Visibility = elsewhere > 0 ? Visibility.Visible : Visibility.Collapsed;
        ElsewhereButton.Content = $"{elsewhere} more in {_place switch { NotePlace.Notes => "the archive", NotePlace.Archive => "the notes", _ => "other places" }}...";
        MarkShown();
    }

    // Where the list is narrow, the order is a sign instead of words
    private void ShowListAction()
    {
        var order = _work.Settings.ListOrder switch { ListOrder.Name => "By name", ListOrder.Own => "My order", _ => "Newest first" };
        bool bin = _place == NotePlace.Bin, narrow = !bin && ListPane.ActualWidth is > 0 and < 217;
        ListAction.Content = bin ? "Empty" : narrow ? "\uE8CB" : order;
        if (narrow) ListAction.SetResourceReference(FontFamilyProperty, "Icons"); else ListAction.ClearValue(FontFamilyProperty);
        ListAction.FontSize = narrow ? 14 : 12;
        ListAction.ToolTip = bin ? "Delete everything in the Recycle Bin for good" : (narrow ? order + ". " : "") + "The order of the notes: newest first, by name, or as you drag them. Click to change it.";
        System.Windows.Automation.AutomationProperties.SetName(ListAction, bin ? "Empty the Recycle Bin" : "Order: " + order);
    }

    private bool IsElsewhere(Note n, string[] words) => n.Place != _place && n.Place != NotePlace.Bin && Matches(n, words);

    /// <summary>Whether the list shows the binders as they are, to fold and arrange: not in a search, the archive or the bin.</summary>
    private bool CanArrange => _place == NotePlace.Notes && SearchBox.Text.Trim().Length == 0;

    private string Count(NotePlace place) => _work.Notes.Count(n => n.Place == place) is > 0 and var n ? n.ToString() : "";

    // The first line after the title, or the words that were searched for with what stands around them
    private static string LineOf(Note n, string[] words)
    {
        var text = n.Text;
        if (words.Length > 0 && text.IndexOf(words[0], StringComparison.CurrentCultureIgnoreCase) is >= 0 and var at)
        {
            int from = Math.Max(0, at - 24);
            return (from > 0 ? "…" : "") + Flat(text.Substring(from, Math.Min(160, text.Length - from)));
        }
        var rest = text.TrimStart();
        if (n.CustomTitle == null) rest = rest.IndexOf('\n') is >= 0 and var end ? rest[end..] : "";
        return Flat(rest.TrimStart()[..Math.Min(160, rest.TrimStart().Length)]) ;
    }

    private static string Flat(string text) => string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string When(Note n)
    {
        var at = n.Modified.ToLocalTime();
        return at.Date == DateTime.Today ? at.ToString("t") : at.Date > DateTime.Today.AddDays(-6) ? at.ToString("ddd") : at.Year == DateTime.Today.Year ? at.ToString("d MMM") : at.ToString("d");
    }

    private void MarkShown()
    {
        if (NoteList.SelectedItems.Count > 1) return;
        // In a closed folder or binder, that stands for it
        var (note, rows) = (_page?.Note, Rows());
        var (folder, binder) = note is { Place: NotePlace.Notes } && CanArrange ? (_work.FolderOf(note), _work.BinderOf(note)) : (null, null);
        NoteList.SelectedItem = rows.FirstOrDefault(r => r is NoteRow n && n.Note == note) ?? rows.FirstOrDefault(r => folder != null && r is FolderRow f && f.Folder == folder)
            ?? rows.FirstOrDefault(r => binder != null && r is BinderRow b && b.Binder == binder && IsFolded(binder));
    }

    private void OpenRow(NoteRow row)
    {
        var words = SearchBox.Text.Trim();
        Show(row.Note);
        if (words.Length > 0) { FindBox.Text = _page!.Note.Text.Contains(words, StringComparison.OrdinalIgnoreCase) ? words : SearchWords(words)[0]; OpenFind(false, focus: false); }
    }

    private void OpenSearch()
    {
        if (!_work.Settings.ShowList) { _work.Settings.ShowList = true; Changed(); }
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void Elsewhere()
    {
        var words = SearchWords(SearchBox.Text);
        var menu = new ContextMenu { PlacementTarget = ElsewhereButton, Placement = PlacementMode.Top };
        foreach (var n in _work.Notes.Where(n => IsElsewhere(n, words)).OrderByDescending(n => n.Modified).Take(25))
        {
            var p = _work.BinderOf(n);
            var item = menu.Add(MenuHelp.Plain(n.Title), () =>
            {
                ShowPlace(n.Place);
                OpenRow(new NoteRow(n, "", "", false));
            }, keys: p.Name + (n.Place == NotePlace.Archive ? ", archive" : ""));
            item.Icon = Dot(p.Color, 10);
        }
        menu.IsOpen = true;
    }

    // ---- What can be done with the notes in the list --------------------------------------------------------------------

    private void RowMenu()
    {
        var notes = Selected();
        if (notes.Count == 0) return;
        var one = notes.Count == 1 ? notes[0] : null;
        var menu = new ContextMenu { PlacementTarget = NoteList, Placement = PlacementMode.MousePoint };
        if (_place == NotePlace.Notes)
        {
            menu.Add(one != null ? "Open" : $"Open {notes.Count} notes in tabs", () => { foreach (var n in notes) _work.OpenTab(n); Show(notes[0]); });
            if (one != null) menu.Add("Open beside the other note", () => ShowBeside(one), _page != null && PaneOf(one) == null);
            if (one != null) menu.Add("Rename...", () => Rename(one), keys: "F2");
            AddColors(menu.Add("Color"), one?.Color, color => _work.SetColor(notes, color));
            bool pinned = notes.All(n => n.Pinned);
            menu.Add(pinned ? "Unpin" : "Pin to the top", () => _work.SetPinned(notes, !pinned));
            AddFolders(menu.Add("Move to folder"), notes);
            AddBinders(menu.Add("Move to binder"), notes);
            if (one != null && CanArrange) { menu.Add("Move up", () => _work.MoveBy(one, -1), keys: "Alt+Up"); menu.Add("Move down", () => _work.MoveBy(one, 1), keys: "Alt+Down"); }
            if (one != null) menu.Add("Duplicate", () => Show(_work.Duplicate(one)));
            if (one != null) menu.Add(RemindText(one), () => Desk.Remind(this, one));
            AddCompare(menu, notes);
            menu.Line();
        }
        else
        {
            menu.Add(_place == NotePlace.Bin ? "Restore" : "Take out of the archive", () => WithNotes(notes, list => { _work.Restore(list); }));
            AddCompare(menu, notes);
            menu.Line();
        }
        if (one != null)
        {
            menu.Add("Save to a file...", () => SaveToFile(one));
            menu.Line();
        }
        if (_place == NotePlace.Notes) menu.Add("Move to the archive", () => WithNotes(notes, _work.Archive));
        if (_place != NotePlace.Bin) menu.Add("Move to the Recycle Bin...", () => Delete(notes), keys: "Del");
        else menu.Add("Delete for good...", () => DeleteForGood(notes), keys: "Del");
        menu.IsOpen = true;
    }

    /// <summary>Asks whether the user is sure: title, question and the name of the button that says yes.</summary>
    public Func<string, string, string, bool> Sure { get; set; }

    // In a question: which notes, and when they are from more than one binder, that too
    private static string NameOf(List<Note> notes) => notes.Count == 1 ? $"\"{notes[0].Title}\"" : $"these {notes.Count} notes" + (notes.Select(n => n.BinderId).Distinct().Count() is > 1 and var from ? $" from {from} binders" : "");

    // Every way to delete a note that isn't in the recycle bin yet comes through here
    private void Delete(List<Note> notes)
    {
        if (notes.Count == 0) return;
        bool one = notes.Count == 1, empty = notes.All(_work.IsEmpty);
        var what = NameOf(notes);
        var then = empty ? (one ? "It is empty, so it isn't kept in the Recycle Bin." : "They are empty, so they aren't kept in the Recycle Bin.")
            : one ? "It moves to the Recycle Bin, and you can restore it from there." : "They move to the Recycle Bin, and you can restore them from there.";
        if (Sure(one ? "Delete the note" : "Delete notes", $"Are you sure you want to delete {what}? {then}", "Delete")) WithNotes(notes, _work.ToBin);
    }

    private void DeleteForGood(List<Note> notes)
    {
        var what = NameOf(notes);
        if (Sure("Delete for good", $"Delete {what} for good? This can't be undone, and older versions go too.", "Delete")) WithNotes(notes, _work.DeleteForGood);
    }

    private void EmptyBin()
    {
        var notes = _work.Notes.Where(n => n.Place == NotePlace.Bin).ToList();
        int from = notes.Select(n => n.BinderId).Distinct().Count();
        if (notes.Count > 0 && Sure("Empty the Recycle Bin", $"Delete {(notes.Count == 1 ? "the note" : $"all {notes.Count} notes")} in the Recycle Bin{(from > 1 ? $", from {from} binders," : "")} for good? This can't be undone, and older versions go too.", "Empty")) WithNotes(notes, _work.DeleteForGood);
    }
}
