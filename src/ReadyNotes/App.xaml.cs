using System.Windows;
using System.Windows.Threading;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Services;
using ReadyNotes.Views;

namespace ReadyNotes;

/// <summary>
/// The app has a window with the notes, and it can have post-its and reminders on the desktop. It goes on without the window
/// while there are any, and ends when nothing of it is left.
/// </summary>
public partial class App : Application
{
    private Workspace? _work;
    private Desk? _desk;
    private MainWindow? _window;
    private AutoStart? _auto;
    private TaskbarMenu? _menu;
    private int _problems;
    private bool _started, _ending, _closed;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        DispatcherUnhandledException += OnProblem;
        SessionEnding += (_, _) => { _ending = _noUpdate = true; Save(); Log.Info("Windows is ending the session"); Log.Flush(500); };
        try
        {
            var store = new NoteStore(AppPaths.Database, AppPaths.SafetyCopies);
            _work = new Workspace(store);
            Theme.Use(_work.Settings.Theme);
            Log.Info($"Opened {_work.Notes.Count} notes in {_work.Binders.Count} binders" + (Program.Quiet ? ", without the window" : ""));
            SeeLastUpdate();
            if (InstallsFirst()) { _ending = true; Shutdown(); return; }
            _desk = new Desk(_work);
            // The window itself listens too, once it is there
            _desk.OpenWanted += (n, sticky) => { if (_window == null) MakeWindow().ShowFromDesk(n, sticky); };
            _desk.UnlockWanted += b => { if (_window == null) MakeWindow().ShowLocked(b); };
            if (!AppPaths.IsTestCopy) _auto = new AutoStart(Environment.ProcessPath!);
            _desk.Changed += () => { FollowDesk(); EndIfDone(); };
            _work.RemindersChanged += PlanReminders;
            if (!Program.Quiet) MakeWindow();
            _desk.Start();
            _started = true;
            Program.Listen(open => Dispatcher.BeginInvoke(() => Asked(open)));
            _window?.Open(Program.Files);
            if (Program.Note != null) (_window ?? MakeWindow()).OpenNote(Program.Note);
            if (TaskbarMenu.Works) _menu = new TaskbarMenu(_work);
            StartUpdates();
            var database = store.FilePath;
            Dispatcher.BeginInvoke(() =>
            {
                store.DropUnusedImages();
                _copy = Task.Run(() => Backup.KeepSafetyCopy(database, AppPaths.SafetyCopies, DateTime.Now));
                if (!AppPaths.IsTestCopy && _work.Settings.AutoBackup) Task.Run(() => { if (!BackupTask.Exists()) BackupTask.Update(_work.Settings, Environment.ProcessPath!); });
                PlanReminders();
                FollowDesk();
                EndIfDone();
            }, DispatcherPriority.ApplicationIdle);
        }
        catch (Exception x)
        {
            Log.Error("The app couldn't start", x);
            Log.Flush();
            MessageBox.Show($"Ready Notes couldn't open your notes.\n\n{x.Message}\n\nNothing was changed. They are in:\n{AppPaths.Database}", "Ready Notes", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private MainWindow MakeWindow()
    {
        var window = _window = new MainWindow(_work!, _desk, _updates);
        window.StaysBehind = () => !_ending && !_desk!.IsEmpty;
        window.Closed += (_, _) => { _closed = true; Shutdown(); };
        window.InstallWanted += InstallNow;
        window.Deactivated += (_, _) => _menu?.Refresh(); // a right-click on the taskbar may come next
        if (Program.Updated && !Program.ShowsSettings && !_started) ShowBehind(window); else window.Show();
        if (_news != null) { window.Tell(_news); _news = null; }
        if (Program.ShowsSettings && !_started) Dispatcher.BeginInvoke(() => window.Do("updatesettings"), DispatcherPriority.ApplicationIdle);
        if (_work!.Store.Recovery != null) Dialogs.Tell(window, "Ready Notes", _work.Store.Recovery);
        return window;
    }

    // The app was started once more while it runs
    private void Asked(List<string> open)
    {
        if (_ending) return;
        if (open.Contains(Program.ExitRequest)) { _noUpdate = true; End(); return; }
        if (open.Contains(AutoStart.Quiet)) { _desk!.Remind(); return; }
        var window = _window ?? MakeWindow();
        if (open is [TaskbarMenu.OpenNote, var note]) { window.OpenNote(note); return; }
        window.ComeToFront();
        window.Open(open);
    }

    private void End() => End(0);

    private void End(int before)
    {
        _ending = true;
        // What is open over the window, like the settings, closes first and finishes what it does, as long as the notes are still open
        if (before < 3 && CloseDialogs()) { Dispatcher.BeginInvoke(() => End(before + 1), DispatcherPriority.ApplicationIdle); return; }
        if (_window == null) { Shutdown(); return; }
        _window.Close();
        if (!_closed) _ending = _noUpdate = false; // the user stopped it
    }

    private bool CloseDialogs()
    {
        var open = Windows.OfType<Window>().Where(w => w != _window && w is not DeskWindow && w.IsVisible).Reverse().ToList();
        foreach (var w in open) w.Close();
        return open.Count > 0;
    }

    // Later, when it is clear what comes next: a message that was answered with "Open the note" goes, and the window comes
    private void EndIfDone() => Dispatcher.BeginInvoke(() =>
    {
        if (_started && !_ending && _desk!.IsEmpty && _window is not { IsVisible: true }) End();
    }, DispatcherPriority.ContextIdle);

    private Task _copy = Task.CompletedTask;

    private void PlanReminders() => _auto?.Remind(_work!.Reminders.Select(r => r.Due));
    private void FollowDesk() { if (!_ending) _auto?.WithWindows(!_desk!.IsEmpty && _work!.Settings.DeskWithWindows); }

    private void Save() { _work?.SaveAll(); _work?.Store.Flush(5000); }

    // Something went wrong in the window: what was typed is brought to safety first, and the app goes on if it can
    private void OnProblem(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Something went wrong in the window", e.Exception);
        try { _work?.SaveAll(); _work?.Store.Flush(3000); }
        catch (Exception x) { Log.Error("Saving after that went wrong too", x); }
        Log.Flush();
        e.Handled = ++_problems <= 20 && _started;
        if (_problems is 1 or 5) MessageBox.Show($"Something went wrong, but your notes are saved.\n\n{e.Exception.Message}\n\nTo report it: Help > Save logs.", "Ready Notes", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _ending = true;
        try
        {
            Save();
            _menu?.Refresh();
            _desk?.Leave();
            _auto?.Finish();
            _copy.Wait(15_000); // not cut off in the middle
            InstallAtEnd();
        }
        catch (Exception x) { Log.Error("Something went wrong at the end", x); }
        _work?.Store.Dispose();
        Log.Info("Closed");
        Log.Flush();
        base.OnExit(e);
    }
}
