using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace ReadyNotes.Core;

/// <summary>
/// Keeps personal details out of the log. Every line is masked as it is written, and the whole log again when it is
/// saved to send. What notes say and what they are called is never logged at all. A path keeps only its drive
/// and file type: C:\Users\Anna\Taxes\2025.pdf → C:\…\*.pdf. Also masked: the user's and this PC's names, email and IP
/// addresses, account IDs and coordinates.
/// </summary>
public static class LogPrivacy
{
    public const string UserMark = "<user>", PcMark = "<pc>", EmailMark = "<email>", IpMark = "<ip>", AccountMark = "<account>",
        LocationMark = "<location>", ShareMark = "<share>", NameMark = "<name>";

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled;

    // A path in quotes, up to the last quote on the line: names may hold apostrophes themselves ('C:\Bob's files\a.txt')
    private static readonly Regex QuotedPath = new(@"(?<q>['""])(?<p>(?:file:/+)?(?:\\\\\?\\)?(?:[A-Z]:[\\/]|\\\\)[^\r\n]*)\k<q>", Options);

    // A path without quotes, up to a character no path can hold
    private static readonly Regex BarePath = new(@"(?<![A-Za-z])(?<p>(?:file:/+)?(?:\\\\\?\\)?(?:[A-Z]:[\\/]|\\\\(?=[^\\\s<]))[^\r\n""<>|*?:]*)", Options);

    // A file name alone in quotes ('Holiday.mp4'), but not a type name ('System.String') or one of this app's own
    private static readonly Regex QuotedName = new(@"(?<q>['""])(?!(?:System|Microsoft|Windows|MS|ReadyNotes|PresentationFramework|PresentationCore|WindowsBase)\.)(?<n>[^'""\r\n…]*\.(?<x>[A-Z0-9]{1,8}))\k<q>", Options);

    private static readonly Regex Email = new(@"[A-Z0-9._%+-]+@[A-Z0-9-]+(?:\.[A-Z0-9-]+)*\.[A-Z]{2,}", Options);
    private static readonly Regex Sid = new(@"\bS-1-(?:5-21|12-1)-[\d-]+", Options);

    // Not a version number (1.7.0.0, Version=10.0.0.0) and not this PC itself (127.x.x.x)
    private static readonly Regex Ipv4 = new(
        @"(?<![\w.=-])(?<!version\s*)(?!127\.)(?:(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)\.){3}(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)(?!\w|\.\d)", Options);
    private static readonly Regex Ipv6 = new(
        @"(?<![\w:.])(?!::1(?![\w:]))(?:(?:[0-9A-F]{1,4}:){7}[0-9A-F]{1,4}|(?:[0-9A-F]{1,4}:){0,6}[0-9A-F]{0,4}::(?:[0-9A-F]{1,4}:){0,6}[0-9A-F]{1,4})(?:%\w+)?(?![\w:]|\.\d)", Options);
    private static readonly Regex Coordinates = new(@"(?<![\w.])-?\d{1,3}\.\d+\s*,\s*-?\d{1,3}\.\d+(?![\w.])", Options);
    private static readonly Regex CoordinateParameter = new(@"\b(?<name>lat|latitude|lon|lng|long|longitude)=-?\d+(?:\.\d+)?", Options);

    // Words too common to mask as a name: a user called "notes" mustn't turn the app's name into "Ready <user>"
    private static readonly HashSet<string> CommonWords = new(StringComparer.OrdinalIgnoreCase)
        { "user", "users", "admin", "administrator", "owner", "guest", "ready", "note", "notes", "file", "files", "default", "public", "video", "windows", "microsoft", "app", "the", "and", "error", "warn", "info", "desktop", "system" };

    private static readonly (Regex Pattern, string Mark)[] Names = BuildNames();

    /// <summary>The text with the personal details in it masked.</summary>
    public static string Scrub(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        try
        {
            text = QuotedPath.Replace(text, m => m.Groups["q"].Value + HidePath(m.Groups["p"].Value) + m.Groups["q"].Value);
            text = BarePath.Replace(text, m => HidePath(m.Groups["p"].Value) + TrailingSpace(m.Value));
            text = QuotedName.Replace(text, m => $"{m.Groups["q"].Value}*.{m.Groups["x"].Value}{m.Groups["q"].Value}");
            text = Sid.Replace(text, AccountMark);
            text = Email.Replace(text, EmailMark);
            text = CoordinateParameter.Replace(text, m => m.Groups["name"].Value + "=" + LocationMark);
            text = Coordinates.Replace(text, LocationMark);
            text = Ipv4.Replace(text, IpMark);
            text = Ipv6.Replace(text, IpMark);
            foreach (var (pattern, mark) in Names) text = pattern.Replace(text, mark);
            return text;
        }
        catch
        {
            // Masking must never let a line through as it is
            return "(a line that couldn't be checked for personal details was left out)";
        }
    }

    /// <summary>C:\Users\Anna\Taxes\2025.pdf → C:\…\*.pdf</summary>
    public static string HidePath(string path)
    {
        if (path.Contains('…')) return path; // masked already
        var clean = path.Trim();
        int scheme = clean.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ? 5 : 0;
        clean = clean[scheme..].TrimStart('/');
        if (clean.StartsWith(@"\\?\", StringComparison.Ordinal)) clean = clean[4..];
        string root = clean.Length >= 2 && clean[1] == ':' ? char.ToUpperInvariant(clean[0]) + ":" : @"\\" + ShareMark;
        if (clean.Length <= 3 && clean.Length >= 2 && clean[1] == ':') return root + @"\";
        var ext = Regex.Match(clean, @"[^\\/]\.([A-Za-z0-9]{1,8})\W*$");
        return root + @"\…" + (ext.Success ? @"\*." + ext.Groups[1].Value.ToLowerInvariant() : "");
    }

    private static string TrailingSpace(string text) => text.EndsWith(' ') ? " " : "";

    private static (Regex, string)[] BuildNames()
    {
        var list = new List<(Regex, string)>();
        void Add(string? word, string mark)
        {
            word = word?.Trim();
            if (string.IsNullOrEmpty(word) || word.Length < 3 || CommonWords.Contains(word)) return;
            list.Add((new Regex(@"(?<!\w)" + Regex.Escape(word) + @"(?!\w)", Options), mark));
        }
        try
        {
            Add(Environment.UserName, UserMark);
            Add(Environment.MachineName, PcMark);
            Add(Path.GetFileName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), UserMark);
            if (!string.Equals(Environment.UserDomainName, Environment.MachineName, StringComparison.OrdinalIgnoreCase)) Add(Environment.UserDomainName, NameMark);
            var display = DisplayName();
            Add(display, NameMark);
            foreach (var part in (display ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)) Add(part, NameMark);
        }
        catch { /* the other masks still apply */ }
        return list.ToArray();
    }

    // The account's full name ("Anna Smith")
    private static string? DisplayName()
    {
        var buffer = new StringBuilder(256);
        uint size = 256;
        return GetUserNameExW(3, buffer, ref size) ? buffer.ToString() : null;
    }

    [DllImport("secur32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool GetUserNameExW(int format, StringBuilder name, ref uint size);
}
