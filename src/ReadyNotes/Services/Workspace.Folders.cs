using ReadyNotes.Core;
using ReadyNotes.Data;

namespace ReadyNotes.Services;

// The folders in the list of notes, and the order the list has
public sealed partial class Workspace
{
    public IEnumerable<NoteFolder> FoldersIn(Binder p) => _folders.Values.Where(f => f.BinderId == p.Id);

    public NoteFolder? FolderOf(Note n) => n.FolderId != null && _folders.TryGetValue(n.FolderId, out var f) && f.BinderId == n.BinderId ? f : null;

    public NoteFolder? FolderNamed(Binder p, string name) => FoldersIn(p).FirstOrDefault(f => f.Name.Equals(name.Trim(), StringComparison.CurrentCultureIgnoreCase));

    // ---- What the list shows ------------------------------------------------------------------------------------------

    public IEnumerable<Note> Sorted(IEnumerable<Note> notes) => Settings.ListOrder switch
    {
        ListOrder.Own => notes.OrderBy(n => n.Order ?? -1).ThenByDescending(n => n.Created),
        ListOrder.Name => notes.OrderByDescending(n => n.Pinned).ThenBy(n => n.Title, StringComparer.CurrentCultureIgnoreCase),
        _ => notes.OrderByDescending(n => n.Pinned).ThenByDescending(n => n.Modified),
    };

    /// <summary>The folders of a binder (with none, the one that is shown) and the notes that are in none, in the order of the list.</summary>
    public List<object> Outline(Binder? binder = null)
    {
        binder ??= Binder;
        var loose = Sorted(In(binder).Where(n => n.Place == NotePlace.Notes && FolderOf(n) == null)).ToList();
        var folders = FoldersIn(binder);
        // Dragged, they stand among each other; otherwise the folders come first, below what is pinned to the top
        if (Settings.ListOrder == ListOrder.Own)
            return [.. folders.Cast<object>().Concat(loose).OrderBy(o => (o is NoteFolder f ? f.Order : ((Note)o).Order) ?? -1)];
        folders = Settings.ListOrder == ListOrder.Name ? folders.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase) : folders.OrderBy(f => f.Order ?? -1).ThenBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase);
        return [.. loose.Where(n => n.Pinned), .. folders, .. loose.Where(n => !n.Pinned)];
    }

    public List<Note> NotesIn(NoteFolder f) => Sorted(_notes.Values.Where(n => n.Place == NotePlace.Notes && FolderOf(n) == f)).ToList();

    // ---- Changing it --------------------------------------------------------------------------------------------------

    /// <summary>Makes a folder with these notes in it, where the first of them stood. One with this name is used again.</summary>
    /// <param name="binder">The binder it goes in; with none, that of the note where it stands, or the one that is shown.</param>
    public NoteFolder NewFolder(string name, IReadOnlyList<Note> notes, Note? where = null, Binder? binder = null)
    {
        binder ??= where != null ? BinderOf(where) : Binder;
        var f = FolderNamed(binder, name);
        if (f == null)
        {
            f = new NoteFolder { Id = Note.NewId(), BinderId = binder.Id, Name = name.Trim(), Order = where != null && FolderOf(where) == null ? where.Order : null };
            _folders[f.Id] = f;
            Store.SaveFolder(f);
        }
        PutIn(notes, f);
        return f;
    }

    /// <summary>Puts notes into a folder, also one of another binder, or with none beside the folders.</summary>
    public void PutIn(IReadOnlyList<Note> notes, NoteFolder? folder)
    {
        if (folder != null && notes.Any(n => n.BinderId != folder.BinderId)) MoveTo(notes, BinderOf(folder));
        foreach (var n in notes.Where(n => n.FolderId != folder?.Id))
        {
            (n.FolderId, n.Order) = (folder?.Id, null);
            Store.SaveNote(n);
        }
        NotesChanged?.Invoke();
    }

    public void ChangeFolder(NoteFolder f, string? name = null, bool? folded = null)
    {
        if (!string.IsNullOrWhiteSpace(name)) f.Name = name.Trim();
        f.Folded = folded ?? f.Folded;
        Store.SaveFolder(f);
        NotesChanged?.Invoke();
    }

    /// <summary>Removes a folder. Its notes stay, and stand where it stood.</summary>
    public void RemoveFolder(NoteFolder f)
    {
        var inside = NotesIn(f);
        if (inside.Count > 0 && Settings.ListOrder == ListOrder.Own)
        {
            var top = Outline(BinderOf(f));
            int at = top.IndexOf(f);
            foreach (var n in inside) n.FolderId = null;
            top.RemoveAt(at);
            top.InsertRange(at, inside);
            Number(top);
        }
        foreach (var n in _notes.Values.Where(n => n.FolderId == f.Id || inside.Contains(n)))
        {
            n.FolderId = null;
            if (Settings.ListOrder != ListOrder.Own) n.Order = null;
            Store.SaveNote(n);
        }
        _folders.Remove(f.Id);
        Store.RemoveFolder(f.Id);
        NotesChanged?.Invoke();
    }

    /// <summary>
    /// Brings notes and folders to a binder, and gives them back. A folder takes its notes along, the archived and deleted
    /// ones too; where the binder has a folder of that name, they go in there and it stands for the one that came.
    /// </summary>
    private List<object> Bring(IReadOnlyList<object> what, Binder to)
    {
        var there = new List<object>();
        foreach (var f in what.OfType<NoteFolder>())
        {
            if (f.BinderId == to.Id) { there.Add(f); continue; }
            var (inside, same) = (_notes.Values.Where(n => n.FolderId == f.Id).ToList(), FolderNamed(to, f.Name));
            List<object> order = same == null ? [] : [.. NotesIn(f), .. NotesIn(same)];
            if (same == null) { (f.BinderId, f.Order) = (to.Id, null); Store.SaveFolder(f); }
            MoveTo(inside, to);
            if (same != null) { _folders.Remove(f.Id); Store.RemoveFolder(f.Id); }
            if (Settings.ListOrder == ListOrder.Own) Number(order);
            there.Add(same ?? f);
        }
        var notes = what.OfType<Note>().ToList();
        if (notes.Any(n => n.BinderId != to.Id)) MoveTo(notes, to);
        return [.. there, .. notes];
    }

    /// <summary>Puts notes and folders into a binder, beside its folders. (A note from another one goes in the folder it had, if there is one of that name.)</summary>
    public void PutIn(IReadOnlyList<object> what, Binder binder)
    {
        var here = what.OfType<Note>().Where(n => n.BinderId == binder.Id).ToList();
        Bring(what, binder);
        PutIn(here, null);
    }

    /// <summary>
    /// Puts notes, or a folder, at a place in the list: into a folder or beside the folders of a binder, before the note or
    /// folder given or at the end. From then on the list has the user's own order, starting with the one it has now.
    /// </summary>
    public void Arrange(IReadOnlyList<object> moved, NoteFolder? into, object? before, Binder? binder = null)
    {
        if (into != null) moved = [.. moved.OfType<Note>()];
        if (moved.Count == 0) return;
        binder = into != null ? BinderOf(into) : binder ?? (moved[0] is NoteFolder first ? BinderOf(first) : BinderOf((Note)moved[0]));
        moved = Bring(moved, binder);
        List<object> now = into == null ? Outline(binder) : [.. NotesIn(into)];
        // Dropped at one of those that move: before the next one that doesn't
        while (before != null && moved.Contains(before)) before = now.IndexOf(before) + 1 is > 0 and var next && next < now.Count ? now[next] : null;
        var then = now.Where(o => !moved.Contains(o)).ToList();
        then.InsertRange(before != null && then.IndexOf(before) is >= 0 and var at ? at : then.Count, moved);
        if (then.SequenceEqual(now)) return; // where it was
        if (Settings.ListOrder != ListOrder.Own) { KeepOrder(); Settings.ListOrder = ListOrder.Own; SaveSettings(); }
        foreach (var n in moved.OfType<Note>().Where(n => n.FolderId != into?.Id)) { n.FolderId = into?.Id; n.Order = null; }
        Number(then);
        NotesChanged?.Invoke();
    }

    // Gives everything, or what is in one binder, the place it has in the list now
    private void KeepOrder(Binder? only = null)
    {
        var lists = Binders.Where(b => only == null || b == only).SelectMany(b => FoldersIn(b).Select(f => NotesIn(f).Cast<object>().ToList()).Prepend(Outline(b))).ToList();
        foreach (var those in lists) Number(those);
    }

    /// <summary>Sorts the list another way. The user's own order is as they left it, or like the list now if they never made one.</summary>
    public void UseOrder(ListOrder order)
    {
        if (order == ListOrder.Own) foreach (var b in Binders.Where(b => In(b).All(n => n.Order == null)).ToList()) KeepOrder(b);
        Settings.ListOrder = order;
        SaveSettings();
        NotesChanged?.Invoke();
    }

    /// <summary>Moves a note, a folder or a binder one place up or down among those beside it.</summary>
    public void MoveBy(object what, int by)
    {
        if (what is Binder b) { MoveBinder(b, by); return; }
        var into = what is Note n ? FolderOf(n) : null;
        List<object> those = into != null ? [.. NotesIn(into)] : Outline(what is NoteFolder f ? BinderOf(f) : BinderOf((Note)what));
        int at = those.IndexOf(what), to = at + by;
        if (at < 0 || to < 0 || to >= those.Count) return;
        Arrange([what], into, by < 0 ? those[to] : to + 1 < those.Count ? those[to + 1] : null);
    }

    private void Number(IReadOnlyList<object> those)
    {
        for (int i = 0; i < those.Count; i++)
            if (those[i] is NoteFolder f) { if (f.Order != i) { f.Order = i; Store.SaveFolder(f); } }
            else if (those[i] is Note n && n.Order != i) { n.Order = i; Store.SaveNote(n); }
    }
}
