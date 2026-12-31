using System.Windows;
using System.Windows.Controls;
using ReadyNotes.Controls;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Services;
using ReadyNotes.Views;

namespace ReadyNotes.Tests;

public class WindowTests
{
    private static T Named<T>(MainWindow w, string name) where T : class => (T)w.FindName(name);

    private static void Type(MainWindow w, string text)
    {
        var e = w.Page!.Editor;
        e.InsertText(text);
        Ui.Pump();
    }

    private static IEnumerable<T> All<T>(DependencyObject from) where T : DependencyObject
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var c = System.Windows.Media.VisualTreeHelper.GetChild(from, i);
            if (c is T t) yield return t;
            foreach (var inner in All<T>(c)) yield return inner;
        }
    }

    [Fact]
    public void What_is_typed_is_on_the_disk_without_saving() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("new");
        Type(app.Window, "First line\nsecond");
        app.Store.Flush();
        // Read from the file as another program would, with the app still open
        using var other = new NoteStore(CopyOf(app));
        Assert.Equal("First line\nsecond", other.LoadNotes().Single(n => n.Id == app.Window.Page!.Note.Id).Text);
        Assert.Equal("First line", app.Window.Page!.Note.Title);
        Assert.StartsWith("First line", app.Window.Title);
    });

    private static string CopyOf(TestApp app)
    {
        foreach (var f in new[] { "", "-wal", "-shm" })
            if (File.Exists(AppPaths.Database + f))
                using (var from = new FileStream(AppPaths.Database + f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var to = File.Create(app.Temp["copy.db" + f])) from.CopyTo(to);
        return app.Temp["copy.db"];
    }

    [Fact]
    public void Tabs_stand_in_rows() => Ui.Run(() =>
    {
        using var app = new TestApp();
        while (app.Work.Tabs.Count < 12) app.Window.Do("new");
        Ui.Pump();
        var panel = All<TabRowsPanel>(app.Window).Single();
        List<int> Rows() => panel.Children.Cast<UIElement>().GroupBy(c => Math.Round(c.TranslatePoint(new Point(), panel).Y)).OrderBy(g => g.Key).Select(g => g.Count()).ToList();
        Assert.Equal([5, 5, 2], Rows());
        app.Window.SetPerRow(4);
        Ui.Pump();
        Assert.Equal([4, 4, 4], Rows());
        app.Window.SetPerRow(0);
        Ui.Pump();
        Assert.True(Rows().Count >= 2);
        app.Window.SetPerRow(20);
        Ui.Pump();
        Assert.Equal([12], Rows());
        Assert.All(panel.Children.Cast<FrameworkElement>(), c => Assert.InRange(c.ActualWidth, 20, 230));

        var third = app.Work.Tabs[2];
        app.Work.MoveTab(2, 7);
        Assert.Same(third, app.Work.Tabs[7]);
        app.Window.Show(third);
        Type(app.Window, "third");
        app.Window.Do("close");
        Assert.DoesNotContain(third, app.Work.Tabs);
        Assert.Equal(NotePlace.Notes, third.Place); // closing a tab leaves the note in the list
        app.Window.Do("reopen");
        Assert.Contains(third, app.Work.Tabs);
        Assert.Same(third, app.Window.Page!.Note);
    });

    [Fact]
    public void Each_binder_brings_back_its_own_tabs() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var home = app.Work.Binder;
        app.Window.Do("new"); Type(app.Window, "home 1");
        app.Window.Do("new"); Type(app.Window, "home 2");
        app.Window.Show(app.Work.Tabs.First(n => n.Text == "home 1"));
        var before = app.Work.Tabs.ToList();
        var work = app.Work.NewBinder("Work", null);
        app.Window.SwitchTo(work);
        Ui.Pump();
        Assert.Equal("Work", Named<TextBlock>(app.Window, "BinderName").Text);
        Assert.DoesNotContain(app.Work.Tabs, before.Contains);
        app.Window.Do("new"); Type(app.Window, "work 1");
        app.Window.SwitchTo(home);
        Ui.Pump();
        Assert.Equal(before, app.Work.Tabs);
        Assert.Equal("home 1", app.Window.Page!.Note.Text);
        app.Window.SwitchTo(work);
        Assert.Equal("work 1", app.Window.Page!.Note.Text);

        // And after a restart
        app.Window.SaveEverything();
        using var again = new NoteStore(CopyOf(app));
        var later = new Workspace(again);
        Assert.Equal("Work", later.Binder.Name);
        Assert.Contains(later.Tabs, n => n.Text == "work 1");
        later.Switch(later.Binders.First(p => p.Id == home.Id));
        Assert.Equal(before.Select(n => n.Id), later.Tabs.Select(n => n.Id));
    });

    [Fact]
    public void Archive_and_recycle_bin() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("new"); Type(app.Window, "keep me");
        var n = app.Window.Page!.Note;
        app.Work.Archive([n]);
        Assert.DoesNotContain(n, app.Work.Tabs);
        app.Window.ShowPlace(NotePlace.Archive);
        Ui.Pump();
        Assert.Equal(n, Assert.Single(Named<ListBox>(app.Window, "NoteList").Items.OfType<NoteRow>()).Note);
        app.Window.Show(n);
        Ui.Pump();
        Assert.True(app.Window.Page!.Editor.IsReadOnly);
        Assert.Equal(Visibility.Visible, Named<FrameworkElement>(app.Window, "Banner").Visibility);
        app.Window.Do("restoreshown");
        Ui.Pump();
        Assert.False(app.Window.Page!.Editor.IsReadOnly);
        Assert.Contains(n, app.Work.Tabs);

        app.Work.ToBin([n]);
        Assert.Equal(NotePlace.Bin, n.Place);
        app.Window.ShowPlace(NotePlace.Bin);
        app.Window.Show(n);
        app.Window.Do("restoreshown");
        Assert.Equal("keep me", app.Work.Read(n) is var d ? PlainText.Write(d) : "");
        app.Work.ToBin([n]);
        app.Work.DeleteForGood([n]);
        Assert.Null(app.Work.Find(n.Id));
    });

    [Fact]
    public void Files_go_where_the_answer_says() => Ui.Run(() =>
    {
        using var app = new TestApp();
        string bat = "@echo off\r\nrem # not a heading\r\n  echo %PATH%\r\n", txt = "one\r\n\r\n- two\r\n";
        File.WriteAllText(app.Temp["setup.bat"], bat);
        File.WriteAllText(app.Temp["plain.txt"], txt);
        var files = new[] { app.Temp["setup.bat"], app.Temp["plain.txt"] };
        app.Window.Do("new"); Type(app.Window, "start");
        var here = app.Window.Page!.Note;
        int asked = 0, tabs = app.Work.Tabs.Count;

        app.Window.AskWhere = (all, title) => { asked++; Assert.Equal(2, all.Count); Assert.Equal("start", title); return BringIn.Cancel; };
        app.Window.BringInFiles(files);
        Assert.Equal((1, tabs), (asked, app.Work.Tabs.Count));

        app.Window.AskWhere = (_, _) => BringIn.OwnTab;
        app.Window.BringInFiles(files);
        Ui.Pump();
        Assert.Equal(tabs + 2, app.Work.Tabs.Count);
        Assert.Equal(["setup.bat", "plain"], app.Work.Tabs.TakeLast(2).Select(n => n.Title));
        Assert.Equal(bat.Replace("\r\n", "\n"), app.Work.Tabs[^2].Text);
        Assert.Equal(txt.Replace("\r\n", "\n"), app.Work.Tabs[^1].Text);

        app.Window.Show(here);
        app.Window.Page!.Editor.CaretPosition = app.Window.Page.Editor.Document.ContentEnd;
        app.Window.AskWhere = (_, _) => BringIn.ThisTab;
        app.Window.BringInFiles([files[0]]);
        Ui.Pump();
        Assert.Equal(tabs + 2, app.Work.Tabs.Count);
        Assert.Equal("start" + bat.Replace("\r\n", "\n"), here.Text);
        app.Window.Page.Editor.Undo();
        Ui.Pump();
        Assert.Equal("start", here.Text);
        Assert.Equal(bat, File.ReadAllText(files[0])); // the file itself stays as it was

        // A picture needs no question
        File.WriteAllBytes(app.Temp["dot.png"], FakeImages.Dot);
        app.Window.AskWhere = (_, _) => throw new InvalidOperationException();
        app.Window.BringInFiles([app.Temp["dot.png"]]);
        Assert.Equal(SpaceKind.Picture, Assert.Single(Assert.Single(app.Window.Page.Editor.Read().Blocks.OfType<SpaceBlock>()).Space.Items).Kind);
    });

    [Fact]
    public void Find_and_replace() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("new"); Type(app.Window, "red apple\nRed car\nbored");
        app.Window.Do("replace");
        var box = Named<TextBox>(app.Window, "FindBox");
        var count = Named<TextBlock>(app.Window, "FindCount");
        box.Text = "red";
        Assert.EndsWith("of 3", count.Text);
        Named<System.Windows.Controls.Primitives.ToggleButton>(app.Window, "FindWord").IsChecked = true;
        box.Text = "re"; box.Text = "red";
        Assert.EndsWith("of 2", count.Text);
        Named<TextBox>(app.Window, "ReplaceBox").Text = "blue";
        app.Window.Do("replaceall");
        Ui.Pump();
        Assert.Equal("blue apple\nblue car\nbored", app.Window.Page!.Note.Text);
        app.Window.Page.Editor.Undo();
        Ui.Pump();
        Assert.Equal("red apple\nRed car\nbored", app.Window.Page.Note.Text);
        app.Window.Do("findclose");
    });

    [Fact]
    public void Search_goes_through_every_note() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("new"); Type(app.Window, "Groceries\nmilk and bread");
        app.Window.Do("new"); Type(app.Window, "Prompts\nask for milk ideas");
        app.Window.Do("new"); Type(app.Window, "Other");
        Named<TextBox>(app.Window, "SearchBox").Text = "milk";
        Ui.Pump();
        Assert.Equal(["Groceries", "Prompts"], Named<ListBox>(app.Window, "NoteList").Items.OfType<NoteRow>().Select(r => r.Note.Title).Order());
        Named<TextBox>(app.Window, "SearchBox").Text = "milk bread";
        Ui.Pump();
        Assert.Equal("Groceries", Assert.Single(Named<ListBox>(app.Window, "NoteList").Items.OfType<NoteRow>()).Note.Title);
    });

    [Fact]
    public void Every_command_that_needs_no_answer_works() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("new"); Type(app.Window, "some words here");
        foreach (var command in new[] { "bold", "italic", "underline", "strike", "super", "sub", "codetext", "kind1", "kind2", "kind3", "kind4", "kind5", "kind0", "bullets", "indent", "outdent", "numbers", "checks", "left", "center", "right", "justify",
            "clear", "rule", "datetime", "date", "wrap", "wrap", "linenumbers", "linenumbers", "linedots", "linedots", "headings", "headings", "beside", "beside", "pages", "pages", "mark", "nextmark", "mark", "newnote", "spell", "spell", "list", "list", "toolbar", "toolbar", "ontop", "ontop", "tabs", "tabs", "binders1", "binders2", "binders3", "binders0", "theme1", "theme2", "theme3", "theme4", "theme5", "theme6", "theme7", "theme8", "theme9", "theme0", "zoomin", "zoomout", "zoom0", "find", "findnext", "findprevious", "findclose", "search", "postit", "sticker", "sticker", "deskfront", "unlock", "bold" })
        {
            app.Window.Page!.Editor.SelectAll();
            app.Window.Do(command);
            Ui.Pump();
        }
        Theme.Use(AppTheme.Light);
        // Everything in the menus is a command
        app.Window.Do("new");
        foreach (var note in app.Work.Tabs.ToList()) app.Window.Show(note);
    });

    [Fact]
    public void A_backup_can_be_brought_back() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("new"); Type(app.Window, "important");
        var id = app.Window.Page!.Note.Id;
        app.Window.SaveEverything();
        var made = Backup.Make(AppPaths.Database, app.Temp["backups"], true, DateTime.Now);
        app.Window.Page.Editor.SelectAll(); app.Window.Page.Editor.Selection.Text = "ruined"; Ui.Pump();
        using (var inside = Backup.Look(Path.Combine(app.Temp["backups"], Path.GetFileName(made.File!)), app.Work.Notes.Select(n => n.Id).ToHashSet())) app.Window.RestoreFrom(inside, true);
        Ui.Pump();
        Assert.Equal("important", app.Work.Find(id)!.Text);
    });

    private static object? Call(object on, string method, params object?[] arguments) =>
        on.GetType().GetMethods(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance).First(m => m.Name == method && m.GetParameters().Length == arguments.Length).Invoke(on, arguments);

    [Fact]
    public void Files_dropped_on_the_window_come_in() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("new"); Type(app.Window, "start");
        File.WriteAllText(app.Temp["run.cmd"], "@echo off\r\npause");
        var asked = new List<string>();
        app.Window.AskWhere = (files, _) => { asked.AddRange(files); return BringIn.OwnTab; };
        var data = new DataObject(DataFormats.FileDrop, new[] { app.Temp["run.cmd"] });
        var drop = (DragEventArgs)Activator.CreateInstance(typeof(DragEventArgs), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null,
            [data, DragDropKeyStates.None, DragDropEffects.Copy, app.Window.Page!.Editor, new Point(60, 30)], null)!;
        drop.RoutedEvent = DragDrop.PreviewDropEvent;
        app.Window.Page.Editor.RaiseEvent(drop);
        Assert.True(drop.Handled);
        Assert.Empty(asked); // the program they come from doesn't wait for the answer
        Ui.Pump();
        Assert.Equal([app.Temp["run.cmd"]], asked);
        Assert.Equal("run.cmd", app.Window.Page.Note.Title);
        Assert.Equal("@echo off\npause", app.Window.Page.Note.Text);
    });

    [Fact]
    public void A_click_on_a_box_ticks_it() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Show(app.Work.NewNote(MarkdownParser.Parse("- [ ] milk\n- [x] bread")));
        foreach (var zoom in new[] { "zoom0", "zoomin" })
        {
            app.Window.Do(zoom); Ui.Pump();
            var e = app.Window.Page!.Editor;
            var first = e.AllParagraphs().First();
            var r = first.ContentStart.GetInsertionPosition(System.Windows.Documents.LogicalDirection.Forward).GetCharacterRect(System.Windows.Documents.LogicalDirection.Forward);
            var box = Call(e, "BoxAt", new Point(r.X + 6, r.Y + r.Height / 2));
            Assert.NotNull(box);
            Assert.Null(Call(e, "BoxAt", new Point(r.X + 60, r.Y + r.Height / 2)));
            Call(e, "Tick", box);
            Ui.Pump();
        }
        Assert.Equal("☐ milk\n☑ bread", app.Window.Page!.Note.Text); // ticked, and back
    });

    [Fact]
    public void Menus_have_what_is_needed() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("new"); Type(app.Window, "a note with a mistaek in it");
        var e = app.Window.Page!.Editor;
        // The spell checker leaves out the word the caret is in, so it has to be done before the caret goes there
        var inWord = e.Document.ContentStart.GetPositionAtOffset(20);
        for (int i = 0; i < 200 && e.GetSpellingError(inWord) == null; i++) { Thread.Sleep(20); Ui.Pump(); }
        Assert.NotNull(e.GetSpellingError(inWord));
        e.CaretPosition = inWord;
        var opening = (ContextMenuEventArgs)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(ContextMenuEventArgs));
        foreach (var f in typeof(ContextMenuEventArgs).GetFields(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Where(f => f.FieldType == typeof(double))) f.SetValue(opening, -1.0); // by keyboard
        Call(app.Window, "EditorMenuOpening", e, opening);
        var headers = e.ContextMenu!.Items.OfType<MenuItem>().Select(i => i.Header?.ToString()).ToList();
        Assert.Contains("mistake", headers);
        Assert.Contains(headers, h => h!.Contains("Paste"));

        static string Registered() => string.Join("|", Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Spelling\Dictionaries")?.GetValue("_Global_") as string[] ?? []);
        var before = Registered();
        bool Wrong(System.Windows.Documents.TextPointer at)
        {
            for (int i = 0; i < 15; i++) { Thread.Sleep(20); Ui.Pump(); }
            return app.Window.Page!.Editor.GetSpellingError(at) != null;
        }
        app.Work.Words.Add("mistaek");
        Assert.False(Wrong(inWord));
        // Also in another note, and after the spell check was off
        app.Window.Do("new"); Type(app.Window, "one more mistaek and a tpyo here");
        var second = app.Window.Page!.Editor;
        Assert.False(Wrong(second.Document.ContentStart.GetPositionAtOffset(14)));
        Assert.True(Wrong(second.Document.ContentStart.GetPositionAtOffset(27)));
        app.Window.Do("spell"); app.Window.Do("spell");
        Assert.True(Wrong(second.Document.ContentStart.GetPositionAtOffset(27)));
        Assert.False(Wrong(second.Document.ContentStart.GetPositionAtOffset(14)));
        app.Work.Settings.Font = "Georgia";
        app.Work.DressAll(); Ui.Pump();
        Assert.True(Wrong(second.Document.ContentStart.GetPositionAtOffset(27)));
        Assert.False(Wrong(second.Document.ContentStart.GetPositionAtOffset(14)));
        app.Work.Words.Remove("mistaek");
        Assert.True(Wrong(second.Document.ContentStart.GetPositionAtOffset(14)));
        Assert.Equal(before, Registered()); // the words stay in this app: other programs' spell check doesn't get them
    });

    // Presses and releases the mouse in the middle of something, on whatever the window finds under that point
    private static void Click(UIElement on, System.Windows.Input.MouseButton button = System.Windows.Input.MouseButton.Left)
    {
        var window = Window.GetWindow(on)!;
        var under = (UIElement)window.InputHitTest(on.TranslatePoint(new Point(on.RenderSize.Width / 2, on.RenderSize.Height / 2), window));
        foreach (var e in new[] { UIElement.PreviewMouseDownEvent, UIElement.MouseDownEvent, UIElement.PreviewMouseUpEvent, UIElement.MouseUpEvent })
            under.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, button) { RoutedEvent = e });
        Ui.Pump();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr w, IntPtr l);

    // Tells the window it is the active one, without taking the keyboard from what the user does meanwhile
    private static void Activate(MainWindow w)
    {
        SendMessage(new System.Windows.Interop.WindowInteropHelper(w).Handle, 6, 1, 0);
        Assert.True(w.IsActive);
    }

    private static UIElement TabOf(MainWindow w, Note n) => All<TextBlock>((DependencyObject)Named<ListBox>(w, "TabList").ItemContainerGenerator.ContainerFromItem(n)).First(t => t.Text == n.Title);

    [Fact]
    public void A_click_on_a_tab_shows_its_note() => Ui.Run(() =>
    {
        using var app = new TestApp();
        foreach (var name in new[] { "one", "two", "three", "four", "five", "six" }) { app.Window.Do("new"); Type(app.Window, name); }
        Activate(app.Window);
        foreach (var name in new[] { "two", "six", "one", "five", "one" })
        {
            var n = app.Work.Tabs.First(t => t.Text == name);
            Click(TabOf(app.Window, n));
            Assert.Same(n, app.Window.Page!.Note);
            Assert.Equal(name, PlainText.Write(app.Window.Page.Editor.Read()));
            Assert.Same(app.Window.Page.Editor, app.Window.Side.Host.Content);
            Assert.Same(n, Named<ListBox>(app.Window, "TabList").SelectedItem);
            // and what is typed goes into it
            // (asked of the window, since another program may have the keyboard while the test runs)
            Assert.Same(app.Window.Page.Editor, System.Windows.Input.FocusManager.GetFocusedElement(app.Window));
        }

        // From a note in the archive back to the tab that was open before
        var gone = app.Work.Tabs.First(t => t.Text == "three");
        app.Work.Archive([gone]);
        app.Window.Show(gone); Ui.Pump();
        Click(TabOf(app.Window, app.Work.Tabs.First(t => t.Text == "one")));
        Assert.Equal("one", app.Window.Page!.Note.Text);

        // The middle button closes, and leaves the shown note alone
        Click(TabOf(app.Window, app.Work.Tabs.First(t => t.Text == "two")), System.Windows.Input.MouseButton.Middle);
        Assert.DoesNotContain(app.Work.Tabs, t => t.Text == "two");
        Assert.Equal("one", app.Window.Page.Note.Text);
    });

    [Fact]
    public void A_click_on_a_note_in_the_list_shows_it() => Ui.Run(() =>
    {
        using var app = new TestApp();
        foreach (var name in new[] { "one", "two", "three" }) { app.Window.Do("new"); Type(app.Window, name); }
        app.Work.CloseTab(app.Work.Tabs.First(t => t.Text == "two"));
        Ui.Pump();
        var list = Named<ListBox>(app.Window, "NoteList");
        foreach (var name in new[] { "one", "two", "three" })
        {
            var row = list.Items.OfType<NoteRow>().First(r => r.Note.Text == name);
            Click(All<TextBlock>((DependencyObject)list.ItemContainerGenerator.ContainerFromItem(row)).First());
            Assert.Equal(name, app.Window.Page!.Note.Text);
            Assert.Contains(app.Work.Tabs, t => t.Text == name);
        }
    });

    // Presses a button as a click does, once the mouse would find it in its middle
    private static void Press(MainWindow w, string name)
    {
        var b = Named<System.Windows.Controls.Primitives.ButtonBase>(w, name);
        var under = w.InputHitTest(b.TranslatePoint(new Point(b.RenderSize.Width / 2, b.RenderSize.Height / 2), w)) as DependencyObject;
        while (under != null && under != b) under = System.Windows.Media.VisualTreeHelper.GetParent(under);
        Assert.Same(b, under);
        b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, b));
        Ui.Pump();
    }

    [Fact]
    public void A_note_takes_one_line_in_the_list() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("new"); Type(app.Window, "short");
        var small = app.Window.Page!.Note;
        app.Window.Do("new"); Type(app.Window, string.Join(" ", Enumerable.Repeat("a long title", 12)) + "\nand a second line\nand a third");
        var big = app.Window.Page!.Note;
        app.Window.ShowPlace(NotePlace.Notes); Ui.Pump();
        var list = Named<ListBox>(app.Window, "NoteList");
        double Height(Note n) => ((ListBoxItem)list.ItemContainerGenerator.ContainerFromItem(list.Items.OfType<NoteRow>().First(r => r.Note == n))).ActualHeight;
        Assert.Equal(Height(small), Height(big));
        Assert.InRange(Height(big), 20, 36);
        // A search shows where the words are
        Named<TextBox>(app.Window, "SearchBox").Text = "third"; Ui.Pump();
        Assert.True(Height(big) > 40);
    });

    [Fact]
    public void Tabs_stand_aside_when_the_tab_bar_is_hidden() => Ui.Run(() =>
    {
        using var app = new TestApp();
        foreach (var name in new[] { "one", "two" }) { app.Window.Do("new"); Type(app.Window, name); }
        var bar = Named<Border>(app.Window, "TabBar");
        double before = app.Window.Page!.Editor.ActualHeight;
        Assert.Equal("tabs", MainWindow.Command(System.Windows.Input.Key.F9, System.Windows.Input.ModifierKeys.Shift));
        app.Window.Do("tabs"); Ui.Pump();
        Assert.False(bar.IsVisible);
        Assert.False(Named<MenuItem>(app.Window, "TabsItem").IsChecked);
        Assert.True(app.Window.Page.Editor.ActualHeight > before + 30);
        Assert.False(AppSettings.Parse(app.Work.Settings.ToJson()).ShowTabs);
        // Notes still open from the list, and new ones are made
        app.Window.ShowPlace(NotePlace.Notes); Ui.Pump();
        var list = Named<ListBox>(app.Window, "NoteList");
        var one = app.Work.Notes.First(n => n.Title == "one");
        Click((UIElement)list.ItemContainerGenerator.ContainerFromItem(list.Items.OfType<NoteRow>().First(r => r.Note == one)));
        Assert.Same(one, app.Window.Page!.Note);
        app.Window.Do("new"); Type(app.Window, "three");
        var three = app.Window.Page!.Note;
        app.Window.Do("tabs"); Ui.Pump();
        Assert.True(bar.IsVisible);
        Assert.Same(three, Named<ListBox>(app.Window, "TabList").SelectedItem);
    });

    [Fact]
    public void The_themes_of_old_letters_can_be_read_and_leave_nothing_behind() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("new"); Type(app.Window, "ink");
        System.Windows.Media.Color Of(string key) => app.Window.FindResource(key) switch
        {
            System.Windows.Media.SolidColorBrush b => b.Color,
            System.Windows.Media.GradientBrush g => g.GradientStops.Last().Color, // the darkest part of the paper
            var other => throw new InvalidOperationException($"{key}: {other}"),
        };
        static double Light(System.Windows.Media.Color c)
        {
            static double One(byte v) => v / 255.0 is <= 0.04045 and var low ? low / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
            return 0.2126 * One(c.R) + 0.7152 * One(c.G) + 0.0722 * One(c.B);
        }
        double Contrast(string a, string b) { double x = Light(Of(a)), y = Light(Of(b)); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }
        string[] keys = ["ButtonForeground", "ContextMenuBackground", "AccentButtonBackground", "TextControlBorderBrush", "ScrollBarThumbFill"];
        var before = keys.Select(k => app.Window.FindResource(k).ToString()).ToList();
        int dictionaries = Application.Current.Resources.MergedDictionaries.Count;

        foreach (var theme in new[] { AppTheme.Letters, AppTheme.Parchment, AppTheme.AgedParchment, AppTheme.Papyrus, AppTheme.Candlelight, AppTheme.Wax, AppTheme.Quill })
        {
            app.Window.Do("theme" + (int)theme); Ui.Pump();
            Assert.Equal(theme, app.Work.Settings.Theme);
            Assert.Equal(theme != AppTheme.Letters, Light(Of("App.Back")) > 0.6); // the others are light
            Assert.Equal(dictionaries + 1, Application.Current.Resources.MergedDictionaries.Count);
            foreach (var (text, back) in new[] { ("App.Text", "App.Back"), ("App.Text", "App.Strip"), ("App.Text", "App.Tab"), ("App.Text", "App.TabNow"), ("App.Dim", "App.Back"), ("App.Dim", "App.Strip"), ("App.TabOnText", "App.TabOn"), ("App.OnAccent", "App.Accent"), ("App.Accent", "App.Back"),
                ("Note.Text", "App.Paper"), ("Note.Dim", "App.Paper"), ("Note.QuoteText", "App.Paper"), ("Note.Link", "App.Paper"), ("App.Good", "App.Back"), ("App.Bad", "App.Back"), ("AccentButtonForeground", "AccentButtonBackground") })
                Assert.True(Contrast(text, back) >= 4.5, $"{theme}: {text} on {back}: {Contrast(text, back):0.0}");
            // The color of the ink belongs to the theme and not to the note
            Assert.True(NoteColor.IsThemeInk(Of("Note.Text")));
            app.Window.Page!.Editor.SelectAll(); app.Window.Page.Editor.SetInk(null); app.Window.SaveEverything();
            Assert.DoesNotContain("#", app.Store.LoadDoc(app.Window.Page.Note.Id));
        }

        // Each is a step darker than the one before
        var steps = new[] { AppTheme.Parchment, AppTheme.AgedParchment, AppTheme.Papyrus }.Select(t => { app.Window.Do("theme" + (int)t); return (Light(Of("App.Back")), Light(Of("App.Strip")), Light(Of("App.Paper"))); }).ToList();
        Assert.True(steps[0].Item1 > steps[1].Item1 && steps[1].Item1 > steps[2].Item1 && steps[0].Item2 > steps[1].Item2 && steps[1].Item2 > steps[2].Item2 && steps[0].Item3 > steps[1].Item3 && steps[1].Item3 > steps[2].Item3);
        // The menu and the settings name them in the order they are numbered
        Assert.Equal(Enum.GetValues<AppTheme>().Select(t => "theme" + (int)t), Named<MenuItem>(app.Window, "ThemeMenu").Items.OfType<MenuItem>().Select(m => (string)m.Tag));

        app.Window.Do("theme1"); Ui.Pump();
        Assert.Equal(before, keys.Select(k => app.Window.FindResource(k).ToString()));
        Assert.Equal(dictionaries, Application.Current.Resources.MergedDictionaries.Count);
        Assert.Null(app.Window.TryFindResource("Note.Bar"));
    });

    // What opens from a button drawn in the icon font takes its font over, and then shows squares for letters
    [Fact]
    public void Words_in_what_opens_from_a_button_are_words() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("new"); Type(app.Window, "text");
        var icons = ((System.Windows.Media.FontFamily)app.Window.FindResource("Icons")).Source;
        static IEnumerable<TextBlock> Texts(DependencyObject d)
        {
            if (d is TextBlock t) yield return t;
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(d); i++) foreach (var x in Texts(System.Windows.Media.VisualTreeHelper.GetChild(d, i))) yield return x;
        }
        void Check(DependencyObject box, string what)
        {
            var words = Texts(box).Where(t => t.Text.Any(c => c < 0x3000 && char.IsLetterOrDigit(c))).ToList();
            Assert.True(words.Count > 0, what + " shows no words");
            foreach (var t in words) Assert.True(t.FontFamily.Source != icons && t.FontFamily.Source == app.Window.FontFamily.Source, $"{what}: \"{t.Text}\" is in {t.FontFamily.Source}");
        }
        foreach (var (button, popup) in new[] { ("RowsButton", "_rowsPopup"), ("BinderButton", "_binderPopup"), ("InkButton", "_inkPopup"), ("HighlightButton", "_highlightPopup") })
        {
            Press(app.Window, button);
            var p = (System.Windows.Controls.Primitives.Popup)typeof(MainWindow).GetField(popup, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(app.Window)!;
            p.IsOpen = true; Ui.Pump();
            if (popup == "_highlightPopup") Assert.All(Texts(p.Child).Where(t => t.Text.Any(char.IsAsciiLetterOrDigit)), t => Assert.NotEqual(icons, t.FontFamily.Source)); else Check(p.Child, button);
            p.IsOpen = false; Ui.Pump();
        }
        var tip = new ToolTip { Content = "New note", PlacementTarget = Named<Button>(app.Window, "SearchClear"), IsOpen = true }; Ui.Pump();
        Assert.All(Texts(tip), t => Assert.NotEqual(icons, t.FontFamily.Source));
        tip.IsOpen = false;
    });

    [Fact]
    public void A_click_on_the_bin_of_a_note_asks_and_deletes_it_and_closing_its_tab_does_not() => Ui.Run(() =>
    {
        using var app = new TestApp();
        foreach (var name in new[] { "one", "two", "three" }) { app.Window.Do("new"); Type(app.Window, name); }
        app.Window.ShowPlace(NotePlace.Notes); Ui.Pump();
        var list = Named<ListBox>(app.Window, "NoteList");
        ListBoxItem Row(string title) => (ListBoxItem)list.ItemContainerGenerator.ContainerFromItem(list.Items.OfType<NoteRow>().First(r => r.Note.Title == title));
        static Button? Bin(DependencyObject d)
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(d); i++)
                if (System.Windows.Media.VisualTreeHelper.GetChild(d, i) is var c && (c is Button { Tag: "binrow" } b ? b : Bin(c)) is { } found) return found;
            return null;
        }
        List<string> InBin() => app.Work.Notes.Where(n => n.Place == NotePlace.Bin).Select(n => n.Title).Order().ToList();
        var shown = app.Window.Page!.Note;
        Assert.Equal("three", shown.Title);

        app.Work.CloseTab(app.Work.Notes.First(n => n.Title == "one")); Ui.Pump();
        Assert.Empty(InBin());
        Assert.NotNull(Row("one"));

        Ui.Wait(700); // the list is made anew a moment after typing
        double height = Row("one").ActualHeight;
        var bin = Bin(Row("one"))!;
        Assert.False(bin.IsVisible); // until the mouse is on the note
        bin.Visibility = Visibility.Visible; Ui.Pump();
        Assert.Equal(height, Row("one").ActualHeight);
        Click(bin); // on the button, so the note isn't opened
        Assert.Same(shown, app.Window.Page!.Note);
        // It asks first, and a no leaves the note where it is
        var asked = new List<string>();
        bool answer = false;
        app.Window.Sure = (_, text, _) => { asked.Add(text); return answer; };
        void Press(Button b) { b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, b)); Ui.Pump(); }
        void PressDelete() { list.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(list)!, 0, System.Windows.Input.Key.Delete) { RoutedEvent = UIElement.PreviewKeyDownEvent }); Ui.Pump(); }
        Press(bin);
        list.SelectedItem = list.Items.OfType<NoteRow>().First(r => r.Note.Title == "two");
        PressDelete();
        app.Window.Do("bin"); Ui.Pump();
        Assert.Collection(asked, t => Assert.Contains("\"one\"", t), t => Assert.Contains("\"two\"", t), t => Assert.Contains("\"three\"", t));
        Assert.All(asked, t => Assert.StartsWith("Are you sure you want to delete", t));
        Assert.Empty(InBin());
        Assert.Equal(3, app.Work.Notes.Count(n => n.Title is "one" or "two" or "three"));
        answer = true;
        Press(Bin(Row("one"))!);
        Assert.Equal(["one"], InBin());
        Assert.Same(shown, app.Window.Page!.Note);
        Assert.Equal("1", Named<TextBlock>(app.Window, "BinCount").Text);

        // The note that is shown, from the menu
        app.Window.Do("bin"); Ui.Pump();
        Assert.Equal(["one", "three"], InBin());
        Assert.Equal("two", app.Window.Page!.Note.Title);
        app.Window.ShowPlace(NotePlace.Bin); Ui.Pump();
        Assert.Equal(["one", "three"], list.Items.OfType<NoteRow>().Select(r => r.Note.Title).Order());
        Assert.All(list.Items.OfType<NoteRow>(), r => Assert.False(r.CanBin));
        // With the key, several at once; an empty note says that it isn't kept
        app.Window.ShowPlace(NotePlace.Notes); app.Window.Do("new"); Ui.Pump();
        asked.Clear();
        app.Window.Do("bin"); Ui.Pump();
        Assert.Contains("empty", Assert.Single(asked));
        Assert.Equal(["one", "three"], InBin());
        list.SelectAll(); int all = list.SelectedItems.OfType<NoteRow>().Count();
        Assert.True(all > 1);
        PressDelete();
        Assert.Contains($"these {all} notes", asked[^1]);
        Assert.Equal(2 + all, InBin().Count);
    });
}
