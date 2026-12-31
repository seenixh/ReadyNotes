using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;
using ReadyNotes.Core;

namespace ReadyNotes.Services;

/// <summary>
/// New versions of the app. About once a day it asks GitHub for the newest release. A newer one shows in Settings > Updates,
/// with what is new in it. With "Install updates by themselves" on, its installer is downloaded in the background and checked:
/// its size and SHA-256 have to be what GitHub says, and it has to be a newer Ready Notes. It then goes in when nobody uses the
/// app (see App.Updates). Everything here happens on the thread of the window.
/// </summary>
public sealed class Updates
{
    /// <summary>The app on GitHub: its source, its releases, and where to report a problem.</summary>
    public const string Repository = "https://github.com/seenixh/ReadyNotes", AllReleases = Repository + "/releases", NewIssue = Repository + "/issues/new";
    private const string Newest = "https://api.github.com/repos/seenixh/ReadyNotes/releases/latest";

    private readonly Workspace _work;
    private readonly HttpClient _http;
    private readonly DispatcherTimer _timer;
    private CancellationTokenSource? _download;

    /// <param name="handler">Tests answer in the place of GitHub.</param>
    public Updates(Workspace work, HttpMessageHandler? handler = null)
    {
        _work = work;
        _http = handler == null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = Timeout.InfiniteTimeSpan; // each request has a limit of its own
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("ReadyNotes"); // GitHub wants a name; it says nothing else
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = Quick ? TimeSpan.FromSeconds(2) : TimeSpan.FromMinutes(1) };
        _timer.Tick += async (_, _) =>
        {
            _timer.Interval = Quick ? TimeSpan.FromSeconds(4) : TimeSpan.FromHours(3);
            if (S.CheckForUpdates && IsDue) await Check(quiet: true);
        };
        ShowLastCheck();
    }

    private AppSettings S => _work.Settings;

    // ---- Copies for trying updates out --------------------------------------------------------------------------------

    /// <summary>
    /// A copy with notes of its own (--data-dir) leaves updates alone, unless READYNOTES_TEST_API says what to ask in the
    /// place of GitHub. READYNOTES_TEST_VERSION is then the version it takes itself for, READYNOTES_TEST_QUICK=1 makes it wait
    /// for seconds where it would for minutes, and READYNOTES_TEST_ACTION is what it does by itself once there is an update:
    /// "install" as the button does, or "exit".
    /// </summary>
    private static string? Test(string name) => AppPaths.IsTestCopy && Environment.GetEnvironmentVariable("READYNOTES_TEST_" + name) is { Length: > 0 } value ? value : null;

    public static bool Quick => Test("QUICK") == "1";
    public static string? TestAction => Test("ACTION");
    /// <summary>Whether this copy looks for updates and installs them by itself.</summary>
    public static bool Works => !AppPaths.IsTestCopy || Test("API") != null;

    // ---- This copy ----------------------------------------------------------------------------------------------------

    /// <summary>The version of this copy.</summary>
    public Version Current { get; internal set; } = Releases.ParseVersion(Test("VERSION")) ?? Releases.Whole(typeof(Updates).Assembly.GetName().Version ?? new Version(0, 0));

    /// <summary>Only a copy that was installed can be updated; one that is run from elsewhere just says that there is a new version.</summary>
    public bool IsInstalled { get; internal set; } = AppPaths.IsInstalled;

    /// <summary>Where a downloaded installer waits. It isn't among the notes, and not in a backup.</summary>
    public string Folder { get; internal set; } = AppPaths.IsTestCopy ? Path.Combine(AppPaths.Data, "Updates") : UsualFolder;
    private static string UsualFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppPaths.AppName, "Updates");

    // ---- What Settings shows ------------------------------------------------------------------------------------------

    public bool IsChecking { get; private set; }
    public bool IsDownloading { get; private set; }
    /// <summary>How far the download is, from 0 to 1.</summary>
    public double Progress { get; private set; }
    /// <summary>The newest release, when it is newer than this copy.</summary>
    public Release? Available { get; private set; }
    /// <summary>What went wrong with an update, in words for the user.</summary>
    public string? Problem { get; private set; }
    /// <summary>"Last checked today at 3:04 PM."</summary>
    public string Status { get; private set; } = "";
    public bool IsSkipped => Available is { } a && UpdateRecord.Skipped(S, a.Version);

    public event Action? Changed;
    /// <summary>A new version is downloaded and may go in by itself.</summary>
    public event Action? Downloaded;

    private bool IsDue => Quick || S.LastUpdateCheck is not { } last || last > DateTime.Now || DateTime.Now - last >= UpdateRecord.RetryAfter;

    public void Start()
    {
        CleanUp();
        if (Works) _timer.Start();
    }

    // What is left of versions that are in, and of downloads that were cut off
    private void CleanUp()
    {
        try
        {
            if (!Directory.Exists(Folder)) return;
            foreach (var file in Directory.GetFiles(Folder))
                if (file.EndsWith(".part", StringComparison.OrdinalIgnoreCase) || Releases.VersionOf(Path.GetFileName(file)) is { } v && v <= Current) File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Warn("What is left of old updates couldn't be removed", e); }
    }

    private void ShowLastCheck() => Status = S.LastUpdateCheck is { } t
        ? $"Last checked {(t.Date == DateTime.Today ? "today" : t.Date == DateTime.Today.AddDays(-1) ? "yesterday" : t.ToString("M"))} at {t:t}." : "Not checked yet.";

    public void ShowProblem(string? problem)
    {
        Problem = problem;
        Changed?.Invoke();
    }

    private void Keep() { _work.SaveSettings(); }

    // ---- Looking for a new version ------------------------------------------------------------------------------------

    /// <param name="quiet">The app looks by itself, nobody asked.</param>
    public async Task Check(bool quiet = false)
    {
        if (IsChecking || IsDownloading) return;
        IsChecking = true;
        if (!quiet) Problem = null;
        Status = "Checking for updates...";
        Changed?.Invoke();
        Release? found = null;
        try
        {
            var newest = await AskGitHub();
            S.LastUpdateCheck = DateTime.Now;
            Keep();
            Available = found = newest.Version > Current ? newest : null;
            if (found != null) Log.Info($"Update: version {found.Name} is out");
            ShowLastCheck();
        }
        catch (Exception e) when (e is UpdateProblem or HttpRequestException or OperationCanceledException or IOException or JsonException)
        {
            Log.Warn("Looking for updates didn't work", e);
            Status = "Couldn't check for updates just now. " + (e is UpdateProblem ? e.Message : "GitHub couldn't be reached.");
        }
        finally
        {
            IsChecking = false;
            Changed?.Invoke();
        }
        if (found == null || !MayGoInByItself(found.Version)) return;
        if (await Download(found, quiet: true) != null) Downloaded?.Invoke();
    }

    /// <summary>Whether this version is to be installed without being asked for.</summary>
    public bool MayGoInByItself(Version v) => Works && IsInstalled && S.CheckForUpdates && S.InstallUpdates && !UpdateRecord.Skipped(S, v) && !UpdateRecord.RecentlyFailed(S, v, DateTime.Now);

    private async Task<Release> AskGitHub()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var request = new HttpRequestMessage(HttpMethod.Get, Test("API") ?? Newest);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var answer = await _http.SendAsync(request, limit.Token);
        if (answer.StatusCode == HttpStatusCode.NotFound) throw new UpdateProblem("No release has been published yet.");
        if (answer.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests) throw new UpdateProblem("GitHub asks to wait a while before checking again.");
        answer.EnsureSuccessStatusCode();
        return Releases.Parse(await answer.Content.ReadAsStringAsync(limit.Token)) ?? throw new UpdateProblem("The newest release isn't one that can be installed.");
    }

    public void Skip(bool skip)
    {
        if (Available is not { } a) return;
        S.SkipVersion = skip ? a.Name : null;
        Keep();
        Log.Info($"Update: version {a.Name} is {(skip ? "skipped" : "not skipped any more")}");
        Changed?.Invoke();
    }

    // ---- Getting it ---------------------------------------------------------------------------------------------------

    /// <summary>Downloads the installer of a release and checks it. Gives its file, or null when that didn't work (Problem says why, unless it is quiet).</summary>
    public async Task<string?> Download(Release r, bool quiet = false)
    {
        if (IsDownloading) return null;
        if (Ready is { } ready && ready.Version == r.Version) return ready.File;
        if (r.Installer is not { } installer)
        {
            Log.Info($"Update: version {r.Name} has no installer");
            if (!quiet) ShowProblem("This release has no installer. Its page on GitHub may say more.");
            return null;
        }
        string file = Path.Combine(Folder, Releases.InstallerName(r.Version)), part = file + ".part";
        (IsDownloading, Progress) = (true, 0);
        if (!quiet) Problem = null;
        using var stop = _download = new CancellationTokenSource();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        limit.CancelAfter(TimeSpan.FromMinutes(30));
        Changed?.Invoke();
        try
        {
            // GitHub's own checksum of the file, or else the one that was published beside it
            var hash = installer.Sha256 ?? (r.Checksum == null ? null : Releases.ParseSha256(await _http.GetStringAsync(r.Checksum.Address, limit.Token)))
                ?? throw new UpdateProblem("GitHub gives no checksum for this version, so it isn't installed from here. It can be downloaded from its page.");
            Log.Info($"Update: downloading version {r.Name}");
            Directory.CreateDirectory(Folder);
            using (var answer = await _http.GetAsync(installer.Address, HttpCompletionOption.ResponseHeadersRead, limit.Token))
            {
                answer.EnsureSuccessStatusCode();
                long all = answer.Content.Headers.ContentLength ?? installer.Size, done = 0;
                await using var from = await answer.Content.ReadAsStreamAsync(limit.Token);
                await using var to = File.Create(part);
                var some = new byte[128 * 1024];
                for (int n; (n = await from.ReadAsync(some, limit.Token)) > 0;)
                {
                    await to.WriteAsync(some.AsMemory(0, n), limit.Token);
                    done += n;
                    if (all <= 0 || (double)done / all - Progress < 0.01) continue;
                    Progress = Math.Min(1, (double)done / all);
                    Changed?.Invoke();
                }
            }
            await Task.Run(() => Verify(part, installer.Size, hash), limit.Token);
            File.Move(part, file, overwrite: true);
            File.WriteAllText(file + ".ok", hash);
            Log.Info($"Update: version {r.Name} is downloaded and checked");
            return file;
        }
        catch (Exception e)
        {
            bool stopped = stop.IsCancellationRequested;
            if (stopped) Log.Info("Update: the download was canceled");
            else Log.Warn($"Update: downloading version {r.Name} didn't work", e);
            Remove(part);
            if (!quiet && !stopped)
                Problem = e switch
                {
                    UpdateProblem => e.Message,
                    OperationCanceledException => "The download took too long. Try again.",
                    UnauthorizedAccessException or IOException and not HttpIOException => "The download couldn't be written to the disk.",
                    _ => "The download didn't work. Check your internet connection and try again.",
                };
            return null;
        }
        finally
        {
            (IsDownloading, _download) = (false, null);
            Changed?.Invoke();
        }
    }

    public void CancelDownload() => _download?.Cancel();

    /// <summary>Only a whole and unchanged installer of a newer Ready Notes is ever run.</summary>
    internal void Verify(string file, long size, string sha256)
    {
        if (size > 0 && new FileInfo(file).Length != size) throw new UpdateProblem("The download is incomplete. Try again.");
        using (var stream = File.OpenRead(file))
            if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(sha256, StringComparison.OrdinalIgnoreCase)) throw new UpdateProblem("The download isn't what GitHub's checksum says, so it wasn't used.");
        var about = FileVersionInfo.GetVersionInfo(file);
        if (about.ProductName?.Trim() != AppPaths.AppName) throw new UpdateProblem("The downloaded file isn't an installer of Ready Notes."); // installers fill their texts up with spaces
        var v = new Version(about.FileMajorPart, about.FileMinorPart, about.FileBuildPart);
        if (v <= Current) throw new UpdateProblem($"The downloaded installer is of version {Releases.Text(v)}, which isn't newer than this one.");
    }

    /// <summary>An installer of a newer version that was downloaded and checked, if there is one.</summary>
    public (Version Version, string File)? Ready
    {
        get
        {
            try
            {
                if (!Directory.Exists(Folder)) return null;
                return Directory.GetFiles(Folder, "*" + Releases.After).Where(f => File.Exists(f + ".ok")).Select(f => (Version: Releases.VersionOf(Path.GetFileName(f)), File: f))
                    .Where(f => f.Version > Current).OrderByDescending(f => f.Version).Select(f => ((Version, string)?)(f.Version!, f.File)).FirstOrDefault();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Warn("Looking for a downloaded update didn't work", e); return null; }
        }
    }

    // ---- Installing it ------------------------------------------------------------------------------------------------

    /// <summary>
    /// Starts the installer of an update that is ready, which waits until the app has ended. How: "auto" shows nothing, and the
    /// app comes back without getting in the way; "click" shows how far it is, and the app comes back with the settings; "exit"
    /// shows nothing, and the app isn't started again. Gives what went wrong, or null. (See installer\ReadyNotes.iss.)
    /// </summary>
    /// <param name="more">How the app is to come back: "/BACK=quiet" or "/BACK=minimized".</param>
    public string? Install((Version Version, string File) update, string how, string more = "")
    {
        try
        {
            Verify(update.File, 0, File.ReadAllText(update.File + ".ok").Trim()); // it may have waited for days
            var options = new StringBuilder(how == "click" ? "/SILENT" : "/VERYSILENT");
            options.Append($" /SUPPRESSMSGBOXES /NORESTART /NOCANCEL /SP- /LOG=\"{Path.ChangeExtension(update.File, ".log")}\" /UPDATE={how} /UPDATEPID={Environment.ProcessId}");
            if (more.Length > 0) options.Append(' ').Append(more);
            if (AppPaths.IsTestCopy) options.Append($" /TestData=\"{AppPaths.Data}\"");
            (S.UpdateInstalling, S.UpdateInstallerPid) = (Releases.Text(update.Version), 0);
            Keep();
            using var setup = Process.Start(new ProcessStartInfo(update.File, options.ToString()) { UseShellExecute = true, WorkingDirectory = Folder }) ?? throw new UpdateProblem("The installer didn't start.");
            S.UpdateInstallerPid = setup.Id;
            Keep();
            File.WriteAllText(InstallingFile(Folder), setup.Id.ToString());
            Log.Info($"Update: the installer of version {Releases.Text(update.Version)} started ({how})");
            return null;
        }
        catch (Exception e)
        {
            Log.Error("Update: the installer couldn't be started", e);
            (S.UpdateInstalling, S.UpdateInstallerPid) = (null, 0);
            Keep();
            if (e is UpdateProblem) Remove(update.File + ".ok"); // it is downloaded again next time
            return e is UpdateProblem ? e.Message : "The installer couldn't be started.";
        }
    }

    // Has the number of the installer that is at work, so that a copy that is opened meanwhile waits for it
    private static string InstallingFile(string folder) => Path.Combine(folder, "installing");

    public static bool IsInstallerRunning(int id)
    {
        if (id <= 0) return false;
        try
        {
            using var p = Process.GetProcessById(id);
            return !p.HasExited && p.ProcessName.StartsWith(Releases.Before, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    /// <summary>The app is opened while an update goes in: it waits until that is done, so that it doesn't run from files that are being replaced.</summary>
    public static void WaitForInstaller()
    {
        var file = InstallingFile(AppPaths.IsTestCopy ? Path.Combine(AppPaths.Data, "Updates") : UsualFolder);
        try
        {
            if (!File.Exists(file)) return;
            if (int.TryParse(File.ReadAllText(file).Trim(), out int id))
                for (var until = DateTime.Now.AddMinutes(2); IsInstallerRunning(id) && DateTime.Now < until;) Thread.Sleep(200);
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* it starts all the same */ }
    }

    private static void Remove(string file)
    {
        try { File.Delete(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* the next start removes it */ }
    }
}

/// <summary>Something is wrong with an update, said in words that can be shown as they are.</summary>
public sealed class UpdateProblem(string message) : Exception(message);
