using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Services;
using ReadyNotes.Views;
using static ReadyNotes.Tests.FolderTests;

namespace ReadyNotes.Tests;

/// <summary>A folder of files that is dropped, pasted or given at the start.</summary>
public class TextFolderTests
{
    static TextFolderTests() => BinderLock.UsualRounds = 1000;

    private static string Put(TempFolder t, string path, string text = "words") { var p = t[path]; Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllText(p, text); return p; }

    // Recipes: Day 2, Day 10, cake; Soups: leek; Soups/Old: beans; and a picture, a PDF and something hidden
    private static string Recipes(TempFolder t)
    {
        Put(t, @"Recipes\Day 10.txt", "ten"); Put(t, @"Recipes\Day 2.txt", "two"); Put(t, @"Recipes\cake.md", "# Cake\n\n- flour"); Put(t, @"Recipes\Soups\leek.txt", "leek"); Put(t, @"Recipes\Soups\Old\beans.txt", "beans");
        Put(t, @"Recipes\list.pdf", "%PDF-1.4 looks like text"); File.WriteAllBytes(t[@"Recipes\cake.png"], FakeImages.Dot);
        File.SetAttributes(Put(t, @"Recipes\hidden.txt"), FileAttributes.Hidden);
        Put(t, @"Recipes\.git\config"); File.SetAttributes(t[@"Recipes\.git"], FileAttributes.Hidden | FileAttributes.Directory);
        return t["Recipes"];
    }

    private static List<Button> ButtonsOf(DependencyObject o) => [.. LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().SelectMany(c => c is Button b ? [b] : ButtonsOf(c))];
    private static List<T> In<T>(DependencyObject o) where T : DependencyObject => [.. LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().SelectMany(c => c is T t ? [t] : In<T>(c))];
    private static string TextOf(Window w) => string.Join("\n", In<TextBlock>(w).Select(t => t.Text));

    // Answers the question as the user would, once the folder is looked through
    private static void Answer(TestApp app, string? button, bool subfolders = true, Action<FolderWindow>? look = null) => app.Window.AskFolders = w =>
    {
        w.Owner = app.Window;
        w.Dispatcher.BeginInvoke(() =>
        {
            for (var end = Environment.TickCount64 + 8000; w.Found == null && Environment.TickCount64 < end;) Ui.Wait(20);
            var box = Assert.Single(In<CheckBox>(w));
            if (!subfolders) { box.IsChecked = false; box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
            try { look?.Invoke(w); }
            finally { if (button == null) w.Close(); else { var b = ButtonsOf(w).Single(b => (string)b.Content == button); if (b.IsEnabled) b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); else w.Close(); } }
        }, DispatcherPriority.Background);
        w.ShowDialog();
    };

    private static string ListOf(TestApp app, Binder b) => string.Join(", ", app.Work.Outline(b).Select(o => o is NoteFolder f ? $"[{f.Name}: {string.Join(" ", app.Work.NotesIn(f).Select(n => n.Title))}]" : ((Note)o).Title));

    [Fact]
    public void A_folder_is_looked_through()
    {
        using var t = new TempFolder();
        var f = TextFolder.Look(Recipes(t));
        Assert.Equal("Recipes", f.Name);
        Assert.Equal(["cake.md", "Day 2.txt", "Day 10.txt", "leek.txt", "beans.txt"], f.Files.Select(x => Path.GetFileName(x.Path)));
        Assert.Equal(["", "", "", "Soups", "Soups › Old"], f.Files.Select(x => x.Within));
        Assert.Equal((2, 0, 0, false), (f.Others, f.TooLarge, f.Closed, f.TooMuch));
        // Without a known ending the contents tell
        Put(t, @"More\README", "read me"); Put(t, @"More\setup.nfo", "caf\u00e9"); File.WriteAllBytes(t[@"More\data.xyz"], [1, 2, 0, 4]); File.WriteAllBytes(t[@"More\odd"], [1, 2, 3, 65]); File.WriteAllBytes(t[@"More\wide.abc"], [0xFF, 0xFE, 65, 0]); Put(t, @"More\empty.txt", ""); Put(t, @"More\nothing", "");
        using (var big = File.Create(t[@"More\big.log"])) big.SetLength(TextFolder.LargestFile + 1);
        f = TextFolder.Look(t["More"]);
        Assert.Equal(["empty.txt", "README", "setup.nfo", "wide.abc"], f.Files.Select(x => Path.GetFileName(x.Path)));
        Assert.Equal((3, 1), (f.Others, f.TooLarge));
        // One that isn't there, and a stop
        Assert.Equal(1, TextFolder.Look(t["Gone"]).Closed);
        Assert.Throws<OperationCanceledException>(() => TextFolder.Look(t["More"], new CancellationToken(true)));
        Assert.NotEqual("", TextFolder.NameOf(Path.GetPathRoot(t.Folder)!)); Assert.DoesNotContain("\\", TextFolder.NameOf(Path.GetPathRoot(t.Folder)!));
    }

    [Fact]
    public void A_folder_linked_to_itself_and_one_that_is_too_large_come_to_an_end()
    {
        using var t = new TempFolder();
        Put(t, @"Loop\a.txt");
        using (var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{t[@"Loop\again"]}\" \"{t["Loop"]}\"") { CreateNoWindow = true, UseShellExecute = false })!) p.WaitForExit();
        Assert.True(Directory.Exists(t[@"Loop\again"]));
        Assert.Single(TextFolder.Look(t["Loop"]).Files);
        Directory.Delete(t[@"Loop\again"]);
        for (int i = 0; i <= TextFolder.MostFiles; i++) Put(t, $@"Many\{i % 20}\{i}.txt", "");
        var f = TextFolder.Look(t["Many"]);
        Assert.True(f.TooMuch); Assert.Equal(TextFolder.MostFiles, f.Files.Count);
    }

    [Fact]
    public void It_goes_into_the_binder_that_is_shown() => Ui.Run(() =>
    {
        using var app = Empty();
        Make(app, "a", "b");
        var here = app.Work.Binder;
        int tabs = app.Work.Tabs.Count, binders = app.Work.Binders.Count;
        var words = "";
        Answer(app, "Add to this binder", look: w => words = TextOf(w) + In<CheckBox>(w)[0].Content);
        app.Window.BringInFiles([Recipes(app.Temp)]); Ui.Pump();
        Assert.Equal("[Soups: leek], [Soups › Old: beans], cake, Day 2, Day 10, a, b", ListOf(app, here));
        Assert.Contains("Where should the 5 text files in \"Recipes\" go?", words); Assert.Contains($"This binder is \"{here.Name}\". A new one will be named \"Recipes\".", words);
        Assert.Contains("Left out: 2 files aren't text", words); Assert.Contains("With the 2 files in 2 subfolders, which become folders in the list", words);
        Assert.Equal((binders, tabs + 1), (app.Work.Binders.Count, app.Work.Tabs.Count)); // only the first one is open
        Assert.Equal("cake", app.Window.Page!.Note.Title); Assert.Contains("flour", app.Window.Page.Note.Text);
        Assert.StartsWith($"Added 5 notes to \"{here.Name}\"", ((TextBlock)app.Window.FindName("CountText")).Text);
        // Everything is on the disk, and the files are as they were
        app.Work.SaveAll(); app.Store.Flush();
        Assert.Equal("two", app.Store.LoadNotes().Single(n => n.Title == "Day 2").Text);
        Assert.Contains("ten", app.Store.LoadDoc(app.Work.Notes.Single(n => n.Title == "Day 10").Id));
        Assert.Equal("ten", File.ReadAllText(app.Temp[@"Recipes\Day 10.txt"]));
        // Once more, without the subfolders, when the user arranges the list: on top again, in the same order
        app.Work.UseOrder(ListOrder.Own);
        Answer(app, "Add to this binder", subfolders: false);
        app.Window.BringInFiles([app.Temp["Recipes"]]); Ui.Pump();
        Assert.StartsWith("cake, Day 2, Day 10, ", string.Join(", ", app.Work.Outline(here).OfType<Note>().Select(n => n.Title)));
        Assert.Equal(1 + 1, app.Work.In(here).Count(n => n.FolderId != null));
    });

    [Fact]
    public void It_becomes_a_binder_with_its_name() => Ui.Run(() =>
    {
        using var app = Empty();
        Make(app, "a");
        var here = app.Work.Binder;
        Answer(app, "Make a new binder");
        app.Window.BringInFiles([Recipes(app.Temp)]); Ui.Pump();
        var made = app.Work.Binders[^1];
        Assert.Equal("Recipes", made.Name); Assert.Same(made, app.Work.Binder);
        Assert.Equal("[Soups: leek], [Soups › Old: beans], cake, Day 2, Day 10", ListOf(app, made));
        Assert.Equal("a", ListOf(app, here));
        Assert.NotNull(made.Color); Assert.NotEqual(here.Color, made.Color);
        // There is one with that name now
        var words = "";
        Answer(app, "Make a new binder", look: w => words = TextOf(w));
        app.Window.BringInFiles([app.Temp["Recipes"]]); Ui.Pump();
        Assert.Contains("A new one will be named \"Recipes (2)\"", words); Assert.Equal("Recipes (2)", app.Work.Binder.Name);
        // Several folders: a binder from each that has text; a file beside them is asked about by itself
        Put(app.Temp, @"One\x.txt"); Put(app.Temp, @"Two\y.txt"); Put(app.Temp, @"Pictures\z.pdf"); var file = Put(app.Temp, "alone.txt", "alone");
        var asked = 0; app.Window.AskWhere = (files, _) => { asked++; Assert.Equal([file], files); return BringIn.OwnTab; };
        Answer(app, "Make a binder from each");
        int before = app.Work.Binders.Count;
        app.Window.BringInFiles([app.Temp["One"], file, app.Temp["Two"], app.Temp["Pictures"]]); Ui.Pump();
        Assert.Equal(1, asked); Assert.Equal(["One", "Two"], app.Work.Binders.Skip(before).Select(b => b.Name)); Assert.Equal("One", app.Work.Binder.Name);
        // It all is there after a new start
        app.Work.SaveAll(); app.Store.Flush();
        Assert.Contains(app.Store.LoadBinders(), b => b.Name == "Two"); Assert.Equal("Soups › Old", app.Store.LoadFolders().Last(f => f.BinderId == made.Id && f.Name != "Soups").Name);
    });

    [Fact]
    public void Nothing_happens_without_an_answer_or_without_text() => Ui.Run(() =>
    {
        using var app = Empty();
        Make(app, "a");
        var before = (app.Work.Notes.Count(), app.Work.Binders.Count);
        Answer(app, null);
        app.Window.BringInFiles([Recipes(app.Temp)]); Ui.Pump();
        Assert.Equal(before, (app.Work.Notes.Count(), app.Work.Binders.Count));
        var words = "";
        Put(app.Temp, @"Pictures\z.pdf");
        Answer(app, "Make a new binder", look: w => { words = TextOf(w); Assert.All(ButtonsOf(w), b => Assert.Equal((string)b.Content == "Cancel", b.IsEnabled)); });
        app.Window.BringInFiles([app.Temp["Pictures"]]); Ui.Pump();
        Assert.Contains("There are no text files in \"Pictures\".", words); Assert.Contains("1 file isn't text", words);
        Directory.CreateDirectory(app.Temp["Nothing"]);
        app.Window.BringInFiles([app.Temp["Nothing"]]); Ui.Pump();
        Assert.Equal(before, (app.Work.Notes.Count(), app.Work.Binders.Count));
        // All of it in subfolders: without them there is nothing to add
        Put(app.Temp, @"Deep\in\x.txt");
        Answer(app, "Make a new binder", subfolders: false, look: w => Assert.Contains("All text files in \"Deep\" are in its subfolders.", TextOf(w)));
        app.Window.BringInFiles([app.Temp["Deep"]]); Ui.Pump();
        Assert.Equal(before, (app.Work.Notes.Count(), app.Work.Binders.Count));
    });

    [Fact]
    public void A_locked_binder_asks_for_its_password_only_when_it_is_to_take_the_files() => Ui.Run(() =>
    {
        using var app = Empty();
        Make(app, "a");
        var own = app.Work.NewBinder("Private", null);
        app.Work.SetPassword(own, "made up words"); app.Work.Lock(own); app.Window.Show((Note?)null); app.Work.Switch(own); Ui.Pump();
        Put(app.Temp, @"Letters\zebra.txt", "the zebra diary");
        int asked = 0; app.Window.AskUnlock = _ => { asked++; return false; };
        Answer(app, "Add to this binder");
        app.Window.BringInFiles([app.Temp["Letters"]]); Ui.Pump();
        Assert.Equal((1, 1), (asked, app.Work.Notes.Count()));
        app.Window.AskUnlock = b => { asked++; return app.Work.Unlock(b, "made up words"); };
        app.Window.BringInFiles([app.Temp["Letters"]]); Ui.Pump();
        Assert.Equal("zebra", ListOf(app, own)); Assert.Equal(2, asked);
        app.Work.SaveAll(); app.Store.Flush();
        app.Work.Lock(own); app.Window.Show((Note?)null); Ui.Pump();
        foreach (var f in Directory.GetFiles(app.Temp.Folder, "notes.db*")) using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var m = new MemoryStream()) { s.CopyTo(m); Assert.DoesNotContain("zebra diary", System.Text.Encoding.Latin1.GetString(m.ToArray())); }
        // A new binder needs no password
        Answer(app, "Make a new binder");
        app.Window.BringInFiles([app.Temp["Letters"]]); Ui.Pump();
        Assert.Equal((2, "Letters"), (asked, app.Work.Binder.Name)); Assert.True(own.IsLocked);
    });

    [Fact]
    public void A_folder_can_be_dropped_on_the_icon_of_the_app() => Ui.Run(() =>
    {
        using var app = Empty();
        Make(app, "a");
        Answer(app, "Make a new binder");
        app.Window.Open([Recipes(app.Temp)]);
        Assert.Single(app.Work.Binders); // the app may still be starting
        Ui.Pump(); Ui.Wait(100);
        Assert.Equal("Recipes", app.Work.Binder.Name);
    });

    [Fact]
    public void A_large_folder_is_added_quickly() => Ui.Run(() =>
    {
        using var app = Empty();
        Make(app, "a");
        for (int i = 0; i < 1500; i++) Put(app.Temp, $@"Large\{i / 100}\Note {i}.txt", $"Number {i}\n" + string.Join("\n", Enumerable.Repeat("some words in a line of text", 30)));
        Answer(app, "Make a new binder");
        var time = Stopwatch.StartNew();
        app.Window.BringInFiles([app.Temp["Large"]]); Ui.Pump(); app.Store.Flush();
        time.Stop();
        Assert.Equal(1501, app.Store.LoadNotes().Count);
        Assert.True(time.ElapsedMilliseconds < 5000, $"{time.ElapsedMilliseconds} ms");
    });

    [Fact]
    public void Many_steps_show_how_far_they_are_and_can_be_stopped() => Ui.Run(() =>
    {
        using var app = Empty();
        StepsWindow? seen = null; var words = "";
        void When(Func<StepsWindow, bool> then)
        {
            var timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(20) };
            timer.Tick += (_, _) => { if (app.Window.OwnedWindows.OfType<StepsWindow>().FirstOrDefault() is { } w && then(w)) timer.Stop(); };
            timer.Start();
        }
        // All of them, once each and in order
        var did = new List<int>();
        When(w => { seen = w; words = TextOf(w); return words.Contains(" of "); });
        Assert.True(StepsWindow.Run(app.Window, "Add a folder", "Reading file", 90, i => { did.Add(i); Thread.Sleep(10); }));
        Assert.Equal(Enumerable.Range(0, 90), did); Assert.NotNull(seen); Assert.Matches(@"^Reading file \d+ of 90\.\.\.", words);
        // Stopped
        did.Clear();
        When(w => { if (!TextOf(w).Contains(" of ")) return false; ButtonsOf(w).Single().RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); w.Close(); return true; });
        Assert.False(StepsWindow.Run(app.Window, "Add a folder", "Reading file", 500, i => { did.Add(i); Thread.Sleep(10); }));
        Assert.InRange(did.Count, 20, 200);
        // Few and quick ones need no window
        seen = null; Assert.True(StepsWindow.Run(app.Window, "", "", 5, _ => { })); Assert.Null(seen);
        Assert.True(StepsWindow.Run(app.Window, "", "", 0, _ => throw new InvalidOperationException()));
    });

    [Fact]
    public void When_the_disk_refuses_the_notes_they_are_written_as_soon_as_it_takes_them() => Ui.Run(() =>
    {
        using var app = Empty();
        app.Store.Flush();
        using var other = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={AppPaths.Database};Pooling=False"); other.Open();
        void Sql(string sql) { using var c = other.CreateCommand(); c.CommandText = sql; c.ExecuteNonQuery(); }
        Sql("CREATE TRIGGER refuse BEFORE UPDATE OF doc ON notes BEGIN SELECT RAISE(ABORT, 'not now'); END");
        var made = app.Work.AddNotes(app.Work.Binder, [("one", NoteDoc.FromText("first words"), ""), ("two", NoteDoc.FromText("second words"), "Sub")]);
        Ui.Wait(300);
        Assert.DoesNotContain(app.Store.LoadNotes(), n => n.Text.Length > 0);
        Sql("DROP TRIGGER refuse");
        for (var end = Environment.TickCount64 + 6000; app.Store.LoadNotes().Count(n => n.Text.Length > 0) < 2 && Environment.TickCount64 < end;) Ui.Wait(100);
        Assert.Equal(["first words", "second words"], app.Store.LoadNotes().OrderBy(n => n.Title).Select(n => n.Text));
        Assert.Equal(made[1].FolderId, app.Store.LoadFolders().Single().Id);
    });
}
