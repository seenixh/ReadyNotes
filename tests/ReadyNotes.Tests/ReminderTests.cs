using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Services;
using ReadyNotes.Views;

namespace ReadyNotes.Tests;

/// <summary>Reminders about notes and post-its.</summary>
public class ReminderTests
{
    private static Note Make(TestApp app, string text) { var n = app.Work.NewNote(NoteDoc.FromText(text)); app.Window.Show(n); Settle(app); return n; }
    private static void Settle(TestApp app) { Ui.Pump(); app.Window.UpdateLayout(); Ui.Pump(); }

    internal static IEnumerable<T> All<T>(DependencyObject e) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(e); i++)
        {
            var c = VisualTreeHelper.GetChild(e, i);
            if (c is T t) yield return t;
            foreach (var below in All<T>(c)) yield return below;
        }
    }

    private static void Press(Window w, string text, int which = 0) { w.UpdateLayout(); All<Button>(w).Where(b => b.Content as string == text).ElementAt(which).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Ui.Pump(); }

    [Fact]
    public void A_message_comes_when_it_is_time() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var now = new DateTime(2027, 3, 1, 8, 0, 0, DateTimeKind.Local);
        app.Desk.Now = () => now;
        app.Desk.Start();
        var (a, b) = (Make(app, "call the garage\nask about the tires"), Make(app, "other"));
        app.Work.Remind(a.Id, "", now.AddMinutes(5));
        Assert.Null(app.Desk.Messages); Assert.True(app.Desk.IsEmpty);

        now = now.AddMinutes(5); app.Desk.Remind();
        var message = app.Desk.Messages!;
        Assert.True(message.IsVisible); Assert.True(message.Topmost); Assert.False(message.ShowActivated);
        Assert.Equal(("call the garage", "ask about the tires", 1), (message.Shown.Single().Title, message.Shown.Single().Text, app.Rang));
        Assert.False(app.Desk.IsEmpty);
        // It waits for an answer, and rings once
        app.Desk.Remind(); Assert.Equal(1, app.Rang); Assert.Same(message, app.Desk.Messages);
        // Another one joins it
        app.Work.Remind(b.Id, "", now.AddMinutes(-90));
        Assert.Equal((2, 2), (message.Shown.Count, app.Rang)); Assert.Equal("other", message.Shown[0].Title);
        message.UpdateLayout();
        Assert.Contains(All<TextBlock>(message), t => t.Text.Contains("(it's past that)"));

        Press(message, "Done");
        Assert.Equal("call the garage", message.Shown.Single().Title); Assert.Null(app.Work.ReminderOf(b));
        app.Desk.Later(message.Shown[0], now.AddMinutes(10));
        Assert.Null(app.Desk.Messages); Assert.False(message.IsVisible);
        now = now.AddMinutes(10); app.Desk.Remind();
        Assert.Equal(3, app.Rang);

        app.Window.Show(b);
        Press(app.Desk.Messages!, "Open the note");
        Settle(app);
        Assert.Equal(a, app.Window.Page!.Note); Assert.Empty(app.Work.Reminders); Assert.Null(app.Desk.Messages);
    });

    [Fact]
    public void It_comes_by_itself() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Desk.Start();
        var n = Make(app, "soon");
        app.Work.Remind(n.Id, "", DateTime.Now.AddSeconds(0.7));
        Assert.Null(app.Desk.Messages);
        for (int i = 0; i < 50 && app.Desk.Messages == null; i++) Ui.Wait(100);
        Assert.Equal("soon", app.Desk.Messages!.Shown.Single().Title);
        // Deleting the note answers it too
        app.Work.ToBin([n]); app.Desk.Remind();
        Assert.Null(app.Desk.Messages); Assert.Empty(app.Work.Reminders);
    });

    [Fact]
    public void The_reminder_of_a_post_it_goes_with_what_it_says() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var n = Make(app, "text");
        var s = app.Window.AddSticky()!;
        app.Window.PostIts.ViewOf(s)!.Box.Text = "buy milk\nand bread";
        var due = DateTime.Now.AddDays(1);
        app.Desk.AskWhen = (_, about, had) => { Assert.Equal(("buy milk", null), (about, had)); return (true, due); };
        app.Window.PostIts.ViewOf(s)!.Box.Focus();
        app.Window.Do("remind"); Settle(app); // while it is written on, the key is about the post-it
        Assert.Null(app.Work.ReminderOf(n));
        Assert.Equal(due.ToUniversalTime(), app.Work.ReminderOf(n, s.Id)!.Due);
        Assert.Equal(Times.Short(due, DateTime.Now), app.Window.PostIts.ViewOf(s)!.Due);
        var said = Assert.Single(app.Work.Due(due));
        Assert.Equal(("text", "buy milk\nand bread"), (said.Title, said.Text));
        // Added to the note, it is about the note. Undone, about the post-it again.
        app.Window.Page!.Editor.Focus();
        app.Window.PostIts.ViewOf(s)!.TakeIn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Settle(app);
        Assert.Equal((due.ToUniversalTime(), null), (app.Work.ReminderOf(n)!.Due, app.Work.ReminderOf(n, s.Id)));
        app.Window.Page.Editor.Undo(); Settle(app);
        Assert.Equal((due.ToUniversalTime(), null), (app.Work.ReminderOf(n, s.Id)!.Due, app.Work.ReminderOf(n)));
        app.Window.Page.Editor.Redo(); Settle(app);
        Assert.NotNull(app.Work.ReminderOf(n));
        app.Window.Page.Editor.Undo(); Settle(app);
        app.Window.Sure = (_, _, _) => true;
        app.Window.ThrowAway(app.Window.Page.Editor.Stickies.Single());
        Assert.Empty(app.Work.Reminders);
    });

    [Fact]
    public void The_window_shows_and_changes_them() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var n = Make(app, "note");
        var bell = (Button)app.Window.FindName("RemindButton"); var time = (TextBlock)app.Window.FindName("RemindTime");
        NoteRow Row() => ((ListBox)app.Window.FindName("NoteList")).Items.OfType<NoteRow>().Single(r => r.Note == n);
        Assert.Equal(Visibility.Collapsed, time.Visibility); Assert.False(Row().HasDue);
        Assert.Equal("remind", MainWindow.Command(System.Windows.Input.Key.R, System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift));
        var due = DateTime.Today.AddDays(1).AddHours(15);
        app.Desk.AskWhen = (_, about, _) => { Assert.Equal("note", about); return (true, due); };
        bell.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, bell)); Ui.Wait(700);
        Assert.Equal((Visibility.Visible, Times.Short(due, DateTime.Now)), (time.Visibility, time.Text));
        Assert.True(Row().HasDue); Assert.Contains("Reminder: Tomorrow", Row().Tip);
        // Another note has none
        app.Window.Show(app.Work.NewNote()); Settle(app); Assert.Equal(Visibility.Collapsed, time.Visibility);
        // All in one list
        var all = new RemindersWindow(app.Work, app.Desk) { Left = -30000, Top = -30000, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false };
        all.Show(); Ui.Pump();
        Assert.Equal("note", Assert.Single(all.Listed).Title);
        app.Desk.AskWhen = (_, _, had) => { Assert.Equal(due, had); return (true, due.AddDays(9)); };
        Press(all, "Change..."); Assert.Equal(due.AddDays(9).ToUniversalTime(), Assert.Single(all.Listed).Reminder.Due);
        // Cancelled, nothing changes. No time takes it away.
        app.Desk.AskWhen = (_, _, _) => (false, null); Press(all, "Change..."); Assert.Single(app.Work.Reminders);
        app.Desk.AskWhen = (_, _, _) => (true, null); Press(all, "Change..."); Assert.Empty(app.Work.Reminders); Assert.Empty(all.Listed);
        app.Work.Remind(n.Id, "", due); Press(all, "Remove"); Assert.Empty(app.Work.Reminders);
        all.Close();
        app.Work.Remind(n.Id, "", due); // a closed window hears nothing of it
        Assert.Empty(all.Listed);
    });

    [Fact]
    public void Times_to_pick_and_how_they_are_said() => Ui.Run(() =>
    {
        var tuesday = new DateTime(2027, 3, 2, 10, 20, 0);
        Assert.Equal([("In 1 hour", tuesday.AddHours(1)), ("This evening", tuesday.Date.AddHours(18)), ("Tomorrow morning", tuesday.Date.AddDays(1).AddHours(9)), ("Monday morning", tuesday.Date.AddDays(6).AddHours(9))], RemindWindow.Soon(tuesday));
        var monday = tuesday.AddDays(6).AddHours(8);
        Assert.Equal(["In 1 hour", "Tomorrow morning", "Monday morning"], RemindWindow.Soon(monday).Select(s => s.Name));
        Assert.Equal(monday.Date.AddDays(7).AddHours(9), RemindWindow.Soon(monday)[^1].At);
        Assert.Equal(["In 1 hour", "This evening", "Tomorrow morning"], RemindWindow.Soon(tuesday.AddDays(5)).Select(s => s.Name)); // on a Sunday tomorrow is Monday
        Assert.Equal([11.0, 11.0, 11.5], new[] { "10:20", "10:45", "10:46" }.Select(t => RemindWindow.NextHalfHour(tuesday.Date + TimeSpan.Parse(t)).TimeOfDay.TotalHours));
        Assert.Equal(DateTime.Today.AddDays(1), RemindWindow.NextHalfHour(DateTime.Today.AddHours(23.6)));
        Assert.Equal($"{tuesday.AddDays(1):ddd} {tuesday:t}", Times.Short(tuesday.AddDays(1), tuesday)); Assert.Equal($"{tuesday:t}", Times.Short(tuesday, tuesday)); Assert.EndsWith("5", Times.Short(new DateTime(2027, 1, 5), new DateTime(2027, 3, 1)));
        Assert.StartsWith("Today, ", Times.Say(tuesday, tuesday.AddHours(5))); Assert.StartsWith("Tomorrow, ", Times.Say(tuesday.AddDays(1), tuesday));
        Assert.StartsWith("Sunday, ", Times.Say(tuesday.AddDays(5), tuesday)); Assert.Contains("2028", Times.Say(tuesday.AddYears(1), tuesday));

        var ask = new RemindWindow("words", DateTime.Today.AddDays(3).AddMinutes(615)) { Left = -30000, Top = -30000, WindowStartupLocation = WindowStartupLocation.Manual };
        ask.Loaded += (_, _) => ask.Dispatcher.BeginInvoke(() => Press(ask, "Remind me"));
        Assert.True(ask.ShowDialog()); Assert.Equal(DateTime.Today.AddDays(3).AddMinutes(615), ask.Due);
        ask = new RemindWindow("words", DateTime.Now.AddDays(-1)) { Left = -30000, Top = -30000, WindowStartupLocation = WindowStartupLocation.Manual };
        ask.Loaded += (_, _) => ask.Dispatcher.BeginInvoke(() => { Press(ask, "Remind me"); Assert.True(ask.IsVisible); Assert.Contains(All<TextBlock>(ask), t => t.IsVisible && t.Text.StartsWith("That time has passed")); Press(ask, "No reminder"); });
        Assert.True(ask.ShowDialog()); Assert.Null(ask.Due);
    });

    [Fact]
    public void Windows_starts_the_app_for_them()
    {
        var name = $"Ready Notes test {Guid.NewGuid():N}";
        var times = new[] { DateTime.Now.AddYears(2), DateTime.Now.AddYears(3) };
        try
        {
            Assert.True(AutoStart.Plan(times, @"C:\No such folder & more\app.exe", name), "Windows doesn't take it");
            Assert.True(BackupTask.Exists(name));
            Assert.True(AutoStart.Plan([], "x", name));
            Assert.False(BackupTask.Exists(name));
        }
        finally { BackupTask.Remove(name); }

        var auto = new AutoStart(@"C:\No such folder\app.exe");
        try
        {
            auto.WithWindows(true, name); Assert.True(AutoStart.StartsWithWindows(name));
            auto.WithWindows(false, name); Assert.False(AutoStart.StartsWithWindows(name));
        }
        finally { auto.WithWindows(false, name); }
    }
}
