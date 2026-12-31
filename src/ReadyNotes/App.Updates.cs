using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using ReadyNotes.Core;
using ReadyNotes.Services;
using ReadyNotes.Views;

namespace ReadyNotes;

/// <summary>
/// When a downloaded update goes in by itself (see <see cref="Updates"/>): while nobody is at the PC, when the app is closed,
/// or as Windows starts it; and what the app says and does when it is back.
/// </summary>
public partial class App
{
    private Updates? _updates;
    private DispatcherTimer? _idle;
    private bool _noUpdate, _installing, _tested;

    /// <summary>How long nobody has to have touched the PC. It is as long as binders with a password usually stay open, and the last steps can't be undone after a restart.</summary>
    private static TimeSpan IdleFor => Updates.Quick ? TimeSpan.Zero : TimeSpan.FromMinutes(15);

    /// <summary>At the start: whether the update went in that was started last.</summary>
    private void SeeLastUpdate()
    {
        _updates = new Updates(_work!);
        var s = _work!.Settings;
        var outcome = UpdateRecord.AfterStart(s, _updates.Current, Program.Updated, Updates.IsInstallerRunning, DateTime.Now, out var wanted, out bool toldBefore);
        if (outcome == UpdateRecord.Outcome.None) return;
        _work.SaveSettings();
        var name = Releases.Text(wanted!);
        if (outcome == UpdateRecord.Outcome.Installed) { Log.Info($"Update: version {name} is in"); _news = $"Ready Notes was updated to version {name}"; }
        else if (outcome == UpdateRecord.Outcome.NotInstalled)
        {
            Log.Warn($"Update: version {name} didn't go in");
            _updates.ShowProblem($"Version {name} couldn't be installed last time. The app tries it again in a day, or you can install it now.");
            if (!toldBefore) _news = $"The update to version {name} didn't go in. Settings > Updates has more";
        }
    }

    private string? _news;

    /// <summary>Windows starts the app, and an update is waiting: it goes in first, and the app then comes back the same way. True when the app is to end for it.</summary>
    private bool InstallsFirst()
    {
        if (!Program.Quiet || Program.Updated || ReminderSoon() || _updates!.Ready is not { } ready || !_updates.MayGoInByItself(ready.Version)) return false;
        return StartInstaller(ready, "auto", "/BACK=quiet");
    }

    private void StartUpdates()
    {
        _updates!.Downloaded += InstallWhenIdle;
        _updates.Changed += TryOut;
        _updates.Start();
        _idle = new DispatcherTimer(Updates.Quick ? TimeSpan.FromSeconds(2) : TimeSpan.FromMinutes(1), DispatcherPriority.Background, (_, _) => InstallWhenIdle(), Dispatcher);
    }

    private void InstallWhenIdle()
    {
        if (_ending || !_started || Updates.TestAction != null || _updates!.Ready is not { } ready || !_updates.MayGoInByItself(ready.Version) || !IsIdle()) return;
        var back = _window is not { IsVisible: true } ? "/BACK=quiet" : _window.WindowState == WindowState.Minimized ? "/BACK=minimized" : "";
        if (StartInstaller(ready, "auto", back)) End();
    }

    // Nobody works with the app or is about to, and nothing gets lost: the PC wasn't touched for a while, no window of the app is in
    // front, no other one is open, no binder with a password would be locked by it, and no reminder is there or comes soon
    private bool IsIdle()
    {
        if (Desktop.Unused < IdleFor || _work!.Binders.Any(b => b is { HasPassword: true, IsLocked: false }) || _desk!.Messages != null || ReminderSoon() || _window is { IsBusy: true } || HasSystemDialog()) return false;
        foreach (Window w in Windows)
            if (w is { IsActive: true } && w.WindowState != WindowState.Minimized && !Updates.Quick || w.IsVisible && w != _window && w is not DeskWindow) return false;
        return true;
    }

    // A dialog of Windows itself, for a file or a printer: the window can't be used while it is there
    private bool HasSystemDialog() => _window is { IsVisible: true } w && !Desktop.IsWindowEnabled(new WindowInteropHelper(w).Handle);

    private bool ReminderSoon() => _work!.Reminders.Any(r => r.Due <= DateTime.UtcNow.AddMinutes(5));

    /// <summary>The button in the settings: downloads the new version and installs it.</summary>
    private async void InstallNow()
    {
        if (_updates!.Available is not { } release || _updates.IsDownloading) return;
        if (!_updates.IsInstalled) { Views.MainWindow.Browse(release.Page); return; }
        if (await _updates.Download(release) is not { } file || _ending) return;
        if (!Windows.OfType<Window>().Any(w => w != _window && w is not DeskWindow && w.IsVisible) && HasSystemDialog()) { _window!.Tell($"Version {release.Name} is ready to install"); return; }
        if (StartInstaller((release.Version, file), "click")) End();
    }

    // Everything that was typed is on the disk before the installer starts
    private bool StartInstaller((Version Version, string File) update, string how, string more = "")
    {
        if (_installing) return false;
        _work!.SaveAll();
        var problem = _work.Store.Flush(5000) ? _updates!.Install(update, how, more) : "Some of what you typed couldn't be written to the disk yet. Try again in a moment.";
        if (problem == null) return _installing = true;
        if (how == "auto") { UpdateRecord.Failed(_work.Settings, update.Version, DateTime.Now); _work.SaveSettings(); }
        _updates!.ShowProblem(problem);
        return false;
    }

    /// <summary>The app was closed, not by an installer and not by Windows: an update that is waiting goes in now.</summary>
    private void InstallAtEnd()
    {
        if (_noUpdate || _installing || _updates?.Ready is not { } ready || !_updates.MayGoInByItself(ready.Version)) return;
        StartInstaller(ready, "exit");
    }

    // For copies that try updates out
    private void TryOut()
    {
        if (_tested || Program.Updated || Updates.TestAction is not { } action || _updates!.IsChecking || _updates.IsDownloading) return;
        if (action == "install" && _updates.Ready != null) { _tested = true; Dispatcher.BeginInvoke(InstallNow); }
        else if (action == "exit" && _updates.Ready != null) { _tested = true; Dispatcher.BeginInvoke(End); }
    }

    /// <summary>The window comes back after an update that went in by itself: behind the one that is in front, and without taking the keyboard.</summary>
    private static void ShowBehind(Window w)
    {
        w.ShowActivated = false;
        if (Program.Minimized) w.WindowState = WindowState.Minimized;
        w.Show();
        w.ShowActivated = true;
        if (Program.Minimized || w.Topmost) return;
        IntPtr me = new WindowInteropHelper(w).Handle, front = Desktop.GetForegroundWindow();
        const uint noSize = 1, noMove = 2, noActivate = 16;
        if (front != IntPtr.Zero && front != me && !Desktop.IsOnTop(front)) Desktop.SetWindowPos(me, front, 0, 0, 0, 0, noSize | noMove | noActivate);
    }

    private static class Desktop
    {
        [StructLayout(LayoutKind.Sequential)] private struct LastInput { public uint Size, Time; }
        [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput info);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);

        /// <summary>How long since a key was pressed or the mouse moved, anywhere on the PC.</summary>
        public static TimeSpan Unused
        {
            get
            {
                var info = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
                return GetLastInputInfo(ref info) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.Time)) : TimeSpan.Zero;
            }
        }

        public static bool IsOnTop(IntPtr window) => ((long)GetWindowLongPtr(window, -20) & 8) != 0;
    }
}
