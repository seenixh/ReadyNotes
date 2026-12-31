using ReadyNotes.Core;
using ReadyNotes.Data;

namespace ReadyNotes.Services;

// Binders with a password. As long as one is locked, the app knows nothing about its notes but how many there are: no list,
// search, tab or file shows them.
public sealed partial class Workspace
{
    /// <summary>A binder is about to be locked: whatever shows one of its notes lets go of it.</summary>
    public event Action<Binder>? Locking;
    /// <summary>A binder was unlocked, so its notes are here now.</summary>
    public event Action<Binder>? Unlocked;

    /// <summary>Opens a binder with its password. False when it is another one.</summary>
    public bool Unlock(Binder b, string password)
    {
        if (!b.IsLocked) return true;
        if (!Store.Unlock(b.Id, password)) return false;
        b.IsLocked = false;
        LoadNotes(b.Id);
        if (b == Binder) Use(b);
        Log.Info("A binder was unlocked");
        Unlocked?.Invoke(b);
        NotesChanged?.Invoke();
        return true;
    }

    /// <summary>Locks a binder again. False when not everything in it could be written yet; then it stays open.</summary>
    public bool Lock(Binder b)
    {
        if (!b.HasPassword || b.IsLocked) return true;
        SaveAll();
        if (!Store.Flush()) return false;
        Locking?.Invoke(b);
        SaveAll(); // where the caret was
        Store.Flush();
        foreach (var n in In(b).ToList()) { _pages.Remove(n.Id); _notes.Remove(n.Id); }
        foreach (var f in FoldersIn(b).ToList()) _folders.Remove(f.Id);
        if (b == Binder) Tabs.Clear();
        Store.Lock(b.Id);
        b.IsLocked = true;
        Log.Info("A binder was locked");
        NotesChanged?.Invoke();
        return true;
    }

    public void LockAll() { foreach (var b in Binders.ToList()) Lock(b); }

    /// <summary>Whether this is the password of a binder.</summary>
    public bool Fits(Binder b, string password) => Store.Fits(b.Id, password);

    /// <summary>
    /// Puts a password on a binder, changes it, or with null takes it off. The binder is open then. With the first one the app's
    /// own copies are made anew, as its notes can be read in those from before: false when some of them are still there.
    /// </summary>
    public bool SetPassword(Binder b, string? password)
    {
        SaveAll();
        if (!Store.Flush()) throw new IOException("Not everything you typed is on the disk yet. Try again in a moment.");
        Store.SetPassword(b.Id, password);
        Log.Info(password == null ? "A binder has no password any more" : b.HasPassword ? "The password of a binder was changed" : "A binder has a password now");
        bool first = !b.HasPassword && password != null;
        b.HasPassword = password != null;
        bool renewed = !first || Store.SafetyFolder is not { } copies || Backup.RenewSafetyCopies(Store.FilePath, copies, DateTime.Now);
        NotesChanged?.Invoke();
        return renewed;
    }
}
