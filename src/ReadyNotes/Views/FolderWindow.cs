using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ReadyNotes.Core;
using ReadyNotes.Services;

namespace ReadyNotes.Views;

public enum BringFolder { Cancel, ThisBinder, NewBinder }

/// <summary>Asks where the text files in folders go that were dropped or pasted: into the binder that is shown, or into a new one with the folder's name.</summary>
public sealed class FolderWindow : SmallWindow
{
    private readonly CancellationTokenSource _stop = new();
    private readonly string _binder;
    private readonly Func<string, string> _newName;
    private readonly bool _one;
    private readonly Button _new, _this;
    private readonly CheckBox _subfolders = new() { IsChecked = true, Margin = new Thickness(0, 4, 0, 8) };
    private readonly StackPanel _about = new();

    public BringFolder Choice { get; private set; }
    /// <summary>What is in them, once it is known.</summary>
    public IReadOnlyList<TextFolder>? Found { get; private set; }

    /// <summary>The files that go in: with or without those in subfolders.</summary>
    public IEnumerable<TextFolder.Entry> FilesOf(TextFolder folder) => folder.Files.Where(f => f.Within.Length == 0 || _subfolders.IsChecked == true);

    /// <param name="binder">The binder that is shown.</param>
    /// <param name="newName">What a new binder for a folder is called, as there may be one with its name.</param>
    public FolderWindow(IReadOnlyList<string> folders, string binder, Func<string, string> newName) : base(folders.Count == 1 ? "Add a folder" : $"Add {folders.Count} folders", 520)
    {
        (_binder, _newName, _one) = (binder, newName, folders.Count == 1);
        Body.Children.Add(_about);
        Body.Children.Add(_subfolders);
        _subfolders.Visibility = Visibility.Collapsed;
        _subfolders.Click += (_, _) => Say();
        _about.Children.Add(Words(_one ? $"Looking for text files in \"{TextFolder.NameOf(folders[0])}\"..." : $"Looking for text files in {folders.Count} folders..."));
        _new = AddButton(_one ? "Make a new binder" : "Make a binder from each", () => { Choice = BringFolder.NewBinder; DialogResult = true; }, main: true);
        _this = AddButton("Add to this binder", () => { Choice = BringFolder.ThisBinder; DialogResult = true; });
        AddButton("Cancel", Close, cancel: true);
        _new.IsEnabled = _this.IsEnabled = false;
        Closed += (_, _) => _stop.Cancel();
        Loaded += async (_, _) => await Look(folders);
    }

    private async Task Look(IReadOnlyList<string> folders)
    {
        try
        {
            var found = await Task.Run(() => folders.Select(f => TextFolder.Look(f, _stop.Token)).ToList(), _stop.Token);
            if (_stop.IsCancellationRequested) return;
            Found = found;
            Say();
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Log.Error("A folder couldn't be looked through", e);
            _about.Children.Clear();
            _about.Children.Add(Words($"The folder couldn't be looked through.\n\n{e.Message}"));
        }
    }

    private static string Files(int n, string kind = "") => $"{n:N0} {kind}{(n == 1 ? "file" : "files")}";

    private void Say()
    {
        var folders = Found!;
        var all = folders.SelectMany(FilesOf).ToList();
        var inside = folders.SelectMany(f => f.Files).Where(f => f.Within.Length > 0).ToList();
        int others = folders.Sum(f => f.Others), large = folders.Sum(f => f.TooLarge), closed = folders.Sum(f => f.Closed);
        bool tooMuch = folders.Any(f => f.TooMuch) || folders.Sum(f => f.Files.Count) > TextFolder.MostFiles;
        var name = _one ? $"\"{folders[0].Name}\"" : $"these {folders.Count} folders";
        _about.Children.Clear();
        if (tooMuch) _about.Children.Add(Words($"There is too much text in {name} to add at once: more than {TextFolder.MostFiles:N0} files, or more than {TextFolder.MostBytes / 1_000_000} MB. Drop the subfolders you need instead."));
        else if (folders.All(f => f.Files.Count == 0)) _about.Children.Add(Words($"There are no text files in {name}."));
        else
        {
            _about.Children.Add(Words(all.Count == 0 ? $"All text files in {name} are in its subfolders." : $"Where should the {Files(all.Count, "text ")} in {name} go? Each becomes a note.\n\n{string.Join("\n", all.Take(6).Select(f => Path.GetFileName(f.Path)))}{(all.Count > 6 ? $"\nand {all.Count - 6:N0} more" : "")}"));
            _about.Children.Add(Words($"This binder is \"{_binder}\". {(_one ? $"A new one will be named \"{_newName(folders[0].Name)}\"" : "New ones get the names of the folders")}. The files themselves stay as they are.", dim: true));
            int subfolders = inside.Select(f => (Path.GetDirectoryName(f.Path), f.Within)).Distinct().Count();
            _subfolders.Content = $"With the {Files(inside.Count)} in {(subfolders == 1 ? "a subfolder, which becomes a folder" : $"{subfolders:N0} subfolders, which become folders")} in the list";
            _subfolders.Visibility = inside.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        var left = new[]
        {
            others > 0 ? $"{Files(others)} {(others == 1 ? "isn't" : "aren't")} text (pictures, PDF, Word and others)" : null,
            large > 0 ? $"{Files(large)} {(large == 1 ? "is" : "are")} too large for a note (over 10 MB)" : null,
            closed > 0 ? $"{closed:N0} {(closed == 1 ? "folder" : "folders")} couldn't be opened" : null
        }.OfType<string>().ToList();
        if (left.Count > 0 && !tooMuch) _about.Children.Add(Words($"Left out: {string.Join("; ", left)}.", dim: true));
        _new.IsEnabled = _this.IsEnabled = !tooMuch && all.Count > 0;
        if (_new.IsEnabled && IsActive) _new.Focus();
    }
}

/// <summary>Does something in many steps while a window shows how far it is. Cancel ends it early.</summary>
public sealed class StepsWindow : SmallWindow
{
    private readonly ProgressBar _bar = new() { Height = 4, Margin = new Thickness(0, 4, 0, 0) };
    private bool _ended;

    private StepsWindow(string title, string text, int from, int count, Action<int> step) : base(title, 400)
    {
        var words = Words("");
        _bar.Maximum = count;
        Body.Children.Add(words);
        Body.Children.Add(_bar);
        AddButton("Cancel", Close, cancel: true);
        Closed += (_, _) => _ended = true;
        int i = from;
        void Go()
        {
            if (_ended) return;
            for (var until = Environment.TickCount64 + 40; i < count && Environment.TickCount64 < until; i++) step(i);
            words.Text = $"{text} {i:N0} of {count:N0}...";
            _bar.Value = i;
            if (i == count) DialogResult = true; else Dispatcher.BeginInvoke(Go, DispatcherPriority.Background);
        }
        ContentRendered += (_, _) => Go();
    }

    /// <summary>Runs all steps; the window comes only when they take a while. False when the user stopped them.</summary>
    public static bool Run(Window owner, string title, string text, int count, Action<int> step)
    {
        int i = 0;
        for (var until = Environment.TickCount64 + 400; i < count && Environment.TickCount64 < until; i++) step(i);
        return i == count || new StepsWindow(title, text, i, count, step) { Owner = owner }.ShowDialog() == true;
    }
}
