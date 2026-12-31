using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Editing;

namespace ReadyNotes.Views;

// Two notes side by side, the headings of a note, and links from one note to another
public partial class MainWindow
{
    // The one that is written in: the tabs, the toolbar and the menus are about its note
    private NotePane _pane = new();
    private NotePane _first = null!, _second = null!; // as they stand from left to right
    private NotePane Other => _pane == _first ? _second : _first;
    private NotePage? _page { get => _pane.Page; set => _pane.Page = value; }
    private readonly List<string> _seen = []; // the notes that were shown, the last one first

    /// <summary>Whether two notes stand side by side.</summary>
    public bool Two { get; private set; }
    /// <summary>The places for notes there are now, from left to right.</summary>
    public IReadOnlyList<NotePane> Sides => Two ? [_first, _second] : [_pane];
    public NotePane Side => _pane;
    /// <summary>The post-its of the note that is written in.</summary>
    internal StickyLayer PostIts => _pane.PostIts;

    private void StartSides()
    {
        (_first, _second) = (_pane, new NotePane());
        foreach (var side in new[] { _first, _second })
        {
            SideGrid.Children.Insert(0, side); // the empty state lies over them
            side.PreviewMouseDown += (_, e) => { if (!side.IsOnClose(e.OriginalSource)) WriteIn(side, focus: false); };
            side.GotKeyboardFocus += (_, _) => WriteIn(side, focus: false);
            side.CloseWanted += CloseSide;
        }
        Arrange();
        Headings.CloseWanted += () => Do("headings");
    }

    private NotePane? PaneOf(Note n) => Sides.FirstOrDefault(s => s.Page?.Note == n);

    // Puts the sides where they belong, with the bar between them
    private void Arrange()
    {
        Grid.SetColumn(_first, 0);
        Grid.SetColumn(_second, 2);
        double share = _work.Settings.SideShare;
        FirstSide.Width = !Two && _pane == _second ? new GridLength(0) : new GridLength(Two ? share : 1, GridUnitType.Star);
        SecondSide.Width = !Two && _pane == _first ? new GridLength(0) : new GridLength(Two ? 1 - share : 1, GridUnitType.Star);
        FirstSide.MinWidth = SecondSide.MinWidth = Two ? 150 : 0;
        (_first.Visibility, _second.Visibility) = (Shown(Two || _pane == _first), Shown(Two || _pane == _second));
        SideSplitter.Visibility = SideLine.Visibility = Shown(Two);
        Grid.SetColumn(EmptyState, Two && _pane == _second ? 2 : 0);
        Grid.SetColumnSpan(EmptyState, Two ? 1 : 3);
        BesideItem.IsChecked = Two;
        BesideButton.IsChecked = Two;
        ShowHeads();
    }

    private static Visibility Shown(bool on) => on ? Visibility.Visible : Visibility.Collapsed;

    private void ShowHeads() { foreach (var side in Sides) side.ShowHead(Two, side == _pane); }

    // Another side is written in now; what was found in the one before isn't shown there any longer
    private void Turn(NotePane to)
    {
        KeepShare();
        Editor?.Found?.Show([], -1);
        foreach (var v in PostIts.Views) v.Found = false;
        foreach (var v in Editor?.Spaces ?? []) v.Found = ([], -1);
        Stamps.Found = ([], null);
        (_matches, _stuck, _boxed, _loose, _match) = ([], [], [], [], -1);
        _pane.Spaces.Stop(false);
        _pane.Stickers.Stop();
        _pane.Stickers.Pick(null);
        _pane = to;
        Arrange();
    }

    private void KeepShare()
    {
        // Not before they are laid out next to each other
        if (Two && Math.Min(FirstSide.ActualWidth, SecondSide.ActualWidth) > 100 && FirstSide.ActualWidth + SecondSide.ActualWidth is var both) _work.Settings.SideShare = Math.Round(Math.Clamp(FirstSide.ActualWidth / both, 0.15, 0.85), 3);
    }

    /// <summary>Makes the note on a side the one that the tabs, the toolbar and the menus are about.</summary>
    public void WriteIn(NotePane side, bool focus = true)
    {
        if (side == _pane || !Two) return;
        Turn(side);
        ShowAround();
        if (focus) Editor?.Focus();
    }

    /// <summary>Shows a note beside the one that is there, to read one while writing in the other.</summary>
    public void ShowBeside(Note n)
    {
        if (PaneOf(n) is { } there) { WriteIn(there); return; }
        if (!Two)
        {
            if (_page == null) { Show(n); return; }
            if (_pane == _second) (_first, _second) = (_second, _first); // the new one comes to the right
            Two = true;
        }
        if (_page != null) Turn(Other); // an empty side is filled first
        Show(n);
    }

    // The other note for the second side: the one that was shown before this one, or else the tab beside it, or else a new one
    private Note NoteForSide() =>
        _seen.Select(_work.Find).FirstOrDefault(n => n is { Place: NotePlace.Notes } && n.BinderId == _work.Binder.Id && PaneOf(n) == null)
        ?? _work.Tabs.FirstOrDefault(t => PaneOf(t) == null) ?? _work.NewNote();

    /// <summary>Goes back to one note. The one on the side that is closed stays in its tab.</summary>
    public void CloseSide(NotePane side)
    {
        if (!Two) return;
        var stays = side == _first ? _second : _first;
        KeepShare();
        Leave(side);
        if (_pane == side) Turn(stays);
        Two = false;
        Arrange();
        ShowAround();
        Editor?.Focus();
    }

    // What was typed goes to the store, and the window lets go of the note
    private void Leave(NotePane side)
    {
        if (side.Page is { } p)
        {
            p.SaveNow();
            if (p.KeepPlace() && !p.Editor.IsReadOnly && _work.Find(p.Note.Id) != null) _work.Store.SaveNote(p.Note);
            LetGoOf(p.Editor);
        }
        side.Page = null;
        side.Host.Content = null;
        side.PostIts.Editor = null;
        side.Spaces.Editor = null;
        side.Stickers.Editor = null;
        if (side == _pane) Undoes(null);
    }

    /// <summary>After the shown note went away: shows the tab that is at its place now. One that is on the other side is there already.</summary>
    private void ShowTabAt(int at)
    {
        at = Math.Clamp(at, 0, Math.Max(0, _work.Tabs.Count - 1));
        var next = _work.Tabs.Where(t => PaneOf(t) == null).OrderBy(t => Math.Abs(_work.Tabs.IndexOf(t) - at)).FirstOrDefault();
        if (next == null && Two) CloseSide(_pane); else Show(next);
    }

    // For the next start
    private void KeepSides()
    {
        var s = _work.Settings;
        string?[]? now = Two ? [_first.Page?.Note.Id, _second.Page?.Note.Id] : null;
        int at = Two && _pane == _second ? 1 : 0;
        if (at == s.SideNow && (now ?? []).SequenceEqual(s.Sides ?? [])) return;
        (s.Sides, s.SideNow) = (now, at);
        _work.SaveSettings();
    }

    // At the start: both notes again, if they are still there
    private bool ShowSidesAgain()
    {
        var s = _work.Settings;
        if (s.Sides is not [var a, var b] || _work.Find(a) is not { Place: NotePlace.Notes } first || _work.Find(b) is not { Place: NotePlace.Notes } second || first == second) return false;
        int at = s.SideNow;
        Show(first);
        ShowBeside(second);
        if (at == 0) WriteIn(_first);
        return true;
    }

    // ---- Links from note to note ----------------------------------------------------------------------------------------

    /// <summary>Asks which note a link goes to, starting with these words in the search box. (Tests answer it themselves.)</summary>
    public Func<string, Note?> AskNote { get; set; }

    private Note? AskNoteInWindow(string words)
    {
        var w = new NotePickWindow(_work, words, _page?.Note) { Owner = this };
        if (w.ShowDialog() != true) return null;
        return w.Picked ?? (w.NewTitle is { } title ? _work.NewNote(title: title) : null);
    }

    private void GoToLink(string id, bool beside)
    {
        if (_work.Find(id) == null && _work.BinderOfId(id) is { IsLocked: true } locked && !Unlocks(locked)) return;
        if (_work.Find(id) is not { } n) { SayFor(7, "The note this link goes to isn't there any more."); return; }
        if (beside) ShowBeside(n); else Show(n);
    }

    /// <summary>Makes the selection, or a note's name at the caret, a link to that note. After "[[" was typed, it takes the place of that.</summary>
    private void LinkToNote(NoteEditor e, bool typed)
    {
        if (e.IsReadOnly) return;
        var old = typed ? null : e.LinkAt(e.Selection.Start);
        var words = typed ? "" : old != null ? new TextRange(old.ContentStart, old.ContentEnd).Text : e.Selection.Text.Trim();
        bool own = old == null && !typed && words.Length > 0 && !words.Contains('\n'); // the user's own words stay
        if (AskNote(words.Length < 80 && !words.Contains('\n') ? words : "") is { } to)
        {
            if (typed) e.SelectTyped("[[");
            e.SetLink(NoteLink.To(to.Id), own ? null : to.Title);
        }
        e.Focus();
        UpdateToolbar();
    }

    private string? NameOfNote(string id) => _work.Find(id) is { } n ? n.Title + (n.Place switch { NotePlace.Archive => " (in the archive)", NotePlace.Bin => " (in the Recycle Bin)", _ => "" }) : _work.BinderOfId(id) is { IsLocked: true } b ? $"A note in the binder \"{b.Name}\", which is locked" : null;
}
