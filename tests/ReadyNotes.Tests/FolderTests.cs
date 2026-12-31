using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Data.Sqlite;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Services;
using ReadyNotes.Views;

namespace ReadyNotes.Tests;

// Folders in the list, its own order, and dragging
public class FolderTests
{
    private static T Named<T>(MainWindow w, string name) where T : class => (T)w.FindName(name);

    internal static Note[] Make(TestApp app, params string[] names)
    {
        var notes = names.Select(n => app.Work.NewNote(NoteDoc.FromText("text of " + n), n)).ToArray();
        for (int i = 0; i < notes.Length; i++) notes[i].Modified = DateTime.UtcNow.AddMinutes(-i); // newest first, as they are named
        app.Work.SetColor(notes, null); // the list looks again
        return notes;
    }

    // Without the note every new set starts with
    internal static TestApp Empty()
    {
        var app = new TestApp(w => w.DeleteForGood([.. w.Notes]));
        app.Window.AskName = (_, _, value) => value;
        return app;
    }

    /// <summary>What a row is called in the list.</summary>
    internal static string NameOf(ListRow row) => row switch { BinderRow b => b.Binder.Name, FolderRow f => f.Folder.Name, _ => ((NoteRow)row).Note.Title };

    // What the list has below the binder that is shown, as one line: a, [Work: b c], d
    private static string List(TestApp app)
    {
        Ui.Pump();
        return Line(Named<ListBox>(app.Window, "NoteList").Items.Cast<ListRow>().Where(r => r is FolderRow f ? f.Folder.BinderId == app.Work.Binder.Id : r is NoteRow n && n.Note.BinderId == app.Work.Binder.Id));
    }

    internal static string Line(IEnumerable<ListRow> rows)
    {
        var text = "";
        bool inside = false;
        foreach (var row in rows)
        {
            bool indented = row is NoteRow { Inset.Left: > 15 };
            if (inside && !indented) { text += "]"; inside = false; }
            text += text.Length == 0 ? "" : text.EndsWith(':') ? " " : inside ? " " : ", ";
            if (row is FolderRow f) { text += $"[{f.Folder.Name}{(f.Folder.Folded ? "" : ":")}"; inside = true; if (f.Folder.Folded) { text += "]"; inside = false; } }
            else text += ((NoteRow)row).Note.Title;
        }
        return text + (inside ? "]" : "");
    }

    // ---- Keeping them ---------------------------------------------------------------------------------------------------

    // The tables as version 1.1 of the app made them
    private static void MakeOldFile(string file)
    {
        using (var db = new SqliteConnection($"Data Source={file};Pooling=False"))
        {
            db.Open();
            using var c = db.CreateCommand();
            c.CommandText = """
                PRAGMA journal_mode=WAL;
                CREATE TABLE profiles(id TEXT PRIMARY KEY, name TEXT NOT NULL, color TEXT, position INTEGER NOT NULL, active_note TEXT);
                CREATE TABLE notes(id TEXT PRIMARY KEY, profile TEXT NOT NULL REFERENCES profiles(id), title TEXT, auto_title TEXT NOT NULL DEFAULT '', doc TEXT NOT NULL DEFAULT '', text TEXT NOT NULL DEFAULT '',
                    color TEXT, pinned INTEGER NOT NULL DEFAULT 0, created INTEGER NOT NULL, modified INTEGER NOT NULL, tab INTEGER, caret INTEGER NOT NULL DEFAULT 0, scroll REAL NOT NULL DEFAULT 0,
                    archived INTEGER, deleted INTEGER);
                CREATE TABLE versions(id INTEGER PRIMARY KEY AUTOINCREMENT, note TEXT NOT NULL, taken INTEGER NOT NULL, doc TEXT NOT NULL, text TEXT NOT NULL);
                CREATE INDEX versions_note ON versions(note, taken);
                CREATE TABLE images(id TEXT PRIMARY KEY, data BLOB NOT NULL);
                CREATE TABLE settings(key TEXT PRIMARY KEY, value TEXT NOT NULL);
                CREATE TABLE words(word TEXT PRIMARY KEY);
                PRAGMA user_version=1;
                INSERT INTO profiles VALUES('p', 'Main', NULL, 0, 'a');
                INSERT INTO notes(id, profile, title, doc, text, created, modified, tab) VALUES('a', 'p', 'old one', $doc, 'words', 1000, 2000, 0), ('b', 'p', 'old two', $doc, 'words', 1000, 3000, NULL);
                INSERT INTO versions(note, taken, doc, text) VALUES('a', 1500, $doc, 'earlier');
                INSERT INTO settings VALUES('app', '{"Theme":"Parchment","ListByTitle":true,"Profile":"p"}');
                """;
            c.Parameters.AddWithValue("$doc", DocXml.Write(NoteDoc.FromText("words")));
            c.ExecuteNonQuery();
        }
    }

    [Fact]
    public void Notes_of_the_version_before_are_taken_over_and_a_copy_is_kept()
    {
        using var temp = new TempFolder();
        MakeOldFile(temp["notes.db"]);
        // Windows can start a backup before the app was opened once after its update
        var made = Backup.Make(temp["notes.db"], temp["b"], true, new DateTime(2026, 12, 26, 20, 0, 0));
        Assert.Equal(2, made.Notes);
        using (var store = new NoteStore(temp["notes.db"], temp["safe"]))
        {
            Assert.Null(store.Recovery);
            var notes = store.LoadNotes();
            Assert.Equal(["old one", "old two"], notes.Select(n => n.Title).Order());
            Assert.All(notes, n => { Assert.Null(n.FolderId); Assert.Null(n.Order); Assert.Contains("words", store.LoadDoc(n.Id)); });
            Assert.Single(store.Versions("a"));
            var settings = AppSettings.Parse(store.Setting("app"));
            Assert.Equal((ListOrder.Name, AppTheme.Parchment), (settings.ListOrder, settings.Theme));
            Assert.DoesNotContain("ListByTitle", settings.ToJson());
            store.SaveFolder(new NoteFolder { Id = "f", BinderId = "p", Name = "Work" });
            notes[0].FolderId = "f";
            store.SaveNote(notes[0]);
            Assert.True(store.Flush());
        }
        var copy = Assert.Single(Directory.GetFiles(temp["safe"]));
        using (var db = NoteStore.Connect(copy, readOnly: true)) Assert.Equal(1, NoteStore.VersionOf(db));
        // Opened again it is not upgraded again, and a backup from before still comes back
        MakeOldFile(temp["older.db"]);
        using (var store = new NoteStore(temp["notes.db"], temp["safe"]))
        {
            Assert.Equal("Work", Assert.Single(store.LoadFolders()).Name);
            Assert.Equal("f", store.LoadNotes().Single(n => n.FolderId != null).FolderId);
            using var inside = Backup.Look(temp["older.db"], new HashSet<string>());
            Assert.Equal(2, store.TakeFrom(inside.Database, replace: true));
            Assert.Empty(store.LoadFolders());
            Assert.All(store.LoadNotes(), n => Assert.Null(n.FolderId));
        }
        Assert.Single(Directory.GetFiles(temp["safe"]));
    }

    [Fact]
    public void Folders_and_order_are_in_the_file_the_backup_and_the_saved_files() => Ui.Run(() =>
    {
        using var app = Empty();
        var n = Make(app, "a", "b", "c", "d");
        var work = app.Work.NewFolder("Work", [n[1], n[2]], n[1]);
        app.Work.Arrange([n[3]], null, n[0]);
        app.Work.Arrange([n[2]], work, n[1]);
        app.Work.ChangeFolder(work, folded: true);
        app.Work.ChangeFolder(work, folded: false);
        Assert.Equal("[Work: c b], d, a", List(app));
        app.Window.SaveEverything();
        using (var again = new NoteStore(AppPaths.Database))
        {
            var other = new Workspace(again);
            Assert.Equal(["Work", "d", "a"], other.Outline().Select(o => o is NoteFolder f ? f.Name : ((Note)o).Title));
            Assert.Equal(["c", "b"], other.NotesIn(Assert.Single(other.FoldersIn(other.Binder))).Select(x => x.Title));
        }
        var made = Backup.Make(AppPaths.Database, app.Temp["b"], true, DateTime.Now);
        using (var zip = System.IO.Compression.ZipFile.OpenRead(made.File!))
            Assert.Superset(new HashSet<string> { "Notes/Main/Work/b.md", "Notes/Main/Work/c.md", "Notes/Main/a.md" }, zip.Entries.Select(e => e.FullName).ToHashSet());
        app.Window.SaveAll(app.Temp["files"], ".txt", true, true);
        Assert.True(File.Exists(app.Temp[@"files\Main\Work\b.txt"]) && File.Exists(app.Temp[@"files\Main\d.txt"]));

        // The notes that are missing come back into their folder, also when that is gone too
        app.Work.DeleteForGood([n[1], n[2]]);
        app.Work.RemoveFolder(work);
        app.Window.SaveEverything();
        using (var inside = Backup.Look(made.File!, app.Work.Notes.Select(x => x.Id).ToHashSet())) app.Window.RestoreFrom(inside, everything: false);
        Assert.Equal("[Work: c b], d, a", List(app));
        app.Work.RemoveFolder(app.Work.FoldersIn(app.Work.Binder).Single());
        using (var inside = Backup.Look(made.File!, app.Work.Notes.Select(x => x.Id).ToHashSet())) app.Window.RestoreFrom(inside, everything: true);
        Assert.Equal("[Work: c b], d, a", List(app));
    });

    [Fact]
    public void What_can_be_done_with_folders() => Ui.Run(() =>
    {
        using var app = Empty();
        var w = app.Work;
        var n = Make(app, "a", "b", "c", "d", "e");
        Assert.Equal("a, b, c, d, e", List(app));
        var work = w.NewFolder("Work", [n[1], n[3]], n[1]);
        Assert.Equal(ListOrder.Newest, w.Settings.ListOrder); // a folder alone doesn't change how the list is sorted
        Assert.Equal("[Work: b d], a, c, e", List(app));
        Assert.Same(work, w.NewFolder("work ", [n[4]])); // the same name is the same folder
        Assert.Equal("[Work: b d e], a, c", List(app));
        w.SetPinned([n[2]], true);
        Assert.Equal("c, [Work: b d e], a", List(app));
        w.SetPinned([n[2]], false);

        // Closed, the folder stands for the note that is shown; a search finds what is in it
        app.Window.Show(n[3]);
        w.ChangeFolder(work, folded: true);
        Assert.Equal("[Work], a, c", List(app));
        var list = Named<ListBox>(app.Window, "NoteList");
        Assert.Equal(work, Assert.IsType<FolderRow>(list.SelectedItem).Folder);
        var search = Named<TextBox>(app.Window, "SearchBox");
        search.Text = "text of d";
        Assert.Equal("d", List(app));
        Assert.Contains("In the folder Work", list.Items.OfType<NoteRow>().First().Tip);
        search.Text = "";
        Assert.Equal("5", Named<TextBlock>(app.Window, "NotesCount").Text);

        // The archive and the recycle bin don't show folders, and a note that comes back is in its folder again
        w.Archive([n[1]]); w.ToBin([n[3]]);
        w.ChangeFolder(work, folded: false);
        Assert.Equal("[Work: e], a, c", List(app));
        app.Window.ShowPlace(NotePlace.Bin);
        Assert.Equal("d", List(app));
        app.Window.ShowPlace(NotePlace.Notes);
        w.Restore([n[1]]); w.Restore([n[3]]);
        Assert.Equal("[Work: b d e], a, c", List(app));
        Assert.Equal("Work", w.FolderOf(w.Duplicate(n[1]))?.Name);
        w.DeleteForGood([w.Notes.Single(x => x.Title == "b (copy)")]);

        // Another binder: into the folder of that name, if there is one
        var other = w.NewBinder("Other", null);
        w.MoveTo([n[1]], other);
        Assert.Null(n[1].FolderId);
        app.Window.SwitchTo(other);
        w.NewFolder("Work", [], null);
        w.MoveTo([n[3]], other);
        Assert.Equal("[Work: d], b", List(app));
        w.RemoveBinder(other, w.Binders[0]);
        Assert.Equal("[Work: d e], a, b, c", List(app));

        // Removing a folder asks, and its notes stay
        var asked = new List<string>();
        bool answer = false;
        app.Window.Sure = (_, text, _) => { asked.Add(text); return answer; };
        void Key(Key key) { list.UpdateLayout(); Keyboard.Focus((ListBoxItem)list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem)); list.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(list)!, 0, key) { RoutedEvent = UIElement.PreviewKeyDownEvent }); Ui.Pump(); }
        void Pick(string name) => list.SelectedItem = list.Items.Cast<ListRow>().First(r => NameOf(r) == name);
        Pick("Work"); Key(System.Windows.Input.Key.Left);
        Assert.Equal("[Work], a, b, c", List(app));
        Pick("Work"); Key(System.Windows.Input.Key.Right);
        app.Window.AskName = (_, _, value) => { Assert.Equal("Work", value); return "Job"; };
        Pick("Work"); Key(System.Windows.Input.Key.F2);
        Assert.Equal("[Job: d e], a, b, c", List(app));
        Pick("Job"); Key(System.Windows.Input.Key.Delete);
        Assert.Contains("\"Job\"", Assert.Single(asked));
        Assert.Contains("stay", asked[0]);
        Assert.Equal("[Job: d e], a, b, c", List(app));
        w.UseOrder(ListOrder.Own);
        w.MoveBy(w.FolderNamed(w.Binder, "job")!, 1);
        Assert.Equal("a, [Job: d e], b, c", List(app));
        answer = true;
        Pick("Job"); Key(System.Windows.Input.Key.Delete);
        Assert.Equal("a, d, e, b, c", List(app));
        Assert.Empty(w.FoldersIn(w.Binder));

        // The user's own order is still there after looking at the others
        w.UseOrder(ListOrder.Name); Assert.Equal("a, b, c, d, e", List(app));
        w.UseOrder(ListOrder.Own); Assert.Equal("a, d, e, b, c", List(app));
        w.MoveBy(n[2], 1); w.MoveBy(n[0], -1); Assert.Equal("a, d, e, b, c", List(app)); // the ends
        w.MoveBy(n[2], -1); w.MoveBy(n[0], 1); Assert.Equal("d, a, e, c, b", List(app));
        w.NewNote(NoteDoc.FromText("x"), "new"); Assert.Equal("new, d, a, e, c, b", List(app));
        // An empty folder, from the menu or the button
        app.Window.AskName = (_, _, value) => value;
        app.Window.Do("newfolder"); app.Window.Do("newfolder");
        Assert.StartsWith("[New folder:], [New folder 2:], new", List(app));
        app.Window.AskName = (_, _, _) => null; app.Window.Do("newfolder"); // Cancel
        Assert.Equal(2, w.FoldersIn(w.Binder).Count());
    });

    // ---- Dragging -------------------------------------------------------------------------------------------------------

    /// <summary>A mouse of the test's own: what it does goes in where Windows reports the real one, so the window finds, takes and lets go of things by itself.</summary>
    internal sealed class TestMouse : IDisposable
    {
        [DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] keys);
        private static readonly Assembly Core = typeof(Mouse).Assembly;
        private const BindingFlags All = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
        private readonly MainWindow _window;
        private readonly ListBox _list;
        // Windows gives the mouse to one program at a time, so runs of the tests side by side take turns
        private readonly Mutex _turn = new(false, "ReadyNotes-test-mouse");
        public Point At; // in the list

        // Windows takes the mouse back from windows that aren't in front, and those of the tests never are. While time passes in a test that doesn't count.
        internal static bool Waiting;
        static TestMouse() => EventManager.RegisterClassHandler(typeof(DockPanel), Mouse.LostMouseCaptureEvent, new MouseEventHandler((s, e) => { if (Waiting && s == e.OriginalSource) e.Handled = true; }));
        public static void Wait(int milliseconds) { Waiting = true; try { Ui.Wait(milliseconds); } finally { Waiting = false; } }

        public TestMouse(MainWindow w)
        {
            (_window, _list) = (w, Named<ListBox>(w, "NoteList"));
            w.MouseAt = _ => At;
            w.PostIts.MouseAt = over => _list.TranslatePoint(At, over);
            try { _turn.WaitOne(60_000); } catch (AbandonedMutexException) { }
        }

        private void Report(int actions)
        {
            var source = PresentationSource.FromVisual(_window)!;
            var at = source.CompositionTarget!.TransformToDevice.Transform(_list.TranslatePoint(At, (UIElement)source.RootVisual));
            var type = Core.GetType("System.Windows.Input.RawMouseInputReport", true)!;
            var kind = Core.GetType("System.Windows.Input.RawMouseActions", true)!;
            var report = type.GetConstructors(All)[0].Invoke([InputMode.Foreground, Environment.TickCount, source, Enum.ToObject(kind, actions), (int)at.X, (int)at.Y, 0, IntPtr.Zero]);
            var args = (InputEventArgs)Core.GetType("System.Windows.Input.InputReportEventArgs", true)!.GetConstructors(All)[0].Invoke([Mouse.PrimaryDevice, report]);
            args.RoutedEvent = (RoutedEvent)typeof(InputManager).GetField("PreviewInputReportEvent", All)!.GetValue(null)!;
            InputManager.Current.ProcessInput(args);
        }

        private static void Button(bool down) { var keys = new byte[256]; if (down) keys[1] = 0x80; SetKeyboardState(keys); }

        public void Move(double x, double y) { At = new Point(x, y); Report(0x10 | 2); }
        public void Down() { Button(true); Report(0x10 | 0x40); }
        public void Up() { Report(0x10 | 0x80); Button(false); Ui.Pump(); }
        public void RightClick()
        {
            var keys = new byte[256]; keys[2] = 0x80; SetKeyboardState(keys);
            Report(0x10 | 0x100);
            SetKeyboardState(new byte[256]);
            Report(0x10 | 0x200);
        }
        public void Dispose() { Button(false); if (Mouse.Captured != null) Mouse.Capture(null); _turn.ReleaseMutex(); _turn.Dispose(); }
    }

    internal static FrameworkElement Item(TestApp app, string name)
    {
        var list = Named<ListBox>(app.Window, "NoteList");
        list.UpdateLayout();
        return (FrameworkElement)list.ItemContainerGenerator.ContainerFromItem(list.Items.Cast<ListRow>().First(r => NameOf(r) == name));
    }

    internal static Point Spot(TestApp app, string name, double part)
    {
        var item = Item(app, name);
        return item.TranslatePoint(new Point(60, item.ActualHeight * part), Named<ListBox>(app.Window, "NoteList"));
    }

    // Takes a row by its middle and carries it in steps to a part of another one (0 its upper edge, 1 its lower one)
    internal static string? Carry(TestApp app, TestMouse mouse, string from, string to, double part, bool drop = true)
    {
        Ui.Pump();
        var (start, end) = (Spot(app, from, 0.5), Spot(app, to, part));
        mouse.Move(start.X, start.Y); mouse.Down();
        Assert.False(app.Window.IsDragging);
        for (int i = 1; i <= 8; i++) mouse.Move(start.X + (end.X - start.X) * i / 8 + (i < 8 ? 9 : 0), start.Y + (end.Y - start.Y) * i / 8);
        Assert.True(app.Window.IsDragging, "nothing floats");
        var hint = app.Window.DropHint;
        if (drop) { mouse.Up(); Assert.False(app.Window.IsDragging); Assert.Null(Mouse.Captured); }
        return hint;
    }

    [Fact]
    public void Notes_can_be_dragged_up_and_down() => Ui.Run(() =>
    {
        using var app = Empty();
        var n = Make(app, "a", "b", "c", "d");
        app.Window.Show(n[0]); app.Window.UpdateLayout();
        using var mouse = new TestMouse(app.Window);
        Assert.Equal("a, b, c, d", List(app));

        // A click opens a note, and dragging doesn't
        var at = Spot(app, "b", 0.5);
        mouse.Move(at.X, at.Y); mouse.Down(); mouse.Move(at.X + 2, at.Y + 1); mouse.Up();
        Assert.Same(n[1], app.Window.Page!.Note);
        Assert.Equal((ListOrder.Newest, false), (app.Work.Settings.ListOrder, app.Window.IsDragging));
        // Put down where it was, nothing changes
        Carry(app, mouse, "c", "c", 0.9);
        Assert.Equal(("a, b, c, d", ListOrder.Newest), (List(app), app.Work.Settings.ListOrder));

        Assert.Null(Carry(app, mouse, "d", "b", 0.1));
        Assert.Equal("a, d, b, c", List(app));
        Assert.Equal(ListOrder.Own, app.Work.Settings.ListOrder);
        Assert.Equal("My order", Named<Button>(app.Window, "ListAction").Content);
        Assert.Same(n[1], app.Window.Page!.Note);
        Carry(app, mouse, "a", "c", 0.95);
        Assert.Equal("d, b, c, a", List(app));
        Carry(app, mouse, "c", "d", 0.05);
        Assert.Equal("c, d, b, a", List(app));
        n[0].Modified = DateTime.UtcNow.AddHours(1); // writing in it doesn't move it any more
        app.Work.SetColor([n[0]], null);
        Assert.Equal("c, d, b, a", List(app));

        // While it floats its row is pale; Esc puts it back
        Carry(app, mouse, "a", "c", 0.05, drop: false);
        var rows = Named<ListBox>(app.Window, "NoteList").Items.OfType<NoteRow>().ToList();
        Assert.True(rows.Single(r => r.Note == n[0]).Shade < 0.5);
        Assert.All(rows.Where(r => r.Note != n[0]), r => Assert.Equal(1, r.Shade));
        app.Window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(app.Window)!, 0, Key.Escape) { RoutedEvent = UIElement.PreviewKeyDownEvent });
        Assert.False(app.Window.IsDragging);
        mouse.Up();
        Assert.Equal("c, d, b, a", List(app));
        Assert.All(Named<ListBox>(app.Window, "NoteList").Items.OfType<NoteRow>(), r => Assert.Equal(1, r.Shade));
        // So does letting go far beside the list, and losing the mouse to another program
        var start = Spot(app, "a", 0.5);
        mouse.Move(start.X, start.Y); mouse.Down(); mouse.Move(start.X + 20, start.Y); mouse.Move(700, 20); mouse.Up();
        Assert.Equal("c, d, b, a", List(app));
        Carry(app, mouse, "a", "c", 0.05, drop: false);
        Mouse.Capture(null);
        Assert.False(app.Window.IsDragging);
        mouse.Up();
        Assert.Equal("c, d, b, a", List(app));

        // Several that are selected go together
        var list = Named<ListBox>(app.Window, "NoteList");
        list.SelectedItems.Clear();
        foreach (var r in list.Items.OfType<NoteRow>().Where(r => r.Note == n[1] || r.Note == n[2]).Reverse().ToList()) list.SelectedItems.Add(r);
        Carry(app, mouse, "c", "a", 0.95);
        Assert.Equal("d, a, c, b", List(app));
    });

    [Fact]
    public void A_note_dropped_on_another_makes_a_folder() => Ui.Run(() =>
    {
        using var app = Empty();
        var n = Make(app, "a", "b", "c", "d", "e");
        app.Window.Show(n[0]); app.Window.UpdateLayout();
        using var mouse = new TestMouse(app.Window);
        var asked = "";
        app.Window.AskName = (_, text, value) => { asked = text; return value == "New folder" ? "Work" : value; };

        Assert.Equal("New folder with \"b\"", Carry(app, mouse, "d", "b", 0.5));
        Assert.Equal("Name of the folder for \"b\" and \"d\".", asked);
        Assert.Equal("[Work: b d], a, c, e", List(app));
        Assert.Equal(ListOrder.Newest, app.Work.Settings.ListOrder);
        // Cancel leaves both as they were
        app.Window.AskName = (_, _, _) => null;
        Carry(app, mouse, "a", "c", 0.5);
        Assert.Equal("[Work: b d], a, c, e", List(app));

        Assert.Equal("Into \"Work\"", Carry(app, mouse, "e", "Work", 0.6));
        Assert.Equal("[Work: b d e], a, c", List(app));
        Assert.Null(Carry(app, mouse, "c", "d", 0.2)); // between two of its notes
        Assert.Equal("[Work: b c d e], a", List(app));
        Assert.Null(Carry(app, mouse, "b", "a", 0.95)); // and out again
        Assert.Equal("[Work: c d e], a, b", List(app));
        Carry(app, mouse, "d", "a", 0.1); // right below the folder
        Assert.Equal("[Work: c e], d, a, b", List(app));
        Carry(app, mouse, "c", "e", 0.9);
        Assert.Equal("[Work: e c], d, a, b", List(app));

        // A folder takes its notes along, and doesn't go into another one
        var play = app.Work.NewFolder("Play", [n[0]], n[0]);
        Assert.Equal("[Work: e c], d, [Play: a], b", List(app));
        Assert.Null(Carry(app, mouse, "Work", "b", 0.9));
        Assert.Equal("d, [Play: a], b, [Work: e c]", List(app));
        Assert.Null(Carry(app, mouse, "Work", "Play", 0.5));
        Assert.Equal("d, [Work: e c], [Play: a], b", List(app));

        // A click closes and opens a folder, and one that is closed opens when a note stays above it
        void ClickOn(string name) { var p = Spot(app, name, 0.5); mouse.Move(p.X, p.Y); mouse.Down(); mouse.Up(); }
        ClickOn("Play");
        Assert.Equal("d, [Work: e c], [Play], b", List(app));
        Carry(app, mouse, "d", "Play", 0.6, drop: false);
        TestMouse.Wait(1100);
        Assert.True(app.Window.IsDragging);
        Assert.Equal("d, [Work: e c], [Play: a], b", List(app));
        mouse.Up();
        Assert.Equal(play, app.Work.FolderOf(n[3]));
        Assert.Equal("[Work: e c], [Play: d a], b", List(app));

        // While searching there is nothing to drag
        Named<TextBox>(app.Window, "SearchBox").Text = "text"; Ui.Pump();
        var s = Spot(app, "a", 0.5);
        mouse.Move(s.X, s.Y); mouse.Down(); mouse.Move(s.X, s.Y + 60);
        Assert.False(app.Window.IsDragging);
        mouse.Up();
    });

    [Fact]
    public void A_long_list_scrolls_along() => Ui.Run(() =>
    {
        using var app = Empty();
        var n = Make(app, [.. Enumerable.Range(10, 60).Select(i => "note " + i)]);
        app.Window.Show(n[0]); app.Window.UpdateLayout();
        using var mouse = new TestMouse(app.Window);
        var list = Named<ListBox>(app.Window, "NoteList");
        static ScrollViewer Scroll(DependencyObject d) => VisualTreeHelper.GetChild(d, 0) is var c && c is ScrollViewer s ? s : Scroll(c);
        var scroll = Scroll(list);
        list.ScrollIntoView(list.Items[^1]); Ui.Pump();
        double bottom = scroll.VerticalOffset;
        Assert.True(bottom > 100);
        // Taking a note doesn't make the list jump
        var start = Spot(app, "note 65", 0.5);
        mouse.Move(start.X, start.Y); mouse.Down(); mouse.Move(start.X + 10, start.Y - 5); TestMouse.Wait(50);
        Assert.True(app.Window.IsDragging);
        Assert.Equal(bottom, scroll.VerticalOffset, 1.0);
        mouse.Move(60, 3);
        for (int i = 0; i < 40 && scroll.VerticalOffset > 0; i++) TestMouse.Wait(200);
        Assert.Equal(0, scroll.VerticalOffset, 0.5);
        var top = Spot(app, "note 10", 0.1);
        mouse.Move(60, Math.Max(1, top.Y)); mouse.Up();
        Assert.StartsWith("note 65, note 10, note 11", List(app));
    });
}
