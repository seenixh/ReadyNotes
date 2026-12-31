using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ReadyNotes.Core;
using ReadyNotes.Services;
using ReadyNotes.Views;

namespace ReadyNotes.Tests;

/// <summary>What GitHub says about a release, and what the app remembers of an update.</summary>
public class ReleaseTests
{
    internal static string Json(string tag, object[]? files = null, bool draft = false, bool trial = false, string notes = "## New\n- **One** thing") =>
        JsonSerializer.Serialize(new { tag_name = tag, name = "Ready Notes " + tag, body = notes, html_url = "https://github.com/seenixh/ReadyNotes/releases/tag/" + tag, draft, prerelease = trial, assets = files ?? [] });

    [Fact]
    public void A_release_is_read()
    {
        var hash = new string('a', 64);
        var r = Releases.Parse(Json("v1.17.0", [
            new { name = "Notes.txt", browser_download_url = "https://x/n", size = 5 },
            new { name = "ReadyNotes-1.17.0-Setup.exe", browser_download_url = "https://x/e", size = 1234, digest = "sha256:" + hash.ToUpperInvariant() },
            new { name = "ReadyNotes-1.17.0-Setup.exe.sha256", browser_download_url = "https://x/s", size = 90 }]))!;
        Assert.Equal(new Version(1, 17, 0), r.Version);
        Assert.Equal("1.17.0", r.Name);
        Assert.Equal(new ReleaseFile("ReadyNotes-1.17.0-Setup.exe", "https://x/e", 1234, hash), r.Installer);
        Assert.Equal("https://x/s", r.Checksum!.Address);
        Assert.Null(r.Checksum.Sha256);
        // Only the installer of that very version counts
        Assert.Null(Releases.Parse(Json("v1.17.0", [new { name = "ReadyNotes-1.16.0-Setup.exe", browser_download_url = "https://x/e", size = 1 }]))!.Installer);
        foreach (var no in new[] { Json("v1.17.0", draft: true), Json("v1.17.0", trial: true), Json("newest"), "{}", "[]" }) Assert.Null(Releases.Parse(no));
    }

    [Theory, InlineData("v1.2.3", "1.2.3"), InlineData("1.2", "1.2.0"), InlineData(" V2.0.1-beta ", "2.0.1"), InlineData("1.2.3.4", "1.2.3"), InlineData("", null), InlineData("x", null), InlineData(null, null)]
    public void Versions_are_read(string? tag, string? version) => Assert.Equal(version, Releases.ParseVersion(tag) is { } v ? Releases.Text(v) : null);

    [Theory, InlineData("ReadyNotes-1.17.0-Setup.exe", "1.17.0"), InlineData("ReadyNotes-1.17.0-Setup.exe.ok", "1.17.0"), InlineData("ReadyNotes-1.17.0-Setup.log", "1.17.0"), InlineData("ReadyNotes-Setup.exe", null), InlineData("installing", null), InlineData("Other-1.0.0-Setup.exe", null)]
    public void The_name_of_a_file_has_its_version(string file, string? version) => Assert.Equal(version, Releases.VersionOf(file) is { } v ? Releases.Text(v) : null);

    [Fact]
    public void What_is_new_reads_without_Markdown() => Assert.Equal("New things\n\n• One and two\n  • Below it, with a page\n\nEnd",
        Releases.Plain("## New things\r\n\r\n\r\n\r\n- **One** and `two`\r\n  * Below it, with [a page](https://x)\r\n\r\nEnd\r\n"));

    [Fact]
    public void The_app_knows_whether_an_update_went_in()
    {
        var s = new AppSettings();
        Version old = new(1, 16, 0), wanted = new(1, 17, 0);
        var now = new DateTime(2027, 1, 5, 12, 0, 0);
        UpdateRecord.Outcome Look(Version v, bool restarted, bool running = false) => UpdateRecord.AfterStart(s, v, restarted, _ => running, now, out _, out _);
        Assert.Equal(UpdateRecord.Outcome.None, Look(old, false));
        s.UpdateInstalling = "1.17.0";
        Assert.Equal(UpdateRecord.Outcome.StillInstalling, Look(old, false, running: true));
        Assert.Equal(UpdateRecord.Outcome.Installed, Look(wanted, true, running: true));
        Assert.Null(s.UpdateInstalling);
        // It didn't go in: told once, and not tried again for a day
        s.UpdateInstalling = "1.17.0";
        Assert.Equal(UpdateRecord.Outcome.NotInstalled, UpdateRecord.AfterStart(s, old, true, _ => false, now, out var which, out bool before));
        Assert.Equal((wanted, false), (which, before));
        Assert.True(UpdateRecord.RecentlyFailed(s, wanted, now.AddHours(19)));
        Assert.False(UpdateRecord.RecentlyFailed(s, wanted, now.AddHours(21)));
        Assert.False(UpdateRecord.RecentlyFailed(s, new Version(1, 18, 0), now));
        s.UpdateInstalling = "1.17.0";
        UpdateRecord.AfterStart(s, old, true, _ => false, now, out _, out before);
        Assert.True(before);
        // Once it is in, by whatever way, that is forgotten
        Look(wanted, false);
        Assert.Null(s.UpdateFailed);
        s.SkipVersion = "1.18.0";
        Assert.True(UpdateRecord.Skipped(s, new Version(1, 18, 0)));
        Assert.False(UpdateRecord.Skipped(s, wanted));
        // It is kept with the settings; both are on in the beginning
        s = AppSettings.Parse(s.ToJson());
        Assert.Equal(("1.18.0", true, true), (s.SkipVersion, s.CheckForUpdates, s.InstallUpdates));
    }
}

/// <summary>The updater, with a stand-in for GitHub.</summary>
public class UpdateTests
{
    private sealed class FakeGitHub : HttpMessageHandler
    {
        public string Answer = "";
        public HttpStatusCode Code = HttpStatusCode.OK;
        public byte[] File = [];
        public string Hash = "";
        public bool Offline;
        public readonly List<string> Asked = [];
        public readonly List<string> Said = [];
        public TaskCompletionSource? Holds;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
        {
            var where = request.RequestUri!.AbsoluteUri;
            Asked.Add(where);
            Said.Add(request.Headers + (request.Content == null ? "" : "with content"));
            if (Offline) throw new HttpRequestException("No such host is known.");
            if (where.EndsWith("/latest")) return new HttpResponseMessage(Code) { Content = new StringContent(Answer) };
            if (Holds != null) await Holds.Task.WaitAsync(stop);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = where.EndsWith(".sha256") ? new StringContent(Hash + "  file.exe") : new ByteArrayContent(File) };
        }

        /// <summary>A release whose installer is this file. The program itself stands in for one: it has the name and a version.</summary>
        public void Publish(string version, byte[] file, bool digest = true, bool checksum = false, long? size = null)
        {
            File = file;
            Hash = Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
            var name = $"ReadyNotes-{version}-Setup.exe";
            var files = new List<object> { new { name, browser_download_url = "https://x/" + name, size = size ?? file.Length, digest = digest ? "sha256:" + Hash : null } };
            if (checksum) files.Add(new { name = name + ".sha256", browser_download_url = $"https://x/{name}.sha256", size = 90 });
            Answer = ReleaseTests.Json("v" + version, [.. files]);
        }
    }

    private static readonly byte[] Program = File.ReadAllBytes(typeof(Updates).Assembly.Location);
    private static readonly string Now = Releases.Text(typeof(Updates).Assembly.GetName().Version!);

    private static void Await(Task task)
    {
        for (int i = 0; i < 600 && !task.IsCompleted; i++) Ui.Wait(10);
        Assert.True(task.IsCompleted);
        task.GetAwaiter().GetResult();
    }

    private static T Await<T>(Task<T> task) { Await((Task)task); return task.Result; }

    private static (Updates Updates, FakeGitHub GitHub) Make(TestApp app)
    {
        var hub = new FakeGitHub();
        return (new Updates(app.Work, hub) { Current = new Version(1, 0, 0), IsInstalled = true, Folder = app.Temp["updates"] }, hub);
    }

    [Fact]
    public void A_new_version_is_found_downloaded_and_checked() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var (u, hub) = Make(app);
        Assert.Equal("Not checked yet.", u.Status);
        hub.Publish("1.0.0", Program);
        Await(u.Check());
        Assert.Null(u.Available);
        Assert.StartsWith("Last checked today at", u.Status);
        Assert.Equal("https://api.github.com/repos/seenixh/ReadyNotes/releases/latest", Assert.Single(hub.Asked));
        hub.Publish(Now, Program);
        Await(u.Check());
        Assert.Equal(Now, u.Available!.Name);
        Assert.Null(u.Ready); // a copy with notes of its own doesn't download by itself
        var file = Await(u.Download(u.Available))!;
        Assert.Equal(Program, File.ReadAllBytes(file));
        Assert.Equal(file, u.Ready!.Value.File);
        Assert.False(File.Exists(file + ".part"));
        int asked = hub.Asked.Count;
        Assert.Equal(file, Await(u.Download(u.Available))); // it is there already
        Assert.Equal(asked, hub.Asked.Count);
        // Nothing is said but what is asked for
        Assert.All(hub.Said, s => Assert.True(s.Split('\n', StringSplitOptions.RemoveEmptyEntries).All(l => l.Trim() is "User-Agent: ReadyNotes" or "Accept: application/vnd.github+json"), s));
        // The next version clears it away
        u.Current = Releases.ParseVersion(Now)!;
        Assert.Null(u.Ready);
        u.Start();
        Assert.Empty(Directory.GetFiles(u.Folder));
    });

    [Fact]
    public void What_isnt_a_newer_Ready_Notes_is_never_used() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var (u, hub) = Make(app);
        string? Get(string? version = null)
        {
            Await(u.Check());
            var file = Await(u.Download(u.Available!));
            if (file == null) Assert.Empty(Directory.GetFiles(u.Folder));
            return file;
        }
        // Changed on the way
        hub.Publish(Now, Program);
        hub.File = [.. Program[..^1], (byte)(Program[^1] ^ 1)];
        Assert.Null(Get()); Assert.Contains("checksum", u.Problem);
        // Cut off
        hub.Publish(Now, Program, size: Program.Length + 10);
        Assert.Null(Get()); Assert.Contains("incomplete", u.Problem);
        // Something else
        hub.Publish(Now, File.ReadAllBytes(typeof(FactAttribute).Assembly.Location));
        Assert.Null(Get()); Assert.Contains("isn't an installer of Ready Notes", u.Problem);
        // Not newer than this one, whatever the release says
        u.Current = Releases.ParseVersion(Now)!;
        hub.Publish("99.0.0", Program);
        Assert.Null(Get()); Assert.Contains("isn't newer", u.Problem);
        u.Current = new Version(1, 0, 0);
        // Without a checksum
        hub.Publish(Now, Program, digest: false);
        Assert.Null(Get()); Assert.Contains("no checksum", u.Problem);
        hub.Publish(Now, Program, digest: false, checksum: true);
        var file = Get()!;
        Assert.Null(u.Problem);
        // Changed while it waited: it isn't started, and is downloaded again
        File.AppendAllText(file, "x");
        Assert.Contains("checksum", u.Install(u.Ready!.Value, "exit"));
        Assert.Null(u.Ready);
        Assert.Null(app.Work.Settings.UpdateInstalling);
    });

    [Fact]
    public void Without_the_internet_it_says_so() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var (u, hub) = Make(app);
        hub.Offline = true;
        Await(u.Check());
        Assert.Equal("Couldn't check for updates just now. GitHub couldn't be reached.", u.Status);
        Assert.Null(app.Work.Settings.LastUpdateCheck);
        hub.Offline = false;
        foreach (var (code, says) in new[] { (HttpStatusCode.NotFound, "No release"), (HttpStatusCode.Forbidden, "wait a while"), (HttpStatusCode.BadGateway, "couldn't be reached") })
        {
            hub.Code = code;
            Await(u.Check());
            Assert.Contains(says, u.Status);
        }
        hub.Code = HttpStatusCode.OK;
        hub.Answer = "<html>";
        Await(u.Check());
        Assert.Contains("Couldn't check", u.Status);
        // Cut off by the user
        hub.Publish(Now, Program);
        Await(u.Check());
        hub.Holds = new TaskCompletionSource();
        var get = u.Download(u.Available!);
        Ui.Wait(50);
        Assert.True(u.IsDownloading);
        u.CancelDownload();
        Assert.Null(Await(get));
        Assert.False(u.IsDownloading);
        Assert.Null(u.Problem);
    });

    [Fact]
    public void The_window_and_the_settings_show_it() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var (u, hub) = Make(app);
        var w = new MainWindow(app.Work, app.Desk, u) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = TestApp.AwayX, Top = TestApp.AwayY };
        w.Show(); Ui.Pump();
        var button = (Button)w.FindName("UpdateButton");
        Assert.Equal(Visibility.Collapsed, button.Visibility);
        var settings = new SettingsWindow(app.Work, "Updates", w) { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = TestApp.AwayX, Top = TestApp.AwayY };
        settings.Show(); Ui.Pump();
        Assert.Contains("Updates", settings.Listed);
        IEnumerable<T> All<T>() where T : DependencyObject => Below(settings).OfType<T>().Where(e => e is not UIElement { IsVisible: false });
        Button Named(string text) => All<Button>().Single(b => b.Content as string == text);
        void Press(Button b) { b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Ui.Wait(120); }
        hub.Publish(Now, Program);
        Press(Named("Check for updates"));
        Assert.Equal(Visibility.Visible, button.Visibility);
        Assert.Equal($"Version {Now} is available", button.Content);
        Assert.Contains(All<TextBlock>(), t => t.Text == $"Version {Now} is available");
        Assert.Contains(All<TextBox>(), t => t.Text == "New\n• One thing");
        // Skipped, and not any more
        Press(Named("Skip this version"));
        Assert.Equal((Now, Visibility.Collapsed), (app.Work.Settings.SkipVersion, button.Visibility));
        Press(Named("Don't skip it"));
        Assert.Equal((null, Visibility.Visible), (app.Work.Settings.SkipVersion, button.Visibility));
        int wanted = 0;
        w.InstallWanted += () => wanted++;
        Press(Named("Download and install"));
        Assert.Equal(1, wanted);
        Await(u.Download(u.Available!));
        Named("Install and restart");
        // The two switches
        var boxes = All<CheckBox>().ToDictionary(c => (c.Content as TextBlock)?.Text ?? (string)c.Content);
        var (look, alone) = (boxes["Check for updates automatically"], boxes["Install updates by themselves"]);
        look.IsChecked = false; look.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.False(app.Work.Settings.CheckForUpdates);
        Assert.False(alone.IsEnabled);
        settings.Close();
        w.Close();
    });

    [Fact]
    public void It_goes_in_by_itself_only_where_it_may() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var (u, _) = Make(app);
        var v = new Version(2, 0, 0);
        Assert.False(u.MayGoInByItself(v)); // not in a copy with notes of its own
        Environment.SetEnvironmentVariable("READYNOTES_TEST_API", "https://x/latest");
        try
        {
            var s = app.Work.Settings;
            Assert.True(u.MayGoInByItself(v));
            foreach (var (off, on) in new (Action, Action)[] { (() => s.CheckForUpdates = false, () => s.CheckForUpdates = true), (() => s.InstallUpdates = false, () => s.InstallUpdates = true), (() => s.SkipVersion = "2.0.0", () => s.SkipVersion = null),
                (() => UpdateRecord.Failed(s, v, DateTime.Now.AddHours(-1)), () => s.UpdateFailed = null), (() => u.IsInstalled = false, () => u.IsInstalled = true) })
            {
                off(); Assert.False(u.MayGoInByItself(v));
                on(); Assert.True(u.MayGoInByItself(v));
            }
        }
        finally { Environment.SetEnvironmentVariable("READYNOTES_TEST_API", null); }
    });

    [Fact]
    public void A_report_says_nothing_about_the_user()
    {
        var text = Uri.UnescapeDataString(MainWindow.ReportAddress);
        Assert.StartsWith("https://github.com/seenixh/ReadyNotes/issues/new?body=What happened:", text);
        Assert.Contains("Ready Notes " + Now, text);
        Assert.Equal(text, LogPrivacy.Scrub(text));
        Assert.DoesNotContain(Environment.UserName, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Environment.MachineName, text, StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<DependencyObject> Below(DependencyObject e)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(e); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(e, i);
            yield return child;
            foreach (var b in Below(child)) yield return b;
        }
    }
}
