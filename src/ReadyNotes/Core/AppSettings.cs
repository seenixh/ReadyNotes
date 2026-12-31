using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReadyNotes.Core;

/// <summary>How the list of notes is sorted; Own is as the user drags them.</summary>
public enum ListOrder { Newest, Name, Own }

/// <summary>How the list on the left shows the binders: all below each other, or one at a time, picked with tabs, from a menu that drops down, or from a column of icons beside the notes.</summary>
public enum BinderView { List, Tabs, Menu, Icons }

/// <summary>In the order of the menu. Settings keep the name, so the order can change.</summary>
public enum AppTheme { System, Light, Dark, Letters, Parchment, AgedParchment, Papyrus, Candlelight, Wax, Quill }

/// <summary>How the app is set up. Kept with the notes, and saved whenever something changes.</summary>
public sealed class AppSettings
{
    public AppTheme Theme { get; set; } = AppTheme.System;
    public string Font { get; set; } = "Segoe UI";
    public double FontSize { get; set; } = 11;
    public double Zoom { get; set; } = 1;
    public bool WordWrap { get; set; } = true;
    /// <summary>Numbers left of the lines of a note, where lines can be marked.</summary>
    public bool LineNumbers { get; set; } = true;
    /// <summary>Red dots beside the numbers, for marking rows.</summary>
    public bool LineDots { get; set; } = true;
    /// <summary>Notes are as wide as on paper, with a line where each page ends.</summary>
    public bool ShowPages { get; set; }
    public bool SpellCheck { get; set; } = true;
    /// <summary>"# " becomes a heading, "- " a bullet and so on while typing.</summary>
    public bool FormatAsTyped { get; set; } = true;

    /// <summary>How many tabs stand side by side before the next row starts; 0 for as many as fit.</summary>
    public int TabsPerRow { get; set; } = 5;
    /// <summary>How many rows are shown before the tabs scroll.</summary>
    public int TabRowsShown { get; set; } = 4;

    public bool ShowList { get; set; } = true;
    public double ListWidth { get; set; } = 270;
    public ListOrder ListOrder { get; set; } = ListOrder.Newest;
    public BinderView BinderView { get; set; } = BinderView.List;
    /// <summary>The color of new post-its: the one that was picked last.</summary>
    public string StickyColor { get; set; } = "Yellow";
    /// <summary>The names of the stickers that were picked last, the latest first.</summary>
    public List<string> Stickers { get; set; } = [];
    /// <summary>The IDs of the notes that were opened last, the latest first. Null when a version before 1.17 wrote the settings.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? RecentNotes { get; set; }
    /// <summary>They are in the menu of the app's icon in the taskbar.</summary>
    public bool RecentInTaskbar { get; set; } = true;
    /// <summary>After how many minutes without use binders with a password are locked again; 0 for only when the window is closed.</summary>
    public int LockAfter { get; set; } = 15;
    /// <summary>What is on the desktop comes back when the user signs in to Windows.</summary>
    public bool DeskWithWindows { get; set; } = true;
    /// <summary>How versions before 1.2 kept the order. Only read.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? ListByTitle { get; set; }
    /// <summary>In a picture space, what lies on a picture moves with it.</summary>
    public bool PiecesGoAlong { get; set; } = true;
    /// <summary>The headings of the note, in a list beside it.</summary>
    public bool ShowHeadings { get; set; }
    public double HeadingsWidth { get; set; } = 200;
    /// <summary>The two notes that stand side by side, if there are; which of them is written in; and how much of the width the left one has.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string?[]? Sides { get; set; }
    public int SideNow { get; set; }
    public double SideShare { get; set; } = 0.5;
    public bool ShowToolbar { get; set; } = true;
    public bool ShowTabs { get; set; } = true;
    /// <summary>The binders whose notes are folded away in the list.</summary>
    public HashSet<string> Folded { get; set; } = [];
    public bool OnTop { get; set; }
    /// <summary>The binder that is shown. (Its name in the file is from when binders were called profiles.)</summary>
    [JsonPropertyName("Profile")] public string? Binder { get; set; }

    public bool AutoBackup { get; set; }
    public string? BackupFolder { get; set; }
    /// <summary>The time of day, in minutes after midnight.</summary>
    public int BackupMinute { get; set; } = 20 * 60;
    /// <summary>One bit for each day of the week, Sunday first.</summary>
    public int BackupDays { get; set; } = 0b1111111;
    /// <summary>When the schedule was set: times before that aren't made up for.</summary>
    public DateTime? BackupSince { get; set; }
    /// <summary>How many backups are kept; 0 for all.</summary>
    public int BackupsKept { get; set; } = 30;
    public bool BackupReadable { get; set; } = true;

    /// <summary>The app looks for new versions on GitHub, and installs them by itself.</summary>
    public bool CheckForUpdates { get; set; } = true;
    public bool InstallUpdates { get; set; } = true;
    public DateTime? LastUpdateCheck { get; set; }
    /// <summary>The version the user chose to do without.</summary>
    public string? SkipVersion { get; set; }
    /// <summary>The version whose installer was started, and its process; and the one that didn't go in, and when. See UpdateRecord.</summary>
    public string? UpdateInstalling { get; set; }
    public int UpdateInstallerPid { get; set; }
    public string? UpdateFailed { get; set; }
    public DateTime? UpdateFailedAt { get; set; }

    public double[]? Window { get; set; }
    public bool Maximized { get; set; }

    private static readonly JsonSerializerOptions Options = new() { Converters = { new JsonStringEnumConverter() } };

    public static AppSettings Parse(string? json)
    {
        AppSettings s;
        try { s = string.IsNullOrEmpty(json) ? new() : JsonSerializer.Deserialize<AppSettings>(json, Options) ?? new(); }
        catch (JsonException e) { Log.Warn("The settings couldn't be read; starting with the usual ones", e); s = new(); }
        s.FontSize = double.IsFinite(s.FontSize) ? Math.Clamp(s.FontSize, 6, 72) : 11;
        s.Zoom = double.IsFinite(s.Zoom) ? Math.Clamp(s.Zoom, 0.5, 4) : 1;
        s.TabsPerRow = Math.Clamp(s.TabsPerRow, 0, 20);
        s.TabRowsShown = Math.Clamp(s.TabRowsShown, 1, 12);
        s.ListWidth = double.IsFinite(s.ListWidth) ? Math.Clamp(s.ListWidth, 180, 700) : 270;
        s.HeadingsWidth = double.IsFinite(s.HeadingsWidth) ? Math.Clamp(s.HeadingsWidth, 120, 600) : 200;
        s.SideShare = double.IsFinite(s.SideShare) ? Math.Clamp(s.SideShare, 0.15, 0.85) : 0.5;
        s.LockAfter = Math.Clamp(s.LockAfter, 0, 24 * 60);
        s.BackupMinute = Math.Clamp(s.BackupMinute, 0, 24 * 60 - 1);
        s.BackupsKept = Math.Clamp(s.BackupsKept, 0, 999);
        if (string.IsNullOrWhiteSpace(s.Font)) s.Font = "Segoe UI";
        s.Folded ??= [];
        s.RecentNotes = s.RecentNotes == null ? null : [.. s.RecentNotes.Where(n => !string.IsNullOrEmpty(n)).Distinct()];
        s.Stickers = [.. (s.Stickers ?? []).Where(n => !string.IsNullOrEmpty(n)).Distinct()];
        if (s.ListByTitle == true) s.ListOrder = ListOrder.Name;
        s.ListByTitle = null;
        return s;
    }

    [JsonIgnore] public string BackupFolderOrUsual => string.IsNullOrWhiteSpace(BackupFolder) ? AppPaths.DefaultBackupFolder : BackupFolder;

    public string ToJson() => JsonSerializer.Serialize(this, Options);
}
