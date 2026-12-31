using System.Windows;
using System.Windows.Media;
using ReadyNotes.Core;
using ReadyNotes.Data;

namespace ReadyNotes.Services;

/// <summary>
/// The logs saved to one text file, to send for a problem to be looked at: what this copy is and how it's set up, then
/// the app's log. Everything in it is masked for personal details (see <see cref="LogPrivacy"/>).
/// </summary>
public static class LogReport
{
    /// <summary>"ReadyNotes-logs-2026-12-17-1840.txt"</summary>
    public static string FileName => $"ReadyNotes-logs-{DateTime.Now:yyyy-MM-dd-HHmm}.txt";

    public static void Save(string path, Workspace work, Visual window)
    {
        Log.Save(path, AboutLines(work, window));
        Log.Info("The logs were saved to a file, to send");
    }

    /// <summary>How the app is set up: settings and counts, nothing about what the notes say or are called.</summary>
    private static List<string> AboutLines(Workspace w, Visual window)
    {
        var s = w.Settings;
        var backup = BackupState.Parse(w.Store.Setting(BackupState.Key));
        var pages = w.Pages.ToList();
        return
        [
            "This is " + (AppPaths.IsTestCopy ? "a test copy" : AppPaths.IsInstalled ? "an installed copy" : "run from a build"),
            $"Screen: {SystemParameters.PrimaryScreenWidth:0} x {SystemParameters.PrimaryScreenHeight:0} (at the display's scale, {VisualTreeHelper.GetDpi(window).DpiScaleX:0.##})",
            $"Theme: {s.Theme} ({(Theme.IsDark ? "dark" : "light")}); font {s.Font}, {s.FontSize} pt; zoom {s.Zoom:P0}; word wrap {OnOff(s.WordWrap)}; spell check {OnOff(s.SpellCheck)}; formats as typed {OnOff(s.FormatAsTyped)}",
            $"Page breaks {OnOff(s.ShowPages)}; line numbers {OnOff(s.LineNumbers)}; dots {OnOff(s.LineDots)}; keep on top {OnOff(s.OnTop)}; binders with a format of their own: {w.Binders.Count(w.HasOwnFormat)}; format changes kept: {w.FormatHistory.Count}; open notes with pages of their own: {pages.Count(p => p.Editor.OwnPage != null)}; post-its on open notes: {pages.Sum(p => p.Editor.Stickies.Count)}; picture spaces on open notes: {pages.Sum(p => p.Editor.Spaces.Count())} with {pages.Sum(p => p.Editor.Spaces.Sum(s => s.Space.Items.Count))} pieces",
            $"Tabs: {w.Tabs.Count} in this binder, {(s.TabsPerRow == 0 ? "as many as fit" : s.TabsPerRow)} in a row, {s.TabRowsShown} rows shown",
            $"Notes: {w.Notes.Count(n => n.Place == NotePlace.Notes)}, archived {w.Notes.Count(n => n.Place == NotePlace.Archive)}, in the recycle bin {w.Notes.Count(n => n.Place == NotePlace.Bin)}; binders: {w.Binders.Count} ({w.Binders.Count(b => b.HasPassword)} with a password, {w.Binders.Count(b => b.IsLocked)} locked, lock after {s.LockAfter} min), shown as {s.BinderView}; reminders: {w.Reminders.Count()}; notes with a post-it on the desktop: {w.Store.NotesOnDesktop().Count}; side by side {OnOff(s.Sides != null)}; headings {OnOff(s.ShowHeadings)}; own words: {w.Words.Words.Count}",
            $"Longest note: {(w.Notes.Count == 0 ? 0 : w.Notes.Max(n => n.Text.Length))} characters; open in editors: {pages.Count}; notes file: {(File.Exists(w.Store.FilePath) ? new FileInfo(w.Store.FilePath).Length / 1024 : 0)} KB",
            $"Updates: looks for them {OnOff(s.CheckForUpdates)}, installs them {OnOff(s.InstallUpdates)}; last looked {(s.LastUpdateCheck is { } looked ? $"{looked:yyyy-MM-dd HH:mm}" : "never")}{(s.UpdateFailed == null ? "" : $"; {s.UpdateFailed} didn't go in")}{(s.SkipVersion == null ? "" : $"; skips {s.SkipVersion}")}",
            $"Waiting to be written: {(w.Store.HasWaiting || pages.Any(p => p.IsDirty) ? "yes" : "no")}",
            $"Automatic backups: {(s.AutoBackup ? $"at {s.BackupMinute / 60:00}:{s.BackupMinute % 60:00} on {System.Numerics.BitOperations.PopCount((uint)s.BackupDays)} days a week, keeps {(s.BackupsKept == 0 ? "all" : s.BackupsKept)}" : "off")}; last made {(backup.Made is { } m ? m.ToString("yyyy-MM-dd HH:mm") : "never")}{(backup.FailedAt is { } f ? $"; failed {f:yyyy-MM-dd HH:mm}: {backup.Problem}" : "")}",
        ];
    }

    private static string OnOff(bool on) => on ? "on" : "off";
}
