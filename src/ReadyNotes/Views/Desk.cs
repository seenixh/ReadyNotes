using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ReadyNotes.Controls;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Editing;
using ReadyNotes.Services;

namespace ReadyNotes.Views;

/// <summary>
/// What the app has on the desktop beside its window: the post-its that were pulled off their notes, and the messages of
/// reminders. Both can be there without the window.
/// </summary>
public sealed class Desk
{
    private readonly Workspace _work;
    private readonly Dictionary<(string Note, string Sticky), DeskWindow> _windows = [];
    private readonly HashSet<string> _with = []; // the notes that have one on the desktop
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);
    private HashSet<Reminder> _said = [];
    private bool _checking;

    public Desk(Workspace work)
    {
        CompactMenus.Start();
        _work = work;
        _work.InUse = n => n.Place == NotePlace.Notes && _windows.Keys.Any(k => k.Note == n.Id);
        _work.PageOpened += page => { page.Editor.StickiesChanged += () => Follow(page); Follow(page); };
        _work.NotesChanged += Check;
        _work.Locking += b => { foreach (var n in _work.In(b).ToList()) { _with.Remove(n.Id); Clear(n.Id); } Changed?.Invoke(); };
        _work.Unlocked += _ => { Look(); Remind(); };
        _work.Reloaded += () => { _with.Clear(); foreach (var id in _windows.Keys.Select(k => k.Note).Distinct().ToList()) Clear(id); Look(); Remind(); };
        _work.RemindersChanged += () => { foreach (var w in _windows.Values) ShowDue(w); if (_started) Remind(); };
        _timer.Tick += (_, _) => Remind();
        Sure = (owner, title, text, yes) => Dialogs.Confirm(owner, title, text, yes);
        AskWhen = (owner, about, now) => new RemindWindow(about, now) { Owner = owner } is var w && w.ShowDialog() == true ? (true, w.Due) : (false, null);
    }

    private bool _started;

    /// <summary>Puts the post-its where they were left, and starts to look after the reminders.</summary>
    public void Start()
    {
        _started = true;
        Look();
        Remind();
    }

    /// <summary>A note is to be shown in the app's window, with the post-it on it that has this name.</summary>
    public event Action<Note, string>? OpenWanted;
    /// <summary>A reminder is about a note in a locked binder, and the user wants to see it.</summary>
    public event Action<Binder>? UnlockWanted;
    /// <summary>There is more or less on the desktop than before.</summary>
    public event Action? Changed;

    /// <summary>Asks a question of yes or no: the window it is for, title, text, and the name of the button that says yes. (Tests answer it themselves.)</summary>
    public Func<Window, string, string, string, bool> Sure { get; set; }
    /// <summary>Asks when there should be a reminder: about what, and when there is one now. No time takes it away.</summary>
    public Func<Window, string, DateTime?, (bool Set, DateTime? Due)> AskWhen { get; set; }

    public IReadOnlyCollection<DeskWindow> Windows => _windows.Values;
    public ReminderWindow? Messages { get; private set; }
    /// <summary>Whether nothing is there that needs the app, so that it can end with its window.</summary>
    public bool IsEmpty => _windows.Count == 0 && Messages == null;
    /// <summary>For tests, whose windows are off the screen.</summary>
    internal bool AnyPlace { get; set; }

    internal void ShowNote(Note n, string sticky) => OpenWanted?.Invoke(n, sticky);

    // ---- Post-its -----------------------------------------------------------------------------------------------------

    // Those that were on the desktop before
    private void Look()
    {
        _with.UnionWith(_work.Store.NotesOnDesktop());
        Check();
    }

    // Notes come and go: those in the archive and the recycle bin have nothing on the desktop, until they are taken out of there
    private void Check()
    {
        if (_checking) return;
        _checking = true;
        try
        {
            foreach (var id in _with.ToList())
                if (_work.Find(id) is not { } n) { _with.Remove(id); Clear(id); }
                else if (n.Place != NotePlace.Notes) { if (Clear(id)) _work.LetGoUnused(n); }
                else if (!_windows.Keys.Any(k => k.Note == id)) Follow(_work.PageOf(n));
        }
        finally { _checking = false; }
    }

    private bool Clear(string note)
    {
        var those = _windows.Where(w => w.Key.Note == note).ToList();
        foreach (var (key, w) in those) { _windows.Remove(key); w.Close(); }
        if (those.Count > 0) Changed?.Invoke();
        return those.Count > 0;
    }

    // The windows show what the note says is on the desktop
    private void Follow(NotePage page)
    {
        var n = page.Note;
        if (n.Place != NotePlace.Notes || _work.Find(n.Id) != n) return;
        var there = page.Editor.Stickies.Where(s => s.Desk != null).ToList();
        bool changed = false;
        foreach (var (key, w) in _windows.Where(w => w.Key.Note == n.Id && !there.Any(s => s.Id == w.Key.Sticky)).ToList()) { _windows.Remove(key); w.Close(); changed = true; }
        foreach (var s in there)
        {
            if (_windows.TryGetValue((n.Id, s.Id), out var w)) { w.Use(page, s); ShowDue(w); continue; }
            w = _windows[(n.Id, s.Id)] = new DeskWindow(this, page, s);
            ShowDue(w);
            w.Show();
            changed = true;
        }
        if (there.Count > 0) _with.Add(n.Id);
        else if (_with.Remove(n.Id)) page.Editor.Dispatcher.BeginInvoke(() => { if (InStore(n) && !_with.Contains(n.Id)) _work.LetGoUnused(n); });
        if (changed) Changed?.Invoke();
    }

    private bool InStore(Note n) => _work.Find(n.Id) == n;

    /// <summary>Pulls a post-it off its note and leaves it on the desktop.</summary>
    /// <param name="corner">Its upper left corner on the screen.</param>
    /// <param name="held">The mouse still has it.</param>
    public DeskWindow? Put(NotePage page, StuckNote s, Point corner, bool held = false)
    {
        if (page.Editor.IsReadOnly || !page.Editor.Stickies.Contains(s)) return null;
        page.Editor.SetDesk(s, new DeskPlace(Math.Round(corner.X), Math.Round(corner.Y)));
        if (!_windows.TryGetValue((page.Note.Id, s.Id), out var w)) return null;
        w.UpdateLayout();
        if (held) w.Carry(); else w.Write();
        return w;
    }

    /// <summary>Puts a post-it back on its note, where it was.</summary>
    public void Back(NotePage page, StuckNote s) => page.Editor.SetDesk(s, null);

    internal void TakeIn(NotePage page, StuckNote s) => _work.TakeIn(page, s);

    /// <summary>Takes a post-it away without adding it to the note, after a question when something is on it.</summary>
    public bool ThrowAway(NotePage page, StuckNote s, Func<string, string, string, bool> sure)
    {
        if (!s.IsBlank && !sure("Throw the post-it away", "Throw this post-it away with what is on it? It isn't added to the note.", "Throw away")) return false;
        _work.Remind(page.Note.Id, s.Id, null);
        page.Editor.RemoveSticky(s);
        return true;
    }

    /// <summary>Brings all of them in front of what covers them.</summary>
    public void BringToFront()
    {
        foreach (var w in _windows.Values)
        {
            bool top = w.Topmost;
            w.Topmost = true;
            w.Topmost = top;
        }
    }

    internal void Attach(TextBox box) => _work.Words.Attach(box);

    /// <summary>Gives them the font of the notes, and spell check when that is on.</summary>
    public void Dress() { foreach (var w in _windows.Values) w.Dress(); }

    public DeskWindow? WindowOf(StuckNote s) => _windows.Values.FirstOrDefault(w => w.Sticky == s);

    // ---- The menu of a post-it ------------------------------------------------------------------------------------------

    internal void Menu(DeskWindow w, UIElement? below) =>
        MenuOf(w, w.Page, w.View, below, () => TakeIn(w.Page, w.Sticky), () => ThrowAway(w.Page, w.Sticky, (title, text, yes) => Sure(w, title, text, yes))).IsOpen = true;

    /// <summary>What can be done with a post-it, on its note or on the desktop.</summary>
    internal ContextMenu MenuOf(Window owner, NotePage page, StickyView view, UIElement? below, Action takeIn, Action throwAway)
    {
        var (box, note, desk) = (view.Box, view.Note, owner as DeskWindow);
        var menu = new ContextMenu { PlacementTarget = below ?? view, Placement = below == null ? PlacementMode.MousePoint : PlacementMode.Bottom };
        if (below == null && !Mouse.DirectlyOver.IsIn(view)) (menu.PlacementTarget, menu.Placement) = (box, PlacementMode.Center); // from the keyboard
        if (!box.IsReadOnly)
        {
            if (below == null && box.IsKeyboardFocusWithin) AddSpelling(menu, box);
            menu.Add("Add to the top of the note", takeIn, !note.IsBlank).FontWeight = FontWeights.SemiBold;
            if (desk == null) menu.Add("Put it on the desktop", () => view.Across.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)));
            else
            {
                menu.Add("Put it back on its note", () => Back(page, note));
                menu.Add("Open its note", () => ShowNote(page.Note, note.Id));
                menu.Add("Keep it on top of other windows", () => page.Editor.SetDesk(note, note.Desk!.Value with { OnTop = desk.Topmost = !desk.Topmost }), isChecked: desk.Topmost);
            }
            var due = _work.ReminderOf(page.Note, note.Id)?.Due.ToLocalTime();
            menu.Add(due is { } at ? $"Reminder: {Times.Say(at, DateTime.Now)}..." : "Remind me...", () => Remind(owner, page.Note, note));
            var colors = menu.Add("Color");
            foreach (var (name, paper, strip) in Documents.Sticky.Colors)
            {
                var item = colors.Add(name, () => { page.Editor.SetColor(note, name); _work.Settings.StickyColor = name; _work.SaveSettings(); }, isChecked: note.Color == name);
                item.Icon = new Border { Width = 13, Height = 13, CornerRadius = new CornerRadius(2), Background = NoteColor.Brush(paper), BorderBrush = NoteColor.Brush(strip), BorderThickness = new Thickness(1.5) };
            }
            menu.Line();
        }
        void Command(string header, RoutedUICommand command) => menu.Items.Add(new MenuItem { Header = header, Command = command, CommandTarget = box });
        if (!box.IsReadOnly) { Command("Undo", ApplicationCommands.Undo); Command("Redo", ApplicationCommands.Redo); menu.Line(); Command("Cut", ApplicationCommands.Cut); }
        Command("Copy", ApplicationCommands.Copy);
        if (!box.IsReadOnly)
        {
            Command("Paste", ApplicationCommands.Paste);
            menu.Line();
            menu.Add(note.IsBlank ? "Throw away" : "Throw away...", throwAway);
        }
        return menu;
    }

    private void AddSpelling(ContextMenu menu, TextBox box)
    {
        int at = Mouse.DirectlyOver.IsIn(box) && box.GetCharacterIndexFromPoint(Mouse.GetPosition(box), false) is >= 0 and var under ? under : box.CaretIndex;
        if (!box.SpellCheck.IsEnabled || box.GetSpellingError(at) is not { } error) return;
        int start = box.GetSpellingErrorStart(at), length = box.GetSpellingErrorLength(at);
        foreach (var one in error.Suggestions.Take(6).ToList()) menu.Add(MenuHelp.Plain(one), () => error.Correct(one)).FontWeight = FontWeights.SemiBold;
        if (menu.Items.Count == 0) menu.Add("No suggestions", enabled: false);
        menu.Line();
        if (start >= 0 && length > 0) { var word = box.Text.Substring(start, length); menu.Add($"Add \"{MenuHelp.Plain(word)}\" to my words", () => _work.Words.Add(word)); }
        menu.Add("Ignore on this post-it", error.IgnoreAll);
        menu.Line();
    }

    // ---- Reminders ----------------------------------------------------------------------------------------------------

    /// <summary>What time it is. (Tests have one of their own.)</summary>
    internal Func<DateTime> Now { get; set; } = () => DateTime.Now;
    /// <summary>Makes the sound of a reminder. (Tests are quiet.)</summary>
    internal Action Ring { get; set; } = () => { if (!AppPaths.IsTestCopy) PlaySound("Notification.Reminder", IntPtr.Zero, 0x1 | 0x10000); };

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern bool PlaySound(string name, IntPtr module, int how);

    private void ShowDue(DeskWindow w) => w.View.ShowDue(_work.ReminderOf(w.Page.Note, w.Sticky.Id)?.Due.ToLocalTime());

    /// <summary>Asks when to be reminded of a note, or of a post-it on it.</summary>
    public void Remind(Window owner, Note n, StuckNote? s = null)
    {
        Remind(owner, n, s?.Id ?? "", s == null || s.IsBlank ? n.Title : s.Text.Trim().Split('\n')[0].Trim());
    }

    internal void Remind(Window owner, Note n, string sticky, string name)
    {
        var (set, due) = AskWhen(owner, name, _work.ReminderOf(n, sticky)?.Due.ToLocalTime());
        if (set) _work.Remind(n.Id, sticky, due);
    }

    /// <summary>Shows what there is to be reminded of now, and plans for the next one.</summary>
    internal void Remind()
    {
        _timer.Stop();
        var now = Now();
        var due = _work.Due(now);
        if (due.Count == 0)
        {
            if (Messages is { } old) { Messages = null; old.Close(); Changed?.Invoke(); }
        }
        else
        {
            bool first = Messages == null;
            Messages ??= new ReminderWindow(this);
            Messages.Show(due, now);
            if (due.Any(d => !_said.Contains(d.Reminder))) { Log.Info("Showed a reminder"); Ring(); }
            if (first) Changed?.Invoke();
        }
        _said = [.. due.Select(d => d.Reminder)];
        // Not only at the next one: the clock can be set, and the PC can sleep
        var next = _work.Reminders.Where(r => r.Due > now.ToUniversalTime()).Min(r => (DateTime?)r.Due);
        if (next == null && due.Count == 0) return;
        _timer.Interval = TimeSpan.FromSeconds(next is { } at ? Math.Clamp((at - now.ToUniversalTime()).TotalSeconds + 0.05, 0.05, 20) : 20);
        _timer.Start();
    }

    internal void Done(Reminding one) => _work.Remind(one.Reminder.NoteId, one.Reminder.Sticky, null);
    internal void Later(Reminding one, DateTime due) => _work.Remind(one.Reminder.NoteId, one.Reminder.Sticky, due);

    internal void Open(Reminding one)
    {
        if (one.Note is { } n)
        {
            Done(one);
            ShowNote(n, one.Reminder.Sticky);
        }
        else if (_work.BinderOfId(one.Reminder.NoteId) is { } locked)
        {
            UnlockWanted?.Invoke(locked);
            if (!locked.IsLocked && _work.Find(one.Reminder.NoteId) is { } found) { Done(one); ShowNote(found, one.Reminder.Sticky); }
        }
    }

    // ---- The end --------------------------------------------------------------------------------------------------------

    /// <summary>The app ends. Everything is on the desktop again the next time.</summary>
    public void Leave()
    {
        _started = false;
        _timer.Stop();
        foreach (var w in _windows.Values.ToList()) w.Close();
        _windows.Clear();
        Messages?.Close();
        Messages = null;
    }
}
