using System.Globalization;
using System.Security;
using Microsoft.Win32;
using ReadyNotes.Core;

namespace ReadyNotes.Services;

/// <summary>
/// What starts the app by itself: an entry in Windows' Task Scheduler for the times of reminders, so that they come when it
/// isn't open, and one among the programs that start with Windows while something of it is on the desktop. Neither exists
/// when there is no need for it. Both start it with "--quiet": then it has no window of its own.
/// </summary>
public sealed class AutoStart(string exe)
{
    public const string TaskName = "Ready Notes reminders", RunName = "Ready Notes", Quiet = "--quiet";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    /// <summary>More than these aren't planned at once. Each start plans the next ones.</summary>
    private const int Most = 40;

    private string? _wanted;
    private Task _last = Task.CompletedTask;

    /// <summary>Plans the starts for these reminders. It happens in the background.</summary>
    public void Remind(IEnumerable<DateTime> due)
    {
        var times = due.Select(d => d.ToLocalTime()).Where(d => d > DateTime.Now).Distinct().Order().Take(Most).ToList();
        var wanted = string.Join(' ', times.Select(Written));
        if (wanted == _wanted) return;
        _wanted = wanted;
        _last = _last.ContinueWith(_ =>
        {
            if (_wanted == wanted) Plan(times, exe); // otherwise there is a newer plan already
        }, TaskScheduler.Default);
    }

    /// <summary>Waits until everything is planned: the app is about to end.</summary>
    public void Finish() => _last.Wait(15_000);

    /// <summary>False when Windows didn't allow it; reminders then only come while the app is open.</summary>
    public static bool Plan(IReadOnlyList<DateTime> times, string exe, string name = TaskName)
    {
        if (times.Count == 0) { BackupTask.Remove(name); return true; }
        bool made = BackupTask.Register(name, Xml(times, exe));
        if (!made) Log.Warn("Windows didn't take the plan for reminders; they come while the app is open");
        return made;
    }

    public static string Xml(IReadOnlyList<DateTime> times, string exe)
    {
        var at = string.Concat(times.Select(t => $"<TimeTrigger><StartBoundary>{Written(t)}</StartBoundary><Enabled>true</Enabled></TimeTrigger>"));
        // No time limit: started this way the app can stay, with its post-its on the desktop. And not at the low priority that tasks usually have.
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>Shows the reminders of Ready Notes when the app isn't open. It goes away when there are none.</Description></RegistrationInfo>
              <Triggers>{at}</Triggers>
              <Principals><Principal id="Author"><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
              <Settings>
                <MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <StartWhenAvailable>true</StartWhenAvailable>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>5</Priority>
                <Enabled>true</Enabled>
              </Settings>
              <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>{Quiet}</Arguments></Exec></Actions>
            </Task>
            """;
    }

    private static string Written(DateTime t) => t.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>Whether the app starts when the user signs in to Windows.</summary>
    public void WithWindows(bool on, string name = RunName)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            var command = $"\"{exe}\" {Quiet}";
            var now = key.GetValue(name) as string;
            if (on && now != command) key.SetValue(name, command);
            else if (!on && now != null) key.DeleteValue(name, false);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { Log.Warn("Starting with Windows couldn't be set", e); }
    }

    public static bool StartsWithWindows(string name = RunName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(name) != null;
    }
}
