using System.Runtime.InteropServices;
using ReadyNotes.Core;

namespace ReadyNotes.Services;

/// <summary>What a folder of files has for notes: the text files in it and in its subfolders, in the order File Explorer shows them.</summary>
public sealed class TextFolder
{
    /// <param name="Within">The subfolder it is in ("Trips › 2026"); empty when it is in the folder itself.</param>
    public sealed record Entry(string Path, string Within);

    public required string Name { get; init; }
    public List<Entry> Files { get; } = [];
    /// <summary>Files that aren't text, such as pictures, PDF and Word documents.</summary>
    public int Others { get; private set; }
    /// <summary>Text files that are too large for a note.</summary>
    public int TooLarge { get; private set; }
    /// <summary>Subfolders, or the folder itself, that Windows doesn't let the app look into.</summary>
    public int Closed { get; private set; }
    /// <summary>There is more than the app takes in at once; it stopped looking.</summary>
    public bool TooMuch { get; private set; }

    public const int LargestFile = 10_000_000;
    public const int MostFiles = 2000;
    public const long MostBytes = 100_000_000;

    // Known by their ending; any other file is text when it looks like it
    private static readonly HashSet<string> Texts = new([".txt", ".text", ".md", ".markdown", ".rtf", ".html", ".htm", ".log", ".csv", ".tsv", ".json", ".xml", ".ini", ".cfg", ".conf", ".yml", ".yaml", ".toml", ".bat", ".cmd", ".ps1", ".py", ".js", ".ts", ".cs", ".css", ".sh", ".sql", ".srt", ".tex"], StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> NotTexts = new([".pdf", ".ps", ".eps", ".svg", ".doc", ".docx", ".docm", ".dotx", ".odt", ".xls", ".xlsx", ".xlsm", ".ods", ".ppt", ".pptx", ".odp", ".one", ".epub", ".zip", ".7z", ".rar", ".gz", ".tar", ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".ico", ".heic", ".psd", ".mp3", ".wav", ".mp4", ".mov", ".avi", ".mkv", ".exe", ".dll", ".msi", ".lnk", ".url", ".db", ".sqlite"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Looks through a folder. Hidden files and folders are left out, and so are links to other folders.</summary>
    public static TextFolder Look(string folder, CancellationToken stop = default)
    {
        var found = new TextFolder { Name = NameOf(folder) };
        long bytes = 0;
        found.Look(new DirectoryInfo(folder), "", ref bytes, stop);
        return found;
    }

    private void Look(DirectoryInfo folder, string within, ref long bytes, CancellationToken stop)
    {
        List<FileSystemInfo> all;
        try { all = [.. folder.EnumerateFileSystemInfos().Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { Closed++; Log.Warn("A folder couldn't be read", e); return; }
        all.Sort((a, b) => StrCmpLogicalW(a.Name, b.Name));
        foreach (var file in all.OfType<FileInfo>())
        {
            stop.ThrowIfCancellationRequested();
            if (!IsText(file)) { Others++; continue; }
            if (file.Length > LargestFile) { TooLarge++; continue; }
            bytes += file.Length;
            if (Files.Count == MostFiles || bytes > MostBytes) { TooMuch = true; return; }
            Files.Add(new Entry(file.FullName, within));
        }
        foreach (var sub in all.OfType<DirectoryInfo>().Where(d => d.LinkTarget == null))
        {
            stop.ThrowIfCancellationRequested();
            Look(sub, within.Length == 0 ? sub.Name : $"{within} › {sub.Name}", ref bytes, stop);
            if (TooMuch) return;
        }
    }

    private static bool IsText(FileInfo file)
    {
        if (Texts.Contains(file.Extension)) return true;
        const FileAttributes online = (FileAttributes)0x00400000 | FileAttributes.Offline; // its contents would have to be fetched first, from OneDrive for example
        if (NotTexts.Contains(file.Extension) || file.Length == 0 || (file.Attributes & online) != 0) return false;
        try
        {
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var start = new byte[8000];
            return LooksLikeText(start.AsSpan(0, stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    internal static bool LooksLikeText(ReadOnlySpan<byte> start)
    {
        if (start is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..]) return true;
        int odd = 0;
        foreach (byte b in start)
        {
            if (b == 0) return false;
            if (b < 32 && b is not ((byte)'\t' or (byte)'\n' or (byte)'\r' or 12 or 27)) odd++;
        }
        return odd * 100 <= start.Length;
    }

    /// <summary>What a folder is called; for a whole drive its label.</summary>
    public static string NameOf(string folder)
    {
        var d = new DirectoryInfo(folder);
        if (d.Parent != null) return d.Name;
        try { if (new DriveInfo(d.FullName).VolumeLabel is { Length: > 0 } label) return label; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return $"Drive {d.Name.TrimEnd('\\', ':')}";
    }

    // The order of names in File Explorer: "Day 2" before "Day 10"
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int StrCmpLogicalW(string a, string b);
}
