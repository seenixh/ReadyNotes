using System.IO.Pipes;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ReadyNotes.Core;
using ReadyNotes.Services;

namespace ReadyNotes;

/// <summary>
/// Where the app starts. When it is open already, this start only passes on what to open and brings that window to the
/// front. "--backup" makes the backup that is due and shows nothing: Windows' task scheduler starts it that way.
/// "--quiet" shows only what is on the desktop, post-its and reminders that are due, and not the window with the notes.
/// "--note" and an ID opens that note: the menu of the taskbar icon starts it that way.
/// "--updated" comes from the installer after an update, with "--settings" when it was asked for there, or "--minimized".
/// </summary>
public static class Program
{
    /// <summary>From the installer: a running copy closes.</summary>
    public const string ExitRequest = "--exit";

    private static Mutex? _only;
    private static string _pipe = "";

    /// <summary>Files to open as notes.</summary>
    public static IReadOnlyList<string> Files { get; private set; } = [];

    /// <summary>The ID of a note to open.</summary>
    public static string? Note { get; private set; }

    /// <summary>Started by Windows for what is on the desktop, not by the user.</summary>
    public static bool Quiet { get; private set; }

    /// <summary>Started by the installer after an update; with its window as it was, or with the settings.</summary>
    public static bool Updated { get; private set; }
    public static bool Minimized { get; private set; }
    public static bool ShowsSettings { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        var files = new List<string>();
        bool exit = false, backup = false;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == ExitRequest) exit = true;
            else if (args[i] == "--backup") backup = true;
            else if (args[i] == AutoStart.Quiet) Quiet = true;
            else if (args[i] == "--updated") Updated = true;
            else if (args[i] == "--minimized") Minimized = true;
            else if (args[i] == "--settings") ShowsSettings = true;
            else if (args[i] == TaskbarMenu.OpenNote && i + 1 < args.Length) Note = args[++i];
            else if (args[i] == "--data-dir" && i + 1 < args.Length) AppPaths.Use(args[++i]);
            else if (!args[i].StartsWith("--", StringComparison.Ordinal)) files.Add(Path.GetFullPath(args[i]));
        }
        Files = files;
        if (!exit && !Updated) Updates.WaitForInstaller();
        if (backup) return BackUp();

        // One window for each set of notes: two would overwrite each other's
        _pipe = "ReadyNotes-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(AppPaths.Data.ToUpperInvariant())))[..16];
        _only = new Mutex(true, _pipe, out bool first);
        if (exit) return first || HandOver([ExitRequest]) && Wait(20_000) ? 0 : 1;
        if (!first)
        {
            if (Updated && !Wait(3000)) return 0; // it was opened meanwhile
            else if (Updated) return Run();
            if (HandOver(Quiet ? [AutoStart.Quiet] : Note != null ? [TaskbarMenu.OpenNote, Note] : files)) return 0;
            if (!Wait(15_000)) // it is closing, or it hangs
            {
                System.Windows.MessageBox.Show("Ready Notes is already running but doesn't answer. Close it in the Task Manager and start it again. What you typed is saved.", "Ready Notes");
                return 1;
            }
        }
        return Run();
    }

    private static bool Wait(int milliseconds)
    {
        try { return _only!.WaitOne(milliseconds); }
        catch (AbandonedMutexException) { return true; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Run()
    {
        Log.Start(AppPaths.Data);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Log.Error("The app crashed", e.ExceptionObject as Exception);
            Log.Flush();
        };
        TaskScheduler.UnobservedTaskException += (_, e) => { Log.Error("Something went wrong in the background", e.Exception); e.SetObserved(); };
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int BackUp()
    {
        if (!File.Exists(AppPaths.Database)) return 0;
        Log.Start(AppPaths.Data);
        try
        {
            var state = Backup.MakeIfDue(AppPaths.Database, DateTime.Now);
            Log.Info(state == null ? "Started for a backup: none was due" : "Started for a backup");
            return state is { FailedAt: not null } && (state.Made == null || state.FailedAt > state.Made) ? 1 : 0;
        }
        catch (Exception e) { Log.Error("The backup went wrong", e); return 1; }
        finally { Log.Flush(); }
    }

    private static bool HandOver(IReadOnlyList<string> open)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", _pipe, PipeDirection.Out);
            pipe.Connect(4000);
            AllowSetForegroundWindow(-1); // so the other window may come to the front
            pipe.Write(JsonSerializer.SerializeToUtf8Bytes(open));
            return true;
        }
        catch (Exception x) when (x is TimeoutException or IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Hears from other starts of the app: they pass on what to open. It doesn't wait until that is done, as a question may come up with it.</summary>
    public static void Listen(Action<List<string>> opened) => Task.Run(async () =>
    {
        while (true)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(_pipe, PipeDirection.In, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync();
                using var all = new MemoryStream();
                await pipe.CopyToAsync(all);
                opened(JsonSerializer.Deserialize<List<string>>(all.ToArray()) ?? []);
            }
            catch (Exception x)
            {
                Log.Warn("Another start of the app couldn't be answered", x);
                await Task.Delay(1000);
            }
        }
    });

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int process);
}
