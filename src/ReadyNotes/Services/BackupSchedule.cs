using ReadyNotes.Core;

namespace ReadyNotes.Services;

/// <summary>When automatic backups are due: at a time of day, on the chosen days of the week.</summary>
public static class BackupSchedule
{
    public static bool Has(int days, DayOfWeek day) => (days & 1 << (int)day) != 0;

    /// <summary>The last time a backup should have been made, up to now.</summary>
    public static DateTime? LastDue(DateTime now, int minute, int days)
    {
        for (int back = 0; back <= 7; back++)
            if (now.Date.AddDays(-back).AddMinutes(minute) is var due && due <= now && Has(days, due.DayOfWeek)) return due;
        return null;
    }

    public static DateTime? Next(DateTime now, int minute, int days)
    {
        for (int on = 0; on <= 7; on++)
            if (now.Date.AddDays(on).AddMinutes(minute) is var due && due > now && Has(days, due.DayOfWeek)) return due;
        return null;
    }

    /// <summary>Whether a backup has to be made now: one was due since the last one, also when the PC was off then.</summary>
    public static bool IsDue(DateTime now, AppSettings s, DateTime? last) =>
        s.AutoBackup && LastDue(now, s.BackupMinute, s.BackupDays) is { } due && (last == null || last < due) && (s.BackupSince == null || due >= s.BackupSince);
}
