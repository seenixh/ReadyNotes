using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ReadyNotes.Core;

/// <summary>A file of a release: its name, where it is, its size, and GitHub's SHA-256 of it when it gives one.</summary>
public sealed record ReleaseFile(string Name, string Address, long Size, string? Sha256 = null);

/// <summary>A published release, as GitHub tells of it.</summary>
public sealed record Release(Version Version, string Title, string Notes, string Page, ReleaseFile? Installer, ReleaseFile? Checksum)
{
    /// <summary>"1.16.0".</summary>
    public string Name => Releases.Text(Version);
}

/// <summary>Reads what GitHub says about a release, and compares versions.</summary>
public static partial class Releases
{
    /// <summary>The name of the installer of a version: "ReadyNotes-1.16.0-Setup.exe".</summary>
    public const string Before = "ReadyNotes-", After = "-Setup.exe";

    public static string InstallerName(Version v) => Before + Text(v) + After;

    /// <summary>The version in the name of an installer (or of a file beside it, like its log), or null.</summary>
    public static Version? VersionOf(string file)
    {
        int end = file.IndexOf(After[..^4], StringComparison.OrdinalIgnoreCase);
        return end > Before.Length && file.StartsWith(Before, StringComparison.OrdinalIgnoreCase) ? ParseVersion(file[Before.Length..end]) : null;
    }

    /// <summary>Reads GitHub's answer about the newest release. Null for a draft, a trial version, or a tag that isn't a version.</summary>
    public static Release? Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || Is(root, "draft") || Is(root, "prerelease") || ParseVersion(Str(root, "tag_name")) is not { } version) return null;
        var files = new List<ReleaseFile>();
        if (root.TryGetProperty("assets", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var a in list.EnumerateArray())
                if (Str(a, "name") is { Length: > 0 } name && Str(a, "browser_download_url") is { Length: > 0 } address)
                    files.Add(new ReleaseFile(name, address, a.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) ? n : 0, ParseDigest(Str(a, "digest"))));
        var installer = files.FirstOrDefault(f => f.Name.Equals(InstallerName(version), StringComparison.OrdinalIgnoreCase));
        var checksum = installer == null ? null : files.FirstOrDefault(f => f.Name.Equals(installer.Name + ".sha256", StringComparison.OrdinalIgnoreCase));
        return new Release(version, Str(root, "name"), Str(root, "body"), Str(root, "html_url"), installer, checksum);
    }

    /// <summary>"v1.2.3" → 1.2.3, "1.2" → 1.2.0. Null if it isn't a version.</summary>
    public static Version? ParseVersion(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var text = tag.Trim().TrimStart('v', 'V');
        if (text.IndexOfAny(['-', '+']) is >= 0 and var dash) text = text[..dash];
        return Version.TryParse(text, out var v) ? Whole(v) : null;
    }

    /// <summary>A version with three parts, whatever it had.</summary>
    public static Version Whole(Version v) => new(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build));

    public static string Text(Version v) => Whole(v).ToString(3);

    /// <summary>GitHub's "sha256:abc123…" of a file → the hash, or null.</summary>
    public static string? ParseDigest(string? digest) => digest is { Length: 7 + 64 } && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? ParseSha256(digest[7..]) : null;

    /// <summary>The SHA-256 in a checksum file ("abc123…  file.exe", or only the hash).</summary>
    public static string? ParseSha256(string? text) => Hash().Match(text ?? "") is { Success: true } m ? m.Value.ToLowerInvariant() : null;

    /// <summary>What a release says is new, without the signs of Markdown.</summary>
    public static string Plain(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return "";
        var all = new StringBuilder();
        foreach (var raw in markdown.Replace("\r", "").Split('\n'))
        {
            var line = Heading().Replace(raw.TrimEnd(), "");
            line = Bullet().Replace(line, m => m.Groups[1].Value + "• ");
            line = Link().Replace(line, "$1");
            all.Append(line.Replace("**", "").Replace("`", "")).Append('\n');
        }
        return Gaps().Replace(all.ToString(), "\n\n").Trim();
    }

    [GeneratedRegex(@"\b[0-9a-fA-F]{64}\b")] private static partial Regex Hash();
    [GeneratedRegex(@"^#{1,6}\s*")] private static partial Regex Heading();
    [GeneratedRegex(@"^(\s*)[-*]\s+")] private static partial Regex Bullet();
    [GeneratedRegex(@"!?\[([^\]]*)\]\([^)]+\)")] private static partial Regex Link();
    [GeneratedRegex(@"\n(\s*\n){2,}")] private static partial Regex Gaps();

    private static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    private static bool Is(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}

/// <summary>
/// What the app remembers about an update it starts, so that its next start can tell whether it went in: the installer starts
/// the app again either way, and the version it then has says which. One that didn't go in is told of once, and isn't tried
/// again by itself for a day.
/// </summary>
public static class UpdateRecord
{
    public static readonly TimeSpan RetryAfter = TimeSpan.FromHours(20);

    public enum Outcome { None, StillInstalling, Installed, NotInstalled }

    /// <summary>At the start of the app: what became of the update that was started last.</summary>
    /// <param name="restarted">The installer started this copy, so it is done.</param>
    /// <param name="toldBefore">It didn't go in before either.</param>
    public static Outcome AfterStart(AppSettings s, Version now, bool restarted, Func<int, bool> isRunning, DateTime at, out Version? wanted, out bool toldBefore)
    {
        (wanted, toldBefore) = (null, false);
        if (Releases.ParseVersion(s.UpdateFailed) is { } failed && failed <= now) (s.UpdateFailed, s.UpdateFailedAt) = (null, null); // it went in since
        if (Releases.ParseVersion(s.UpdateInstalling) is not { } v) return Outcome.None;
        wanted = v;
        if (!restarted && isRunning(s.UpdateInstallerPid)) return Outcome.StillInstalling;
        (s.UpdateInstalling, s.UpdateInstallerPid) = (null, 0);
        if (now >= v) return Outcome.Installed;
        toldBefore = s.UpdateFailed == Releases.Text(v);
        Failed(s, v, at);
        return Outcome.NotInstalled;
    }

    public static void Failed(AppSettings s, Version v, DateTime at) => (s.UpdateFailed, s.UpdateFailedAt) = (Releases.Text(v), at);

    /// <summary>It didn't go in less than a day ago, so it isn't tried again by itself yet.</summary>
    public static bool RecentlyFailed(AppSettings s, Version v, DateTime at) => s.UpdateFailed == Releases.Text(v) && s.UpdateFailedAt is { } t && at >= t && at - t < RetryAfter;

    /// <summary>The user chose to do without this version.</summary>
    public static bool Skipped(AppSettings s, Version v) => s.SkipVersion == Releases.Text(v);
}
