using System.Diagnostics;
using System.Globalization;
using System.Security;
using System.Text;
using ReadyNotes.Core;

namespace ReadyNotes.Services;

/// <summary>
/// The entry in Windows' Task Scheduler that starts the app for a backup when it isn't open at that time. It only exists
/// while automatic backups are on.
/// </summary>
public static class BackupTask
{
    public const string UsualName = "Ready Notes backup";

    /// <summary>Makes the task follow the settings. False when Windows didn't allow it; the app then only makes backups while it is open.</summary>
    public static bool Update(AppSettings s, string exe, string name = UsualName)
    {
        if (!s.AutoBackup || s.BackupDays == 0) { Remove(name); return true; }
        bool made = Register(name, Xml(s, exe, DateTime.Now));
        if (!made) Log.Warn("Windows didn't take the backup task; backups are made while the app is open");
        return made;
    }

    /// <summary>Makes an entry in the Task Scheduler, or changes it.</summary>
    internal static bool Register(string name, string xml)
    {
        var file = Path.Combine(Path.GetTempPath(), $"ReadyNotes-task-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(file, xml, Encoding.Unicode);
            int code = Run("/Create", "/TN", name, "/XML", file, "/F");
            if (code != 0) Log.Warn($"The Task Scheduler answered {code}");
            return code == 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { Log.Warn("The Task Scheduler couldn't be reached", e); return false; }
        finally { try { File.Delete(file); } catch (IOException) { } }
    }

    public static void Remove(string name = UsualName)
    {
        try { if (Exists(name)) Run("/Delete", "/TN", name, "/F"); }
        catch (System.ComponentModel.Win32Exception e) { Log.Warn("A task couldn't be removed from the Task Scheduler", e); }
    }

    public static bool Exists(string name = UsualName) => Run("/Query", "/TN", name) == 0;

    public static string Xml(AppSettings s, string exe, DateTime now)
    {
        var days = string.Concat(Enum.GetValues<DayOfWeek>().Where(d => BackupSchedule.Has(s.BackupDays, d)).Select(d => $"<{d} />"));
        var start = now.Date.AddMinutes(s.BackupMinute).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>Makes the automatic backup of Ready Notes, also when the app isn't open. Change it in the app: Tools, Settings, Backup.</Description></RegistrationInfo>
              <Triggers><CalendarTrigger><StartBoundary>{start}</StartBoundary><Enabled>true</Enabled><ScheduleByWeek><DaysOfWeek>{days}</DaysOfWeek><WeeksInterval>1</WeeksInterval></ScheduleByWeek></CalendarTrigger></Triggers>
              <Principals><Principal id="Author"><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <StartWhenAvailable>true</StartWhenAvailable>
                <ExecutionTimeLimit>PT1H</ExecutionTimeLimit>
                <Enabled>true</Enabled>
              </Settings>
              <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>--backup</Arguments></Exec></Actions>
            </Task>
            """;
    }

    private static int Run(params string[] arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in arguments) start.ArgumentList.Add(a);
        using var p = Process.Start(start)!;
        p.OutputDataReceived += (_, _) => { };
        p.ErrorDataReceived += (_, _) => { };
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        if (!p.WaitForExit(15_000)) { p.Kill(); return -1; }
        return p.ExitCode;
    }
}
