using System.Collections.ObjectModel;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Editing;

namespace ReadyNotes.Services;

/// <summary>All notes and binders, which are open in tabs, and everything that can be done with them.</summary>
public sealed partial class Workspace
{
    private readonly Dictionary<string, Note> _notes = [];
    private readonly Dictionary<string, NoteFolder> _folders = [];
    private readonly Dictionary<string, NotePage> _pages = [];
    private readonly Stack<string> _closed = [];

    public NoteStore Store { get; }
    public AppSettings Settings { get; }
    public SpellDictionary Words { get; }
    public ObservableCollection<Binder> Binders { get; } = [];
    public Binder Binder { get; private set; } = null!;
    /// <summary>The tabs of the binder that is shown, in order.</summary>
    public ObservableCollection<Note> Tabs { get; } = [];
    public IReadOnlyCollection<Note> Notes => _notes.Values;
    public IEnumerable<NotePage> Pages => _pages.Values;
    public bool IsFirstStart { get; }

    /// <summary>A note came, went, moved or changed: lists of notes show something else now.</summary>
    public event Action? NotesChanged;
    public event Action<NotePage>? PageChanged;
    public event Action<Exception>? PageFailed;

    public static readonly string[] Colors = ["#E5484D", "#F76B15", "#E2A610", "#46A758", "#12A594", "#3E8EF0", "#8E4EC6", "#E54596"];

    public Workspace(NoteStore store)
    {
        Store = store;
        Settings = AppSettings.Parse(store.Setting("app"));
        Words = new SpellDictionary(store);
        LoadFormats();
        IsFirstStart = store.Setting("app") == null;
        Load();
        if (Binders.Count == 0) Binders.Add(Add(new Binder { Id = Note.NewId(), Name = "Main", Color = Colors[5] }));
        Use(Binders.FirstOrDefault(p => p.Id == Settings.Binder) ?? Binders[0]);
        if (IsFirstStart && _notes.Count == 0) Welcome();
        SaveSettings();
    }

    private Binder Add(Binder p) { Store.SaveBinder(p); return p; }

    private void Load()
    {
        Binders.Clear();
        _notes.Clear();
        _folders.Clear();
        foreach (var p in Store.LoadBinders()) Binders.Add(p);
        LoadNotes(null);
        LoadReminders();
    }

    // Of one binder, or of all that aren't locked
    private void LoadNotes(string? binder)
    {
        foreach (var f in Store.LoadFolders(binder)) _folders[f.Id] = f;
        foreach (var n in Store.LoadNotes(binder))
        {
            _notes[n.Id] = n;
            if (n.FolderId != null && FolderOf(n) == null) n.FolderId = null; // one that is gone, or in another binder
        }
    }

    /// <summary>Reads everything again, after a backup was restored.</summary>
    public void Reload()
    {
        _pages.Clear();
        _closed.Clear();
        Load();
        LoadFormats(fromBackup: true);
        Use(Binders.FirstOrDefault(p => p.Id == Binder.Id) ?? Binders[0]);
        SaveSettings();
        NotesChanged?.Invoke();
        Reloaded?.Invoke();
    }

    public event Action? Reloaded;

    public void SaveSettings()
    {
        Settings.Binder = Binder.Id;
        Store.SaveSetting("app", Settings.ToJson());
    }


    public Note? Find(string? id) => id != null && _notes.TryGetValue(id, out var n) ? n : null;

    public Binder BinderOf(Note n) => Binders.FirstOrDefault(b => b.Id == n.BinderId) ?? Binder;
    public Binder BinderOf(NoteFolder f) => Binders.FirstOrDefault(b => b.Id == f.BinderId) ?? Binder;

    // ---- Binders -----------------------------------------------------------------------------------------------------

    private void Use(Binder p)
    {
        Binder = p;
        Tabs.Clear();
        foreach (var n in _notes.Values.Where(n => n.BinderId == p.Id && n.Tab != null && n.Place == NotePlace.Notes).OrderBy(n => n.Tab)) Tabs.Add(n);
    }

    /// <summary>Shows another binder, with the tabs it had.</summary>
    public void Switch(Binder p)
    {
        if (p == Binder) return;
        SaveAll();
        Use(p);
        SaveSettings();
        NotesChanged?.Invoke();
    }

    /// <param name="id">For a binder whose notes are read before it is there.</param>
    public Binder NewBinder(string name, string? color, string? id = null)
    {
        var p = new Binder { Id = id ?? Note.NewId(), Name = name.Trim(), Color = color, Position = Binders.Count == 0 ? 0 : Binders.Max(x => x.Position) + 1 };
        Binders.Add(Add(p));
        NotesChanged?.Invoke();
        return p;
    }

    public void ChangeBinder(Binder p, string name, string? color)
    {
        if (!string.IsNullOrWhiteSpace(name)) p.Name = name.Trim();
        p.Color = color;
        Store.SaveBinder(p);
        NotesChanged?.Invoke();
    }

    /// <summary>Moves a binder some places up or down in the list.</summary>
    public void MoveBinder(Binder p, int by) => MoveBinderTo(p, Math.Clamp(Binders.IndexOf(p) + by, 0, Binders.Count - 1));

    /// <summary>Puts a binder above another one, or with none below them all.</summary>
    public void PlaceBinder(Binder p, Binder? before)
    {
        if (before == p) return;
        int at = Binders.IndexOf(p), to = before == null ? Binders.Count : Binders.IndexOf(before);
        MoveBinderTo(p, to > at ? to - 1 : to);
    }

    private void MoveBinderTo(Binder p, int to)
    {
        int at = Binders.IndexOf(p);
        if (at == to) return;
        Binders.Move(at, to);
        for (int i = 0; i < Binders.Count; i++) if (Binders[i].Position != i) { Binders[i].Position = i; Store.SaveBinder(Binders[i]); }
        NotesChanged?.Invoke();
    }

    public IEnumerable<Note> In(Binder p) => _notes.Values.Where(n => n.BinderId == p.Id);

    /// <summary>Removes a binder. All its notes, archived and deleted ones too, move to another one.</summary>
    public void RemoveBinder(Binder p, Binder to)
    {
        if (p == to || Binders.Count < 2 || p.IsLocked || to.IsLocked) return;
        var notes = In(p).ToList();
        // Its folders move along, unless there is one with that name
        foreach (var f in FoldersIn(p).Where(f => FolderNamed(to, f.Name) == null).ToList())
        {
            (f.BinderId, f.Order) = (to.Id, null);
            Store.SaveFolder(f);
        }
        MoveTo(notes, to);
        foreach (var f in FoldersIn(p).ToList()) { _folders.Remove(f.Id); Store.RemoveFolder(f.Id); }
        if (Binder == p) Switch(to);
        Binders.Remove(p);
        Store.RemoveBinder(p.Id);
        if (_formats.Binders.Remove(p.Id)) SaveFormats();
        if (Settings.Folded.Remove(p.Id)) SaveSettings();
        NotesChanged?.Invoke();
    }

    /// <summary>Moves notes to another binder; those in tabs are in tabs there too, and in a folder with the same name if there is one.</summary>
    public void MoveTo(IEnumerable<Note> notes, Binder to)
    {
        if (to.IsLocked) return;
        int next = In(to).Max(n => n.Tab) + 1 ?? 0;
        foreach (var n in notes.Where(n => n.BinderId != to.Id).OrderBy(n => n.Tab ?? int.MaxValue).ToList())
        {
            if (n.BinderId == Binder.Id) Tabs.Remove(n);
            var there = n.FolderId != null && _folders.TryGetValue(n.FolderId, out var f) ? FolderNamed(to, f.Name)?.Id : null;
            if (there == null || there != n.FolderId) n.Order = null; // in a folder that came along, it keeps its place
            n.FolderId = there;
            n.BinderId = to.Id;
            if (n.Tab != null) n.Tab = next++;
            if (to == Binder && n.Tab != null && n.Place == NotePlace.Notes) Tabs.Add(n);
            Store.SaveNote(n);
            if (_pages.TryGetValue(n.Id, out var open)) Dress(open); // the other binder may have another look
        }
        Number();
        NotesChanged?.Invoke();
    }

    // ---- Pages and saving ---------------------------------------------------------------------------------------------

    public NotePage PageOf(Note n)
    {
        if (_pages.TryGetValue(n.Id, out var page)) return page;
        page = new NotePage(n, Store, LookOf(n));
        page.Changed += p => { PageChanged?.Invoke(p); };
        page.Failed += (_, e) => PageFailed?.Invoke(e);
        Dress(page);
        _pages[n.Id] = page;
        PageOpened?.Invoke(page);
        return page;
    }

    /// <summary>A note was opened in an editor.</summary>
    public event Action<NotePage>? PageOpened;
    /// <summary>Says whether a note is still needed when its tab is closed: one with a post-it on the desktop is.</summary>
    public Func<Note, bool>? InUse { get; set; }

    public void Dress(NotePage page)
    {
        var (e, format) = (page.Editor, FormatOf(page.Note.BinderId));
        e.SetLook(format.Look);
        e.UsualPage = format.Page;
        e.Title = page.Note.Title;
        e.Numbered = Settings.LineNumbers;
        e.Dotted = Settings.LineDots;
        e.Paged = Settings.ShowPages;
        e.Wrap = Settings.WordWrap;
        e.Zoom = Settings.Zoom;
        e.FormatAsTyped = Settings.FormatAsTyped;
        e.SpellCheck.IsEnabled = Settings.SpellCheck;
        Words.Attach(e); // another font or a switched on spell check comes with a new checker
    }

    /// <summary>Makes the settings count in every open note.</summary>
    public void DressAll() { foreach (var p in _pages.Values) Dress(p); }

    /// <summary>Hands everything that isn't yet to the store. (Usually nothing: it goes there as it is typed.)</summary>
    public void SaveAll()
    {
        foreach (var p in _pages.Values)
        {
            p.SaveNow();
            if (p.KeepPlace()) Store.SaveNote(p.Note);
        }
    }

    public string DocOf(Note n)
    {
        if (_pages.TryGetValue(n.Id, out var page)) page.SaveNow();
        return Store.LoadDoc(n.Id);
    }

    public NoteDoc Read(Note n)
    {
        try { return DocXml.Read(DocOf(n)); }
        catch (System.Xml.XmlException) { return NoteDoc.FromText(n.Text); }
    }

    // ---- Tabs ---------------------------------------------------------------------------------------------------------

    private void Number()
    {
        for (int i = 0; i < Tabs.Count; i++)
            if (Tabs[i].Tab != i) { Tabs[i].Tab = i; Store.SaveNote(Tabs[i]); }
    }

    /// <param name="binder">The binder it goes in; with none, the one that is shown.</param>
    public Note NewNote(NoteDoc? contents = null, string? title = null, int? at = null, Binder? binder = null)
    {
        var n = new Note { Id = Note.NewId(), BinderId = (binder ?? Binder).Id, Modified = DateTime.UtcNow, CustomTitle = title };
        _notes[n.Id] = n;
        if (n.BinderId == Binder.Id) { Tabs.Insert(Math.Clamp(at ?? Tabs.Count, 0, Tabs.Count), n); n.Tab = Tabs.IndexOf(n); }
        else n.Tab = NextTabIn(n.BinderId);
        Store.SaveNote(n);
        Number();
        if (contents != null)
        {
            // A copy of a note doesn't put copies of its post-its on the desktop
            for (int i = 0; i < contents.Stickies.Count; i++) contents.Stickies[i] = contents.Stickies[i] with { Desk = null };
            n.Text = PlainText.OfNote(contents);
            n.AutoTitle = PlainText.TitleOf(n.Text);
            Store.SaveContent(n, DocXml.Write(contents));
        }
        NotesChanged?.Invoke();
        return n;
    }

    /// <summary>
    /// Adds many notes at once, as they come out of a folder. They stand in the list in the order given, each in the folder that
    /// is named with it, if any; none of them gets a tab, as there may be hundreds.
    /// </summary>
    public List<Note> AddNotes(Binder binder, IReadOnlyList<(string Title, NoteDoc Doc, string Folder)> contents)
    {
        var now = DateTime.UtcNow;
        var folders = new Dictionary<string, NoteFolder>();
        var made = new List<(Note Note, string Doc)>();
        foreach (var (title, doc, within) in contents)
        {
            if (within.Length > 0 && !folders.ContainsKey(within))
            {
                var f = FolderNamed(binder, within) ?? new NoteFolder { Id = Note.NewId(), BinderId = binder.Id, Name = within };
                if (_folders.TryAdd(f.Id, f)) Store.SaveFolder(f);
                folders[within] = f;
            }
            var at = now.AddMilliseconds(-made.Count); // the first one counts as the newest, so it stands on top
            var n = new Note { Id = Note.NewId(), BinderId = binder.Id, Created = at, Modified = at, CustomTitle = title, FolderId = within.Length > 0 ? folders[within].Id : null, Text = PlainText.OfNote(doc) };
            n.AutoTitle = PlainText.TitleOf(n.Text);
            _notes[n.Id] = n;
            made.Add((n, DocXml.Write(doc)));
        }
        Store.AddNotes(made);
        NotesChanged?.Invoke();
        return [.. made.Select(m => m.Note)];
    }

    public void OpenTab(Note n)
    {
        bool here = n.BinderId == Binder.Id;
        if (n.Place != NotePlace.Notes || (here ? Tabs.Contains(n) : n.Tab != null)) return;
        if (here) { Tabs.Add(n); Number(); }
        else { n.Tab = NextTabIn(n.BinderId); Store.SaveNote(n); }
        NotesChanged?.Invoke();
    }

    // Behind the tabs a binder has that isn't shown
    private int NextTabIn(string binder) => _notes.Values.Where(n => n.BinderId == binder).Max(n => n.Tab) + 1 ?? 0;

    public void MoveTab(int from, int to)
    {
        if (from == to || from < 0 || to < 0 || from >= Tabs.Count || to >= Tabs.Count) return;
        Tabs.Move(from, to);
        Number();
    }

    /// <summary>Closes a tab. The note stays; only one with nothing in it goes for good.</summary>
    public void CloseTab(Note n)
    {
        int at = Tabs.IndexOf(n);
        if (at < 0) return;
        LetGo(n);
        Tabs.RemoveAt(at);
        n.Tab = null;
        if (n.IsBlank && !HasPicture(n)) Forget([n]);
        else { Store.SaveNote(n); _closed.Push(n.Id); }
        Number();
        NotesChanged?.Invoke();
    }

    private bool HasPicture(Note n) => Store.LoadDoc(n.Id) is var doc && (doc.Contains("<img", StringComparison.Ordinal) || doc.Contains("<sh ", StringComparison.Ordinal) || doc.Contains(DocXml.StampMark, StringComparison.Ordinal));

    private void LetGo(Note n)
    {
        if (!_pages.TryGetValue(n.Id, out var page)) return;
        page.SaveNow();
        if (page.KeepPlace()) Store.SaveNote(n);
        if (InUse?.Invoke(n) != true) _pages.Remove(n.Id);
    }

    /// <summary>A note isn't needed any longer that wasn't let go of when its tab was closed.</summary>
    public void LetGoUnused(Note n) { if (n.Tab == null) LetGo(n); }

    public Note? Reopen()
    {
        while (_closed.TryPop(out var id))
            if (Find(id) is { Place: NotePlace.Notes } n && n.BinderId == Binder.Id && !Tabs.Contains(n)) { OpenTab(n); return n; }
        return null;
    }

    // ---- What can be done with notes ----------------------------------------------------------------------------------

    public void Rename(Note n, string? title) { n.CustomTitle = title; Store.SaveNote(n); NotesChanged?.Invoke(); }
    public void SetColor(IEnumerable<Note> notes, string? color) { foreach (var n in notes) { n.Color = color; Store.SaveNote(n); } NotesChanged?.Invoke(); }
    public void SetPinned(IEnumerable<Note> notes, bool pinned)
    {
        foreach (var n in notes)
        {
            n.Pinned = pinned;
            if (pinned && Settings.ListOrder == ListOrder.Own) n.Order = null; // to the top there too
            Store.SaveNote(n);
        }
        NotesChanged?.Invoke();
    }

    public Note Duplicate(Note n)
    {
        var copy = NewNote(Read(n), n.CustomTitle == null ? null : n.CustomTitle + " (copy)", Tabs.IndexOf(n) is >= 0 and var at ? at + 1 : null, BinderOf(n));
        (copy.Color, copy.FolderId) = (n.Color, n.FolderId);
        Store.SaveNote(copy);
        NotesChanged?.Invoke();
        return copy;
    }

    private void Move(IEnumerable<Note> notes, Action<Note> change)
    {
        foreach (var n in notes.ToList())
        {
            LetGo(n);
            Tabs.Remove(n);
            change(n);
            Store.SaveNote(n);
        }
        Number();
        NotesChanged?.Invoke();
    }

    public void Archive(IEnumerable<Note> notes) => Move(notes, n => { n.Archived = DateTime.UtcNow; n.Tab = null; });

    /// <summary>A note with no name and nothing in it. It isn't worth keeping, so the recycle bin doesn't take it.</summary>
    public bool IsEmpty(Note n)
    {
        if (_pages.TryGetValue(n.Id, out var page)) page.SaveNow();
        return n.IsBlank && !HasPicture(n);
    }

    public void ToBin(IEnumerable<Note> notes)
    {
        var list = notes.ToList();
        var blank = list.Where(IsEmpty).ToList();
        Move(list.Except(blank), n => { n.Deleted = DateTime.UtcNow; n.Tab = null; });
        if (blank.Count > 0) DeleteForGood(blank);
    }

    /// <summary>Takes notes out of the archive or the recycle bin. One that was archived before it was deleted is archived again.</summary>
    public void Restore(IEnumerable<Note> notes) => Move(notes, n => { if (n.Deleted != null) n.Deleted = null; else n.Archived = null; });

    public void DeleteForGood(IEnumerable<Note> notes)
    {
        var list = notes.ToList();
        foreach (var n in list) { _pages.Remove(n.Id); Tabs.Remove(n); }
        Forget(list);
        Number();
        NotesChanged?.Invoke();
    }

    private void Forget(List<Note> notes)
    {
        foreach (var n in notes) { _notes.Remove(n.Id); ForgetReminders(n); }
        Store.Remove(notes.Select(n => n.Id));
    }

    // ---- Post-its -----------------------------------------------------------------------------------------------------

    private readonly Dictionary<StuckNote, string> _namedFor = [];

    /// <summary>Writes what a post-it says at the top of its note and takes the post-it away. The note keeps its name, though another line comes first now. False when there was nothing on it.</summary>
    public bool TakeIn(NotePage page, StuckNote s)
    {
        page.SaveNow();
        var name = page.Editor.IsTextBlank ? "" : page.Note.AutoTitle;
        if (!page.Editor.TakeIn(s)) return false;
        KeepName(s, page.Note, name);
        MoveReminder(page.Note, s, toNote: true);
        return true;
    }

    // What a post-it says is in the note now, so its reminder is about the note
    private void MoveReminder(Note n, StuckNote s, bool toNote)
    {
        var (from, to) = toNote ? (s.Id, "") : ("", s.Id);
        if (toNote) _movedDue.Remove(s);
        if (ReminderOf(n, from) is not { } r || ReminderOf(n, to) != null || !toNote && (!_movedDue.Remove(s, out var due) || due != r.Due)) return;
        if (toNote) _movedDue[s] = r.Due;
        Remind(n.Id, to, r.Due);
        Remind(n.Id, from, null);
    }

    private readonly Dictionary<StuckNote, DateTime> _movedDue = [];

    private void KeepName(StuckNote s, Note n, string name)
    {
        if (n.CustomTitle != null || name.Length == 0) return;
        _namedFor[s] = name;
        Rename(n, name);
    }

    /// <summary>That was undone: the post-it is back, and the note goes by its first line again. Or it was done once more.</summary>
    public void TakenBack(NotePage page, StuckNote s, bool back)
    {
        MoveReminder(page.Note, s, toNote: !back);
        if (!back) { KeepName(s, page.Note, page.Note.AutoTitle); return; }
        if (_namedFor.Remove(s, out var name) && page.Note.CustomTitle == name) Rename(page.Note, null);
    }

    // ---- The first note -----------------------------------------------------------------------------------------------

    private void Welcome()
    {
        var n = NewNote(MarkdownParser.Parse("""
            # Welcome to Ready Notes

            Everything you type is saved the moment you type it. There is no Save button to remember, and nothing is lost when the app or the PC stops.

            ## Good to know
            - **New note:** Ctrl+T, or the + beside the tabs. Closing a tab keeps the note in the list on the left.
            - **Rows of tabs:** the button next to the + sets how many tabs go in each row.
            - **Binders:** sets of notes, all in the list on the left. Each has its own tabs. The buttons above the list make a new note, folder or binder.
            - **Archive and Recycle Bin:** below the list on the left. Notes stay there until you bring them back or delete them for good.
            - **Search:** Ctrl+F in this note, Ctrl+Shift+F in all of them.
            - **Older versions:** Tools > Version history shows what a note said before.
            - **Backups:** Tools > Settings > Backup. Choose the folder, the days and the time.

            ## For notes you use with Claude
            - What you copy from Claude keeps its headings, lists, tables and code when you paste it here.
            - Type `# `, `- `, `1. `, `[] ` or `> ` at the start of a line to format it as you go.

            - [ ] Click this box to tick it
            - [ ] Move this note to the Recycle Bin when you don't need it
            """));
        Binder.ActiveNote = n.Id;
        Store.SaveBinder(Binder);
    }
}
