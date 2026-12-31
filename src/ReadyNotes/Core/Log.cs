using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace ReadyNotes.Core;

/// <summary>
/// The app's log: problems, crashes and what the app was doing, for a bug report. Lines are masked for personal
/// details (<see cref="LogPrivacy"/>) before they are written, on a thread of their own so logging never holds up the app.
/// </summary>
public static class Log
{
    private static readonly BlockingCollection<string> Pending = new(new ConcurrentQueue<string>(), 10_000);
    private static string? _file;
    private static int _busy;

    public static string? FilePath => _file;

    public static string Version
    {
        get
        {
            var v = typeof(Log).Assembly.GetName().Version;
            return v == null ? "?" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    public static void Start(string folder)
    {
        if (_file != null) return;
        try
        {
            Directory.CreateDirectory(folder);
            _file = Path.Combine(folder, "app.log");
        }
        catch { /* logging is best effort */ }
        new Thread(WriteLoop) { IsBackground = true, Name = "Log writer" }.Start();
        Info($"Started: Ready Notes {Version} on {WindowsText}, {RuntimeInformation.FrameworkDescription}");
    }

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message, Exception? error = null) => Write("WARN", error == null ? message : $"{message}: {Describe(error)}");
    public static void Error(string message, Exception? error = null) => Write("ERROR", error == null ? message : $"{message}: {error}");

    /// <summary>Waits briefly for queued lines to reach the file.</summary>
    public static void Flush(int milliseconds = 1500)
    {
        var until = Environment.TickCount64 + milliseconds;
        while ((Pending.Count > 0 || Volatile.Read(ref _busy) != 0) && Environment.TickCount64 < until) Thread.Sleep(10);
    }

    /// <summary>Puts the logs, and what a report needs to know about this copy, into one text file.</summary>
    public static void Save(string path, IEnumerable<string> about)
    {
        Flush();
        var text = new StringBuilder();
        text.AppendLine($"Ready Notes logs, saved {DateTime.Now:yyyy-MM-dd HH:mm}");
        text.AppendLine("Personal details are masked: " + string.Join(", ", LogPrivacy.UserMark, LogPrivacy.PcMark, LogPrivacy.NameMark, LogPrivacy.EmailMark, LogPrivacy.IpMark,
            LogPrivacy.LocationMark, LogPrivacy.AccountMark, LogPrivacy.ShareMark) + " stand in for them.");
        text.AppendLine("Files and folders are shown only by drive and type, like C:\\…\\*.pdf. What notes say and their titles are never logged.");
        text.AppendLine();
        text.AppendLine("== This copy ==");
        text.AppendLine($"Ready Notes {Version}, {RuntimeInformation.FrameworkDescription}");
        text.AppendLine(WindowsText);
        foreach (var line in about) text.AppendLine(line);
        text.AppendLine();
        text.AppendLine("== The app's log (oldest first) ==");
        bool any = false;
        foreach (var file in new[] { _file + ".old", _file })
        {
            if (file == null || Read(file) is not { Length: > 0 } log) continue;
            text.AppendLine(log.TrimEnd());
            any = true;
        }
        if (!any) text.AppendLine("(empty)");
        // Masked once more as a whole, in case a line got in some other way
        File.WriteAllText(path, LogPrivacy.Scrub(text.ToString()), new UTF8Encoding(false));
    }

    /// <summary>"Windows 11 25H2 (build 26200.1234), X64"</summary>
    public static string WindowsText
    {
        get
        {
            var v = Environment.OSVersion.Version;
            string name = v.Major == 10 ? v.Build >= 22000 ? "Windows 11" : "Windows 10" : $"Windows {v.Major}.{v.Minor}";
            string? release = null;
            int? revision = null;
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                release = key?.GetValue("DisplayVersion") as string;
                revision = key?.GetValue("UBR") as int?;
            }
            catch { /* the build alone will do */ }
            return $"{name}{(string.IsNullOrWhiteSpace(release) ? "" : " " + release)} (build {v.Build}{(revision is { } r ? "." + r : "")}), {RuntimeInformation.OSArchitecture}";
        }
    }

    /// <summary>The log as it is in the file, oldest first.</summary>
    public static string ReadAll()
    {
        Flush();
        return (_file == null ? "" : Read(_file + ".old")) + (_file == null ? "" : Read(_file));
    }

    private static string Describe(Exception e) => $"{e.GetType().Name} 0x{e.HResult:X8}: {e.Message}";

    private static void Write(string level, string message)
    {
        if (_file == null) return;
        Pending.TryAdd($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}");
    }

    private static void WriteLoop()
    {
        foreach (var line in Pending.GetConsumingEnumerable())
        {
            Volatile.Write(ref _busy, 1);
            try
            {
                if (new FileInfo(_file!) is { Exists: true, Length: > 1_000_000 }) File.Move(_file!, _file + ".old", overwrite: true);
                File.AppendAllText(_file!, LogPrivacy.Scrub(line) + Environment.NewLine);
            }
            catch { /* never let logging take the app down */ }
            Volatile.Write(ref _busy, 0);
        }
    }

    private static string? Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch { return null; }
    }
}
