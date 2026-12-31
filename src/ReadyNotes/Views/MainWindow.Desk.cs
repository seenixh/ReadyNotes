using System.Windows;
using System.Windows.Threading;
using ReadyNotes.Core;
using ReadyNotes.Data;

namespace ReadyNotes.Views;

// What the window has to do with the desktop: reminders, and the post-its that are there
public partial class MainWindow
{
    private void StartDesk()
    {
        Desk.OpenWanted += ShowFromDesk;
        Desk.UnlockWanted += ShowLocked;
        Desk.Changed += FollowDesk;
        _work.RemindersChanged += () =>
        {
            foreach (var side in Sides) side.PostIts.ShowDues();
            ShowReminder();
            RefreshListSoon();
        };
        FollowDesk();
    }

    private void FollowDesk() => DeskItem.IsEnabled = Desk.Windows.Count > 0;

    /// <summary>Shows a note that is asked for from the desktop, with a post-it on it.</summary>
    public void ShowFromDesk(Note n, string sticky)
    {
        ComeToFront();
        Show(n);
        if (sticky.Length == 0) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (_page?.Note == n && _page.Editor.Stickies.FirstOrDefault(s => s.Id == sticky) is { Desk: null } s) PostIts.Reveal(s);
        }, DispatcherPriority.Loaded);
    }

    /// <summary>Opens a note out of the menu of the taskbar icon. One that is pinned there may have been deleted since, or be in a binder that is locked.</summary>
    public void OpenNote(string id)
    {
        ComeToFront();
        if (_work.Find(id) == null && _work.BinderOfId(id) is { IsLocked: true } locked && !Unlocks(locked)) return;
        if (_work.Find(id) is { } n) Show(n);
        else SayFor(10, "That note isn't there any more. To take it off the menu, right-click the icon in the taskbar and unpin it.");
    }

    /// <summary>Asks for the password of a binder, for something in it that is wanted from the desktop.</summary>
    public void ShowLocked(Binder b)
    {
        ComeToFront();
        Unlocks(b);
    }

    private string RemindText(Note n) => _work.ReminderOf(n) is { } r ? $"Reminder: {Times.Say(r.Due.ToLocalTime(), DateTime.Now)}..." : "Remind me...";

    // The bell above the note has the time of its reminder beside it
    private void ShowReminder()
    {
        var at = _page == null ? null : _work.ReminderOf(_page.Note)?.Due.ToLocalTime();
        RemindTime.Text = at is { } due ? Times.Short(due, DateTime.Now) : "";
        RemindTime.Visibility = Shown(at != null);
        RemindBell.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, at != null ? "App.Accent" : "App.Text");
        RemindButton.ToolTip = at is { } when ? $"Reminder: {Times.Say(when, DateTime.Now)}. Click to change it (Ctrl+Shift+R)." : "Remind me of this note (Ctrl+Shift+R)";
        RemindButton.IsEnabled = _page != null;
    }
}
