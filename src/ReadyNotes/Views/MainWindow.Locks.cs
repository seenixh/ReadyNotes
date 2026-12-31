using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Services;

namespace ReadyNotes.Views;

// Binders with a password: asking for it, and letting go of their notes when they are locked
public partial class MainWindow
{
    /// <summary>Asks for the password of a binder and opens it with that. False when it was given up. (Tests answer it themselves.)</summary>
    public Func<Binder, bool> AskUnlock { get; set; }

    /// <summary>Asks for a new password, or for the one it has to take it off. Null when it was given up, and no password when it is to be taken off. (Tests answer it themselves.)</summary>
    public Func<Binder, bool, (string? Password, bool Given)> AskPassword { get; set; }

    /// <summary>Says that older backups still have the notes as they were. (Tests only want to know that.)</summary>
    public Action<Binder, int> TellOfBackups { get; set; }

    /// <summary>How long nobody has typed or clicked in the app.</summary>
    public Func<TimeSpan> Unused { get; set; }
    private long _used = Environment.TickCount64;

    private void StartLocks()
    {
        _work.Locking += LetGo;
        _work.Unlocked += AfterUnlock;
        InputManager.Current.PreProcessInput += Used;
        Closed += (_, _) => InputManager.Current.PreProcessInput -= Used;
    }

    private void Used(object sender, PreProcessInputEventArgs e)
    {
        if (e.StagingItem.Input is KeyboardEventArgs or MouseButtonEventArgs or MouseWheelEventArgs or TextCompositionEventArgs or TouchEventArgs) _used = Environment.TickCount64;
    }

    private UnlockWindow? _question;
    private readonly List<string> _later = []; // files that came while a password was asked for

    private bool AskUnlockInWindow(Binder b)
    {
        if (_question != null) { _question.Activate(); return false; }
        bool open = false;
        try { open = (_question = new UnlockWindow(b.Name, password => _work.Unlock(b, password)) { Owner = this }).ShowDialog() == true; }
        finally
        {
            _question = null;
            string[] files = [.. _later];
            _later.Clear();
            if (open && files.Length > 0) Dispatcher.BeginInvoke(() => Open(files));
        }
        return open;
    }

    private (string?, bool) AskPasswordInWindow(Binder b, bool remove)
    {
        var w = new PasswordWindow(b, remove, password => _work.Fits(b, password)) { Owner = this };
        return w.ShowDialog() == true ? (w.Password, true) : (null, false);
    }

    /// <summary>Whether the notes of a binder are here: when it is locked, its password is asked for.</summary>
    private bool Unlocks(Binder b) => !b.IsLocked || AskUnlock(b) && !b.IsLocked;

    // Its notes are here now: when it is the one that is shown, so is the tab that was open
    private void AfterUnlock(Binder b)
    {
        if (b == _work.Binder && _page == null) Show(_work.Tabs.FirstOrDefault(t => t.Id == b.ActiveNote) ?? _work.Tabs.FirstOrDefault());
    }

    // Before a binder is locked, no side shows a note of it any more
    private void LetGo(Binder b)
    {
        foreach (var side in Sides.ToList())
            if (side.Page?.Note.BinderId == b.Id) { if (Two) CloseSide(side); else Show(null); }
    }

    private void SetPassword(Binder b, bool remove = false)
    {
        if (!Unlocks(b)) return;
        bool first = !b.HasPassword;
        if (AskPassword(b, remove) is not (var password, true)) return;
        Mouse.OverrideCursor = Cursors.Wait;
        bool renewed;
        try { renewed = _work.SetPassword(b, password); }
        catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException or Microsoft.Data.Sqlite.SqliteException)
        {
            Mouse.OverrideCursor = null;
            Log.Error("A password couldn't be set", e);
            Dialogs.Tell(this, "Password", "That didn't work, so the binder is as it was: " + e.Message);
            return;
        }
        finally { Mouse.OverrideCursor = null; }
        if (!first || password == null) return;
        if (!renewed) Dialogs.Tell(this, "Password", "The binder has a password now. The app's own copies from before, where its notes can still be read, couldn't all be replaced. They are in\n" + AppPaths.SafetyCopies);
        if (Backup.Made(_work.Settings.BackupFolderOrUsual).Count is > 0 and var old) TellOfBackups(b, old);
    }

    private void LockNow(Binder b)
    {
        if (!_work.Lock(b)) Dialogs.Tell(this, "Lock the binder", "Some of what you typed couldn't be written to the disk yet, so the binder stays open. Try again in a moment.");
    }

    // Binders that were opened are locked again when nobody uses the app. Not while a window waits for an answer: it may be about one of their notes.
    internal void LockUnused()
    {
        if (_work.Settings.LockAfter == 0 || ComponentDispatcher.IsThreadModal || IsDragging || Unused() < TimeSpan.FromMinutes(_work.Settings.LockAfter)) return;
        _work.LockAll();
    }

    internal void AddLocks(ItemsControl menu, Binder b)
    {
        menu.Line();
        if (b.IsLocked) { menu.Add("Unlock...", () => ClickBinder(b, false)); return; }
        if (b.HasPassword) menu.Add("Lock now", () => LockNow(b));
        menu.Add(b.HasPassword ? "Change the password..." : "Set a password...", () => SetPassword(b));
        if (b.HasPassword) menu.Add("Take the password off...", () => SetPassword(b, remove: true));
    }

    // The lock on the button beside the tabs and on the menu above the list, and what is said where the note would be
    private void ShowLocks()
    {
        var b = _work.Binder;
        BinderMark.Text = PickMark.Text = BinderRow.LockOf(b);
        BinderMark.Visibility = PickMark.Visibility = Shown(b.HasPassword);
        PickCount.Visibility = Shown(!b.IsLocked);
        EmptyState.Visibility = Shown(_page == null);
        EmptyNew.Visibility = Shown(!b.IsLocked);
        EmptyUnlock.Visibility = EmptyLock.Visibility = Shown(b.IsLocked);
        EmptyText.Text = b.IsLocked ? $"The binder \"{b.Name}\" is locked."
            : _work.In(b).Any(x => x.Place == NotePlace.Notes) ? "No tabs are open.\nPick a note from the list, or start a new one." : "Nothing here yet.";
    }
}
