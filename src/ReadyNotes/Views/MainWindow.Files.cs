using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Editing;
using ReadyNotes.Services;

namespace ReadyNotes.Views;

// Files in and out, printing, versions and backups
public partial class MainWindow
{
    /// <summary>Asks where the text of dropped or pasted files goes. (Tests answer it themselves.)</summary>
    public Func<IReadOnlyList<string>, string, BringIn> AskWhere { get; set; }

    private void StartFiles()
    {
        PreviewDragOver += (_, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.Copy; e.Handled = true; } };
        PreviewDrop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
            e.Handled = true;
            // Pictures on a picture space go into that. Else into the text where it was dropped, or below it when that was elsewhere in the window
            if (Writable is { } over && files.Any(IsPicture) && over.Spaces.FirstOrDefault(v => v.IsVisible && new Rect(v.RenderSize).Contains(e.GetPosition(v))) is { } space) Spaces.Start(space);
            else if (Writable is { } editor)
            {
                Spaces.Stop(false);
                editor.CaretPosition = new Rect(editor.RenderSize).Contains(e.GetPosition(editor)) && editor.GetPositionFromPoint(e.GetPosition(editor), true) is { } at ? at : editor.Document.ContentEnd;
            }
            // The program the files come from waits for this to end, so the question comes after it
            Dispatcher.BeginInvoke(() => { Activate(); BringInFiles(files); });
        };
        // Files copied in File Explorer are pasted with the same keys and menus as text
        CommandManager.AddPreviewCanExecuteHandler(this, (_, e) => { if (e.Command == ApplicationCommands.Paste && !PastesIntoBox(e.OriginalSource) && FilesOnClipboard() != null) { e.CanExecute = true; e.Handled = true; } });
        CommandManager.AddPreviewExecutedHandler(this, (_, e) =>
        {
            if (e.Command != ApplicationCommands.Paste || PastesIntoBox(e.OriginalSource) || FilesOnClipboard() is not { } files) return;
            e.Handled = true;
            Dispatcher.BeginInvoke(() => BringInFiles(files));
        });
    }

    private static bool PastesIntoBox(object source) => source is TextBox;

    private static string[]? FilesOnClipboard()
    {
        try { return Clipboard.ContainsFileDropList() ? Clipboard.GetFileDropList().Cast<string>().ToArray() : null; }
        catch (System.Runtime.InteropServices.ExternalException) { return null; }
    }

    private static bool IsPicture(string file) => Path.GetExtension(file).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp" or ".tif" or ".tiff";

    /// <summary>Takes in files that were dropped or pasted. Pictures go into the note; for text the user picks between this tab and tabs of their own.</summary>
    public void BringInFiles(IReadOnlyList<string> files)
    {
        var texts = files.Where(f => !IsPicture(f) && !Directory.Exists(f)).ToList();
        if (Writable == null && !Unlocks(_work.Binder)) return;
        var pictures = files.Where(IsPicture).ToList();
        if (pictures.Count > 0)
        {
            if (Writable == null) { Show(_work.NewNote()); Editor?.UpdateLayout(); }
            AddPictures(pictures);
        }
        if (texts.Count == 0) return;
        // Without a note to add to there is nothing to ask
        var where = Writable == null ? BringIn.OwnTab : AskWhere(texts, _page!.Note.Title);
        if (where == BringIn.OwnTab) Open(texts);
        else if (where == BringIn.ThisTab) AddToNote(texts);
    }

    private const int LargestFile = 10_000_000;

    /// <summary>Reads files, and says which ones couldn't be read.</summary>
    private List<(string Title, NoteDoc Doc)> ReadFiles(IEnumerable<string> files)
    {
        var read = new List<(string, NoteDoc)>();
        var problems = new List<string>();
        foreach (var file in files)
            try
            {
                if (new FileInfo(file).Length > LargestFile) throw new InvalidDataException("It is too large for a note (over 10 MB).");
                read.Add((Exporter.TitleOf(file), Exporter.Open(file, _work.Look, new BinderImages(_work.Store, _work.Binder))));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException or System.Windows.Markup.XamlParseException)
            {
                Log.Warn("A file couldn't be opened as a note", e);
                problems.Add($"{Path.GetFileName(file)}: {e.Message}");
            }
        if (problems.Count > 0) Dialogs.Tell(this, "Some files couldn't be opened", string.Join("\n", problems.Take(8)));
        return read;
    }

    /// <summary>Opens files as new notes, each in a tab of its own with the file's name.</summary>
    public void Open(IEnumerable<string> files)
    {
        Note? last = null;
        if (_question != null) { _later.AddRange(files); _question.Activate(); return; } // it can be answered only once
        if (!Unlocks(_work.Binder)) return;
        foreach (var (title, doc) in ReadFiles(files.Where(f => !Directory.Exists(f)))) last = _work.NewNote(doc, title);
        if (last != null) Show(last);
    }

    // Adds the text of files to the note that is shown, where the caret is
    private void AddToNote(IEnumerable<string> files)
    {
        var all = new NoteDoc();
        foreach (var (_, doc) in ReadFiles(files))
        {
            if (all.Blocks.Count > 0) all.Blocks.Add(new Para());
            all.Blocks.AddRange(doc.Blocks);
        }
        if (all.Blocks.Count == 0 || Writable is not { } e) return;
        e.Insert(all);
        e.Focus();
    }

    private void Import()
    {
        var d = new OpenFileDialog { Title = "Open files as notes", Filter = Exporter.OpenFilter, Multiselect = true };
        if (d.ShowDialog(this) == true) Open(d.FileNames);
    }

    private void InsertPictures()
    {
        var d = new OpenFileDialog { Title = "Insert a picture", Filter = "Pictures|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp;*.tif;*.tiff", Multiselect = true };
        if (d.ShowDialog(this) == true) AddPictures(d.FileNames);
    }

    private void SavePicture(byte[] data)
    {
        var ext = HtmlWriter.ImageType(data) switch { "image/jpeg" => ".jpg", "image/gif" => ".gif", _ => ".png" };
        var d = new SaveFileDialog { Title = "Save picture as", FileName = "Picture" + ext, Filter = $"Picture (*{ext})|*{ext}" };
        if (d.ShowDialog(this) == true) TryFile("The picture couldn't be saved", () => File.WriteAllBytes(d.FileName, data));
    }

    private bool TryFile(string problem, Action write)
    {
        try { write(); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or InvalidOperationException)
        {
            Log.Warn(problem, e);
            Dialogs.Tell(this, "Ready Notes", $"{problem}.\n\n{e.Message}");
            return false;
        }
    }

    // ---- Notes to files -------------------------------------------------------------------------------------------------

    /// <param name="kind">The kind of file to start with, by its ending.</param>
    private void SaveToFile(Note? n = null, string? kind = null)
    {
        n ??= _page?.Note;
        if (n == null) return;
        var d = new SaveFileDialog { Title = "Save the note to a file", FileName = Exporter.FileName(n.Title), Filter = Exporter.Filter, FilterIndex = kind == null ? Exporter.FilterFor(n.Title) : Array.FindIndex(Exporter.Formats, f => f.Extension == kind) + 1, DefaultExt = kind ?? ".txt", AddExtension = true };
        if (d.ShowDialog(this) != true) return;
        var doc = _work.Read(n);
        if (TryFile("The note couldn't be saved to the file", () => Exporter.Save(doc, n.Title, d.FileName, _work.LookOf(n), _work.Store, _work.SetupOf(n, doc))))
        {
            var left = new[] { doc.StickiesInOrder.Any() && !Exporter.TakesStickies(d.FileName) ? "post-its" : null, doc.Stamps.Any(s => !s.IsPicture) && !Exporter.TakesStickers(d.FileName) ? "stickers" : null, doc.Stamps.Any(s => s.IsPicture) && !Exporter.TakesStickies(d.FileName) ? "detached pictures" : null }.OfType<string>().ToList();
            SayFor(6, $"Saved to {Path.GetFileName(d.FileName)}" + (left.Count > 0 ? ", without its " + (left.Count > 2 ? string.Join(", ", left.SkipLast(1)) + " and " + left[^1] : string.Join(" and ", left)) : ""));
        }
    }

    private void SaveAllToFiles()
    {
        var w = new SaveAllWindow(_work) { Owner = this };
        if (w.ShowDialog() != true) return;
        var d = new OpenFolderDialog { Title = "Choose the folder for the files" };
        if (d.ShowDialog(this) != true) return;
        int count = 0;
        var target = Path.Combine(d.FolderName, $"Ready Notes {DateTime.Now:yyyy-MM-dd HHmm}");
        if (!TryFile("The notes couldn't all be saved", () => count = SaveAll(target, w.Extension, w.AllBinders, w.WithArchive))) return;
        Dialogs.Tell(this, "Save all notes to files", $"Saved {count} {(count == 1 ? "note" : "notes")} in:\n{target}");
    }

    public int SaveAll(string folder, string extension, bool allBinders, bool archive)
    {
        int count = 0;
        foreach (var p in _work.Binders.Where(p => allBinders || p == _work.Binder))
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var n in _work.In(p).Where(n => n.Place == NotePlace.Notes || archive && n.Place == NotePlace.Archive).OrderByDescending(n => n.Modified))
            {
                var into = Path.Combine(folder, Exporter.FileName(p.Name), n.Place == NotePlace.Archive ? "Archive" : _work.FolderOf(n) is { } f ? Exporter.FileName(f.Name) : "");
                Directory.CreateDirectory(into);
                var doc = _work.Read(n);
                Exporter.Save(doc, n.Title, Path.Combine(into, Exporter.Unique(Exporter.FileName(n.Title), name => used.Add(into + name)) + extension), _work.LookOf(n), _work.Store, _work.SetupOf(n, doc));
                count++;
            }
        }
        return count;
    }

    private void Copy(string text)
    {
        try { Clipboard.SetDataObject(text, true); }
        catch (System.Runtime.InteropServices.ExternalException e) { Log.Warn("The clipboard was in use", e); SayFor(5, "The clipboard is in use by another program. Try again."); }
    }

    private int _saying;

    // A word at the bottom of the window for a moment
    private async void SayFor(int seconds, string text)
    {
        int me = ++_saying;
        CountText.Text = text;
        await Task.Delay(seconds * 1000);
        if (me == _saying) UpdateCount();
    }

    private void Print(Note? n = null)
    {
        n ??= _page?.Note;
        if (n == null) return;
        var doc = _work.Read(n);
        new PrintWindow(doc, n.Title, _work.LookOf(n), _work.Store, _work.SetupOf(n, doc), n.Place == NotePlace.Notes ? owner => SetUpPages(n, owner) : null) { Owner = this }.ShowDialog();
    }

    // Margins, header and footer of a note; the new ones, or null when they stay
    public PageSetup? SetUpPages(Note? n = null, Window? owner = null)
    {
        if (n == null && Writable != null) n = _page!.Note;
        if (n == null) return null;
        var doc = _work.Read(n);
        var usual = _work.FormatOf(n.BinderId).Page;
        var w = new PageWindow(doc, n.Title, _work.LookOf(n), _work.Store, _work.SetupOf(n, doc), usual, _work.Settings.ShowPages) { Owner = owner ?? this };
        if (w.ShowDialog() != true) return null;
        _work.PageOf(n).SetPage(w.Picked == usual ? null : w.Picked);
        _work.Settings.ShowPages = w.ShowsPages;
        Changed();
        UpdateCount();
        return w.Picked;
    }

    /// <summary>Opens the window that gives all notes the format of this one, or one that was set before.</summary>
    public void SetDefaults(Window? owner = null)
    {
        _page?.SaveNow();
        if (new DefaultsWindow(_work, _page) { Owner = owner ?? this }.ShowDialog() != true) return;
        Changed();
        UpdateCount();
        SayFor(5, "The defaults are set");
    }

    private void ShowHistory(Note? n = null)
    {
        n ??= _page?.Note;
        if (n == null) return;
        if (_page?.Note == n) _page.SaveNow();
        var w = new HistoryWindow(_work, n) { Owner = this };
        if (w.ShowDialog() != true || w.Picked is not { } picked) return;
        if (w.AsNewNote) { Show(_work.NewNote(picked, n.Title + " (older)")); return; }
        if (n.Place != NotePlace.Notes) _work.Restore([n]);
        Show(n);
        _page!.Replace(picked);
        Log.Info("Went back to an older version of a note");
    }

    // ---- Backups --------------------------------------------------------------------------------------------------------

    private bool _backingUp;

    private async void CheckBackup()
    {
        if (_backingUp || !_work.Settings.AutoBackup) return;
        _backingUp = true;
        try
        {
            var made = await Task.Run(() => Backup.MakeIfDue(_work.Store.FilePath, DateTime.Now));
            if (made != null) ShowBackupState();
        }
        catch (Exception e) { Log.Error("The automatic backup went wrong", e); }
        finally { _backingUp = false; }
        ShowBackupState();
    }

    public void ShowBackupState()
    {
        var s = _work.Settings;
        var state = BackupState.Parse(_work.Store.Setting(BackupState.Key));
        bool failed = state.FailedAt is { } f && (state.Made == null || f > state.Made);
        BackupButton.SetResourceReference(ForegroundProperty, failed ? "App.Bad" : "App.Dim");
        BackupButton.Content = failed ? "The last backup failed" : !s.AutoBackup ? "Automatic backup: off" : state.Made is { } m ? $"Backed up {(m.Date == DateTime.Today ? m.ToString("t") : m.ToString("d MMM t"))}" : "Backup set up";
        BackupButton.ToolTip = (failed ? $"{state.Problem}\n" : "") + (state.Made is { } made ? $"Last backup: {made:f}\n{state.File}\n" : "No backup has been made yet.\n")
            + (s.AutoBackup && BackupSchedule.Next(DateTime.Now, s.BackupMinute, s.BackupDays) is { } next ? $"Next one: {next:f}\n" : "") + "Click to set where and when.";
    }

    private async void BackUpNow()
    {
        if (_backingUp) return;
        _backingUp = true;
        try
        {
            SaveEverything();
            SayFor(60, "Making a backup…");
            var before = BackupState.Parse(_work.Store.Setting(BackupState.Key));
            var state = await Task.Run(() => Backup.MakeNow(_work.Store.FilePath, _work.Settings, DateTime.Now, before));
            _saying++;
            UpdateCount();
            ShowBackupState();
            if (state.Problem != null && state.FailedAt != before.FailedAt) Dialogs.Tell(this, "Backup", $"The backup couldn't be made in\n{_work.Settings.BackupFolderOrUsual}\n\n{state.Problem}");
            else Dialogs.Tell(this, "Backup", $"Backed up {state.Notes} {(state.Notes == 1 ? "note" : "notes")} to:\n{state.File}");
        }
        catch (Exception e)
        {
            Log.Error("The backup went wrong", e);
            Dialogs.Tell(this, "Backup", $"The backup couldn't be made.\n\n{e.Message}");
        }
        finally { _backingUp = false; }
    }

    private void RestoreBackup()
    {
        var folder = _work.Settings.BackupFolderOrUsual;
        var d = new OpenFileDialog { Title = "Choose a backup", Filter = "Ready Notes backups (*.zip;*.db)|*.zip;*.db", InitialDirectory = Directory.Exists(folder) ? folder : "" };
        if (d.ShowDialog(this) != true) return;
        SaveEverything();
        try
        {
            using var inside = Backup.Look(d.FileName, _work.Store.AllNotes().Keys.ToHashSet());
            var w = new RestoreWindow(inside, _work.Store.AllNotes().Count) { Owner = this };
            if (w.ShowDialog() != true) return;
            RestoreFrom(inside, w.Everything);
            Dialogs.Tell(this, "Restore from a backup", w.Everything ? $"The {inside.Notes} notes of the backup are back." : $"{inside.Missing} {(inside.Missing == 1 ? "note is" : "notes are")} back. They are in the list on the left.");
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            Log.Error("A backup couldn't be restored", e);
            Dialogs.Tell(this, "Restore from a backup", $"This backup couldn't be restored. Your notes are as they were.\n\n{e.Message}");
        }
    }

    /// <summary>Takes in the notes of a backup. What is there now is copied first when all of it is replaced.</summary>
    public void RestoreFrom(Backup.Contents inside, bool everything)
    {
        if (everything) Backup.KeepSafetyCopy(_work.Store.FilePath, AppPaths.SafetyCopies, DateTime.Now, $"before-restore-{DateTime.Now:yyyyMMdd-HHmmss}.db");
        if (Two) CloseSide(Other);
        Leave(_pane);
        Headings.Editor = null;
        int count = _work.Store.TakeFrom(inside.Database, everything);
        _updating = true;
        _work.Reload();
        _updating = false;
        Log.Info($"Restored {count} notes from a backup ({(everything ? "replacing all" : "the missing ones")})");
        ShowBinder();
        Show(_work.Tabs.FirstOrDefault(t => t.Id == _work.Binder.ActiveNote) ?? _work.Tabs.FirstOrDefault());
    }

    private void OpenSettings(string? section)
    {
        var s = _work.Settings;
        var w = new SettingsWindow(_work, section, this) { Owner = this };
        w.Changed += () => { Theme.Use(s.Theme); Changed(); UpdateCount(); ShowBackupState(); };
        w.BackupNow += BackUpNow;
        w.ShowDialog();
        Changed();
        if (w.BackupChanged && !AppPaths.IsTestCopy)
            Task.Run(() => BackupTask.Update(s, Environment.ProcessPath!));
        ShowBackupState();
    }
}
