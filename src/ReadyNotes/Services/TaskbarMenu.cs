using System.Windows;
using System.Windows.Shell;
using System.Windows.Threading;
using ReadyNotes.Core;
using ReadyNotes.Data;

namespace ReadyNotes.Services;

/// <summary>
/// The notes opened last, in the menu that a right-click on the app's icon in the taskbar shows (Windows calls it a jump list).
/// Each has a pin there, with which Windows keeps it in the menu; Windows also remembers which ones are pinned. A click
/// starts the app with "--note" and the note's ID, and that start passes it on to the copy that is open.
/// </summary>
public sealed class TaskbarMenu
{
    /// <summary>In front of the ID of a note that is to be opened.</summary>
    public const string OpenNote = "--note";
    public const int Most = 10;
    /// <summary>The icon beside each note: a written page. Windows doesn't notice another icon in a file that it knows, so another icon needs another name.</summary>
    public const string NoteIcon = "page.ico";

    /// <summary>A line of the menu.</summary>
    public sealed record Entry(string Id, string Title, string About);

    private readonly Workspace _work;
    private readonly Func<IReadOnlyList<Entry>, IReadOnlyList<string>> _write;
    private readonly DispatcherTimer _soon;
    private readonly HashSet<string> _opened = [];
    private IReadOnlyList<Entry>? _shown;

    /// <summary>A copy with notes of its own (--data-dir) has no such menu: it would take the place of the real one's. READYNOTES_TEST_TASKBAR=1 is for trying it out with a program in another folder.</summary>
    public static bool Works => !AppPaths.IsTestCopy || Environment.GetEnvironmentVariable("READYNOTES_TEST_TASKBAR") == "1";

    /// <param name="write">Puts the lines in the menu, and gives the IDs of those that the user took off it before. Tests have one of their own.</param>
    public TaskbarMenu(Workspace work, Func<IReadOnlyList<Entry>, IReadOnlyList<string>>? write = null)
    {
        (_work, _write) = (work, write ?? Write);
        _soon = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _soon.Tick += (_, _) => Refresh();
        _work.NotesChanged += Later;
        _work.RecentChanged += () => { if (_work.Settings.RecentNotes?.FirstOrDefault() is { } id) _opened.Add(id); Later(); };
        Later();
    }

    private void Later() { _soon.Stop(); _soon.Start(); }

    /// <summary>What the menu is to show now.</summary>
    public IReadOnlyList<Entry> Entries => !_work.Settings.RecentInTaskbar ? [] : [.. _work.RecentForAll.Take(Most).Select(n => new Entry(n.Id, Plain(n.Title), Plain(About(n))))];

    // Windows takes a text that starts with @ for the name of a file with the text in it
    private static string Plain(string text) => text.StartsWith('@') ? "\u200B" + text : text;

    private string About(Note n) => _work.BinderOf(n).Name + (_work.FolderOf(n) is { } f ? $" › {f.Name}" : "");

    /// <summary>Brings the menu up to date, when something in it is different.</summary>
    public void Refresh()
    {
        _soon.Stop();
        var now = Entries;
        if (_shown != null && _shown.SequenceEqual(now)) { _opened.Clear(); return; }
        try
        {
            var gone = _write(now);
            // What the user took off the menu stays off, until the note is opened again. Windows leaves it out once even then
            var again = gone.Where(_opened.Contains).ToList();
            _opened.Clear();
            _work.NotRecent([.. gone.Except(again)]);
            if (again.Count > 0) _write(Entries);
            _shown = Entries;
        }
        catch (Exception e)
        {
            Log.Warn("The menu of the taskbar icon couldn't be changed", e);
            _shown = now; // not tried again until something is different
        }
        _soon.Stop();
    }

    private static List<string> Write(IReadOnlyList<Entry> entries)
    {
        var exe = Environment.ProcessPath!;
        var icon = Path.Combine(AppContext.BaseDirectory, NoteIcon);
        if (!File.Exists(icon)) icon = exe;
        var from = AppPaths.IsTestCopy ? $"--data-dir \"{AppPaths.Data}\" " : "";
        var gone = new List<string>();
        var list = new JumpList();
        list.BeginInit();
        foreach (var e in entries)
            list.JumpItems.Add(new JumpTask { CustomCategory = "Recent notes", Title = e.Title, Description = e.About, ApplicationPath = exe, Arguments = $"{from}{OpenNote} {e.Id}", IconResourcePath = icon, WorkingDirectory = Path.GetDirectoryName(exe) });
        list.JumpItemsRemovedByUser += (_, e) => gone.AddRange(e.RemovedItems.OfType<JumpTask>().Select(t => t.Arguments[(t.Arguments.LastIndexOf(' ') + 1)..]));
        JumpList.SetJumpList(Application.Current, list);
        list.EndInit(); // this puts it there
        return gone;
    }
}
