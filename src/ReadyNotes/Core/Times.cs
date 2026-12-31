using System.Globalization;

namespace ReadyNotes.Core;

/// <summary>Days and times as they are said: "Tomorrow, 9:00 AM".</summary>
public static class Times
{
    public static string Say(DateTime at, DateTime now) => (at.Date - now.Date).Days switch
    {
        0 => "Today",
        1 => "Tomorrow",
        -1 => "Yesterday",
        > 1 and < 7 => at.ToString("dddd"),
        _ => at.ToString(at.Year == now.Year ? "ddd, MMM d" : "ddd, MMM d, yyyy"),
    } + ", " + at.ToString("t");

    /// <summary>For where there is little room: "9:00 AM", "Tue 9:00 AM", "Jan 5".</summary>
    public static string Short(DateTime at, DateTime now) => (at.Date - now.Date).Days switch
    {
        0 => at.ToString("t"),
        > 0 and < 7 => at.ToString("ddd") + " " + at.ToString("t"),
        _ => at.ToString(at.Year == now.Year ? "MMM d" : "d"),
    };

    /// <summary>Whether this PC shows the time as 15:00 rather than 3:00 PM.</summary>
    public static bool Is24 => CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern.Contains('H');
}
