using System.Windows;
using System.Windows.Threading;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Services;
using ReadyNotes.Views;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace ReadyNotes.Tests;

/// <summary>One thread with the window system on it, for every test that needs an editor or the window.</summary>
public static class Ui
{
    private static readonly Dispatcher Thread = Start();

    private static Dispatcher Start()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var t = new Thread(() =>
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/ReadyNotes;component/Themes/Styles.xaml", UriKind.Relative) });
            Theme.Use(AppTheme.Light);
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return ready.Task.Result;
    }

    public static void Run(Action test)
    {
        Exception? problem = null;
        Thread.Invoke(() => { try { test(); } catch (Exception e) { problem = e; } });
        if (problem != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(problem);
    }

    /// <summary>Lets the window do what it has planned.</summary>
    public static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    /// <summary>Lets time pass in the window, for what it does a moment later.</summary>
    public static void Wait(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(milliseconds), DispatcherPriority.ApplicationIdle, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }
}

/// <summary>A folder of its own for a test, gone afterwards.</summary>
public sealed class TempFolder : IDisposable
{
    public string Folder { get; } = Directory.CreateTempSubdirectory("ReadyNotesTest-").FullName;
    public string this[string name] => Path.Combine(Folder, name);
    public void Dispose() { try { Directory.Delete(Folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}

/// <summary>The app's window with a set of notes of its own, off the screen.</summary>
public sealed class TestApp : IDisposable
{
    public TempFolder Temp { get; } = new();
    public NoteStore Store { get; }
    public Workspace Work { get; }
    public MainWindow Window { get; }
    public Desk Desk { get; }
    /// <summary>How often a reminder made its sound.</summary>
    public int Rang { get; private set; }

    // Each run of the tests has a place of its own: a press on a window only counts where no other program's window covers it
    public static readonly int AwayX = -30000 + Environment.ProcessId / 4 % 20 * 1200, AwayY = -30000 + Environment.ProcessId / 80 % 30 * 800;

    public TestApp(Action<Workspace>? setup = null)
    {
        AppPaths.Use(Temp.Folder);
        Store = new NoteStore(AppPaths.Database, AppPaths.SafetyCopies);
        Work = new Workspace(Store);
        setup?.Invoke(Work);
        Desk = new Desk(Work) { AnyPlace = true, Ring = () => Rang++, Sure = (_, _, _, _) => throw new InvalidOperationException("A question nobody answers") };
        Window = new MainWindow(Work, Desk) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = AwayX, Top = AwayY, Width = 1180, Height = 780 };
        Window.Show();
        Ui.Pump();
    }

    public void Dispose()
    {
        Desk.Leave();
        Window.Close();
        Store.Dispose();
        Temp.Dispose();
    }
}
