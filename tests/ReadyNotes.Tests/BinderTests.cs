using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Services;
using ReadyNotes.Views;
using static ReadyNotes.Tests.FolderTests;

namespace ReadyNotes.Tests;

// Binders (called profiles before 1.6): all of them in the list, in the order they are given
public class BinderTests
{
    private static T Named<T>(TestApp app, string name) where T : class => (T)app.Window.FindName(name);
    private static ListBox ListOf(TestApp app) => Named<ListBox>(app, "NoteList");

    // The entire list as one line: Main{a, [Work: b]} *Other{c} Closed-. The star is at the one whose tabs are shown.
    private static string All(TestApp app, bool pump = true)
    {
        if (pump) Ui.Pump();
        var (parts, rows) = (new List<string>(), ListOf(app).Items.Cast<ListRow>().ToList());
        for (int i = 0; i < rows.Count;)
        {
            var b = (BinderRow)rows[i];
            var inside = rows.Skip(i + 1).TakeWhile(r => r is not BinderRow).ToList();
            i += inside.Count + 1;
            parts.Add((b.Shown ? "*" : "") + b.Binder.Name + (b.Arrow == "\uE76C" ? "-" : "{" + Line(inside) + "}"));
        }
        return string.Join(" ", parts);
    }

    private static Note Add(TestApp app, Binder b, string name) => app.Work.NewNote(NoteDoc.FromText("text of " + name), name, binder: b);

    private static void Press(TestApp app, string name) { Named<ButtonBase>(app, name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Ui.Pump(); }

    private static void Key(TestApp app, string row, Key key)
    {
        var list = ListOf(app);
        list.SelectedItems.Clear();
        list.SelectedItem = list.Items.Cast<ListRow>().First(r => NameOf(r) == row);
        list.UpdateLayout(); Keyboard.Focus((ListBoxItem)list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem));
        list.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(list)!, 0, key) { RoutedEvent = UIElement.PreviewKeyDownEvent });
        Ui.Pump();
    }

    [Fact]
    public void A_new_binder_stands_in_the_list_with_the_others() => Ui.Run(() =>
    {
        using var app = Empty();
        var n = Make(app, "a", "b");
        app.Window.Show(n[0]);
        Assert.Equal("*Main{a, b}", All(app));
        Assert.Equal("Binders", Named<TextBlock>(app, "ListTitle").Text);
        app.Window.AskBinder = b => { Assert.Null(b); return ("Recipes", Workspace.Colors[1]); };
        Press(app, "NewBinderButton");
        Assert.Equal("Main{a, b} *Recipes{New note}", All(app)); // it starts with a note to write in
        Assert.Equal(("Recipes", 1), (app.Work.Binder.Name, app.Work.Tabs.Count));
        Assert.Equal("Recipes", Named<TextBlock>(app, "BinderName").Text);
        // From the archive or a search it can be seen too; Cancel makes none
        Named<TextBox>(app, "SearchBox").Text = "text"; app.Window.ShowPlace(NotePlace.Archive);
        app.Window.AskBinder = _ => ("Trips", null);
        app.Window.Do("newbinder");
        Assert.Equal("Main{a, b} Recipes{New note} *Trips{New note}", All(app));
        app.Window.AskBinder = _ => (null, null);
        Press(app, "NewBinderButton");
        Assert.Equal(3, app.Work.Binders.Count);
        // New notes and folders go in the binder that is shown, also when it is closed
        Key(app, "Trips", System.Windows.Input.Key.Left);
        Assert.Equal("Main{a, b} Recipes{New note} *Trips-", All(app));
        Press(app, "NewNoteButton");
        Assert.Equal("Main{a, b} Recipes{New note} *Trips{New note, New note}", All(app));
        Key(app, "Trips", System.Windows.Input.Key.Left);
        Press(app, "FolderButton");
        Assert.Equal("Main{a, b} Recipes{New note} *Trips{[New folder:], New note, New note}", All(app));
        // Everything is there again after a restart
        app.Window.SaveEverything();
        using var again = new NoteStore(AppPaths.Database);
        var other = new Workspace(again);
        Assert.Equal(["Main", "Recipes", "Trips"], other.Binders.Select(b => b.Name)); Assert.Equal("Trips", other.Binder.Name);
    });

    [Fact]
    public void The_buttons_stand_right_below_the_search() => Ui.Run(() =>
    {
        using var app = Empty();
        Make(app, "a"); Ui.Pump(); Ui.Wait(100);
        Rect Of(string name) => Named<FrameworkElement>(app, name) is var e ? e.TransformToVisual(app.Window).TransformBounds(new Rect(e.RenderSize)) : default;
        void Check(params string[] names)
        {
            var (search, list, rects) = (Of("SearchBox"), Of("NoteList"), names.Select(Of).ToList());
            Assert.All(rects, r => { Assert.InRange(r.Top - search.Bottom, 0, 8); Assert.Equal(rects[0].Top, r.Top, 0.5); Assert.True(r.Bottom <= list.Top + 1); });
            Assert.InRange(search.Right - rects[^1].Right, -2, 6); // at the right side
            for (int i = 1; i < rects.Count; i++) Assert.InRange(rects[i].Left - rects[i - 1].Right, 0, 5);
            Assert.True(rects[0].Left > search.Left);
        }
        Check("ListAction", "NewNoteButton", "FolderButton", "NewBinderButton");
        Assert.True(Named<TextBlock>(app, "ListTitle").IsVisible);
        Named<ColumnDefinition>(app, "ListColumn").Width = new GridLength(180); Ui.Pump();
        Check("ListAction", "NewNoteButton", "FolderButton", "NewBinderButton");
        Assert.False(Named<TextBlock>(app, "ListTitle").IsVisible);
        app.Window.ShowPlace(NotePlace.Archive); Ui.Pump();
        Check("NewNoteButton", "FolderButton", "NewBinderButton");
        Assert.True(Named<TextBlock>(app, "ListTitle").IsVisible);
    });

    [Fact]
    public void Binders_open_close_and_show_their_tabs() => Ui.Run(() =>
    {
        using var app = Empty();
        var n = Make(app, "a", "b");
        var (main, work) = (app.Work.Binder, app.Work.NewBinder("Work", null));
        var c = Add(app, work, "c"); var d = Add(app, work, "d");
        app.Window.Show(n[0]); app.Window.UpdateLayout();
        using var mouse = new TestMouse(app.Window);
        void Click(string name, double x = 60) { app.Window.UpdateLayout(); var p = Spot(app, name, 0.5); mouse.Move(x, p.Y); mouse.Down(); mouse.Up(); }

        // The name of the one that is shown closes and opens it, and that is remembered
        Click("Main"); Assert.Equal("*Main- Work{d, c}", All(app));
        Assert.Equal(main, Assert.IsType<BinderRow>(ListOf(app).SelectedItem).Binder); // it stands for its note
        Assert.Contains(main.Id, AppSettings.Parse(app.Work.Settings.ToJson()).Folded);
        Click("Main"); Assert.Equal("*Main{a, b} Work{d, c}", All(app));
        // The arrow does it for any, and only that
        Click("Work", 16); Assert.Equal("*Main{a, b} Work-", All(app));
        Assert.Same(n[0], app.Window.Page!.Note);
        // The name of another one goes there
        Click("Work"); Assert.Equal("Main{a, b} *Work{d, c}", All(app));
        Assert.Equal([c, d], app.Work.Tabs);
        Click("Main"); Assert.Equal("*Main{a, b} Work{d, c}", All(app));
        Assert.Same(n[0], app.Window.Page!.Note);
        // So does a click on one of its notes, and that note is shown
        Click("d"); Assert.Equal("Main{a, b} *Work{d, c}", All(app));
        Assert.Same(d, app.Window.Page!.Note);
        Assert.Equal(d, Assert.IsType<NoteRow>(ListOf(app).SelectedItem).Note);
        Assert.Equal("Work", Named<TextBlock>(app, "BinderName").Text);
        Assert.Equal([true, true, false, false], ListOf(app).Items.OfType<NoteRow>().OrderBy(r => r.Note.BinderId == main.Id).Select(r => r.Weight == FontWeights.SemiBold)); // those with a tab to be seen

        // With the keyboard: Enter, the arrows, and F2 for its name and color
        Key(app, "Main", System.Windows.Input.Key.Enter); Assert.Equal("*Main{a, b} Work{d, c}", All(app));
        Key(app, "Work", System.Windows.Input.Key.Left); Assert.Equal("*Main{a, b} Work-", All(app));
        Key(app, "Work", System.Windows.Input.Key.Left); Assert.Equal("*Main{a, b} Work-", All(app));
        Key(app, "Work", System.Windows.Input.Key.Right); Assert.Equal("*Main{a, b} Work{d, c}", All(app));
        app.Window.AskBinder = b => { Assert.Equal(work, b); return ("Job", "#E5484D"); };
        Key(app, "Work", System.Windows.Input.Key.F2); Assert.Equal("*Main{a, b} Job{d, c}", All(app));
        Assert.Equal("#E5484D", work.Color);
        Assert.Equal("Main", Named<TextBlock>(app, "BinderName").Text);

        // Removing an empty one asks first
        var (empty, answer, asked) = (app.Work.NewBinder("Empty", null), false, 0);
        app.Window.Sure = (_, text, _) => { asked++; Assert.Contains("\"Empty\"", text); return answer; };
        Key(app, "Empty", System.Windows.Input.Key.Delete); Assert.Equal((1, 3), (asked, app.Work.Binders.Count));
        answer = true;
        Key(app, "Empty", System.Windows.Input.Key.Delete); Assert.Equal("*Main{a, b} Job{d, c}", All(app));
    });

    [Fact]
    public void Searching_the_archive_and_the_bin_go_over_all_binders() => Ui.Run(() =>
    {
        using var app = Empty();
        var n = Make(app, "apple", "bread");
        var work = app.Work.NewBinder("Work", null); var quiet = app.Work.NewBinder("Quiet", null);
        var c = Add(app, work, "apple pie"); var d = Add(app, work, "dates");
        app.Window.Show(n[1]);
        app.Work.Settings.Folded.Add(work.Id);
        var (search, more) = (Named<TextBox>(app, "SearchBox"), Named<Button>(app, "ElsewhereButton"));
        search.Text = "apple"; // a closed binder doesn't hide what is found
        Assert.Equal("*Main{apple} Work{apple pie}", All(app));
        Assert.Equal("2 found", Named<TextBlock>(app, "ListTitle").Text);
        Assert.False(more.IsVisible);
        app.Work.Archive([c]);
        Assert.Equal("*Main{apple}", All(app));
        Assert.True(more.IsVisible); Assert.Equal("1 more in the archive...", more.Content);
        search.Text = "nothing like it"; Assert.Equal("", All(app)); Assert.True(Named<TextBlock>(app, "ListEmpty").IsVisible);
        search.Text = "";
        Assert.Equal("*Main{apple, bread} Work- Quiet{}", All(app));
        Assert.False(Named<TextBlock>(app, "ListEmpty").IsVisible);

        // Deleted from a binder that isn't shown, a note can be seen in the bin all the same
        app.Window.Sure = (_, _, _) => true;
        app.Work.Settings.Folded.Clear(); app.Work.SetColor([d], null); Ui.Pump();
        Key(app, "dates", System.Windows.Input.Key.Delete);
        app.Work.ToBin([n[0]]);
        app.Window.ShowPlace(NotePlace.Archive); Assert.Equal("Work{apple pie}", All(app));
        app.Window.ShowPlace(NotePlace.Bin); Assert.Equal("*Main{apple} Work{dates}", All(app));
        Assert.Equal(("1", "1", "2"), (Named<TextBlock>(app, "NotesCount").Text, Named<TextBlock>(app, "ArchiveCount").Text, Named<TextBlock>(app, "BinCount").Text));
        // Several from more than one binder: the question says so
        var question = "";
        app.Window.Sure = (_, text, _) => { question = text; return false; };
        ListOf(app).SelectAll(); ListOf(app).RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(ListOf(app))!, 0, System.Windows.Input.Key.Delete) { RoutedEvent = UIElement.PreviewKeyDownEvent });
        Assert.StartsWith("Delete these 2 notes from 2 binders for good?", question);
        // Shown and restored, it is in its own binder
        app.Window.Show(d); Assert.Equal("Main{apple} *Work{dates}", All(app));
        app.Window.Do("restoreshown"); app.Window.ShowPlace(NotePlace.Notes);
        Assert.Equal("Main{bread} *Work{dates} Quiet{}", All(app));
        Assert.Same(d, Assert.Single(app.Work.Tabs));
        // Emptying it says how much goes, from how many binders
        app.Work.ToBin([n[1]]); app.Work.ToBin([d]);
        app.Window.ShowPlace(NotePlace.Bin);
        var asked = "";
        app.Window.Sure = (_, text, _) => { asked = text; return false; };
        Press(app, "ListAction"); Assert.Contains("all 3 notes", asked); Assert.Contains("2 binders", asked); Assert.Equal("Main{bread, apple} *Work{dates}", All(app));
        app.Window.Sure = (_, _, _) => true;
        Press(app, "ListAction"); Assert.Equal("", All(app)); Assert.Equal([c], app.Work.Notes);
    });

    [Fact]
    public void Binders_and_what_is_in_them_are_moved() => Ui.Run(() =>
    {
        using var app = Empty();
        var w = app.Work;
        var n = Make(app, "a", "b");
        var (main, work, play) = (w.Binder, w.NewBinder("Work", null), w.NewBinder("Play", null));
        var c = Add(app, work, "c"); var d = Add(app, work, "d");
        app.Window.Show(n[0]);
        Assert.Equal("*Main{a, b} Work{d, c} Play{}", All(app));
        w.MoveBinder(play, -1); Assert.Equal("*Main{a, b} Play{} Work{d, c}", All(app));
        w.MoveBinder(play, -1); w.MoveBinder(play, -1); Assert.Equal("Play{} *Main{a, b} Work{d, c}", All(app));
        w.MoveBinder(work, 1); Assert.Equal("Play{} *Main{a, b} Work{d, c}", All(app));
        w.PlaceBinder(play, null); Assert.Equal("*Main{a, b} Work{d, c} Play{}", All(app));
        w.PlaceBinder(play, work); Assert.Equal("*Main{a, b} Play{} Work{d, c}", All(app));
        w.PlaceBinder(play, work); w.PlaceBinder(play, play); Assert.Equal("*Main{a, b} Play{} Work{d, c}", All(app));
        Assert.Equal(ListOrder.Newest, w.Settings.ListOrder); // that is about the notes
        app.Window.SaveEverything();
        using (var again = new NoteStore(AppPaths.Database)) Assert.Equal(["Main", "Play", "Work"], new Workspace(again).Binders.Select(b => b.Name));

        // A folder takes its notes along: those in the archive too, and its own order
        w.UseOrder(ListOrder.Own);
        Assert.Equal("*Main{a, b} Play{} Work{d, c}", All(app)); // every binder starts with the order it had
        var job = w.NewFolder("Job", [c, d], c); w.MoveBy(c, -1); w.Archive([d]);
        var e = Add(app, work, "e"); w.PutIn([e], job); w.MoveBy(e, 1);
        Assert.Equal("*Main{a, b} Play{} Work{[Job: c e]}", All(app));
        w.Arrange([job], null, n[1], main);
        Assert.Equal("*Main{a, [Job: c e], b} Play{} Work{}", All(app));
        Assert.Equal((main.Id, job), (d.BinderId, w.FolderOf(d)));
        Assert.Equal([n[0], n[1], c, e], w.Tabs); // d is in the archive
        // Where there is a folder of that name already, they go in there
        var other = w.NewFolder("job", [], null, play);
        w.PutIn([job], play);
        Assert.Equal("*Main{a, b} Play{[job: c e]} Work{}", All(app));
        Assert.Equal([other], w.FoldersIn(play)); Assert.Empty(w.FoldersIn(main)); Assert.Equal(other, w.FolderOf(d));
        // Into a folder of another binder, and out of it to a third
        w.PutIn([n[1]], other); Assert.Equal("*Main{a} Play{[job: b c e]} Work{}", All(app));
        w.PutIn([(object)n[1], e], work); Assert.Equal("*Main{a} Play{[job: c]} Work{e, b}", All(app));
        Assert.Equal([n[0]], w.Tabs);
        Assert.Equal([0, 1], w.In(work).Select(x => x.Tab!.Value).Order());
        // Removing a binder keeps its folders and their order
        w.RemoveBinder(play, work);
        Assert.Equal("*Main{a} Work{[job: c], e, b}", All(app));
        app.Window.SaveEverything();
        using (var again = new NoteStore(AppPaths.Database))
        {
            var later = new Workspace(again);
            Assert.Equal(["job", "e", "b"], later.Outline(later.Binders[1]).Select(o => o is NoteFolder f ? f.Name : ((Note)o).Title));
        }
        // A copy stays in the binder of its note
        app.Window.Show(w.Duplicate(e)); Assert.Equal(("e (copy)", work), (app.Window.Page!.Note.Title, w.Binder));
    });

    [Fact]
    public void Binders_can_be_dragged_up_and_down() => Ui.Run(() =>
    {
        using var app = Empty();
        var w = app.Work;
        var n = Make(app, "a", "b", "c");
        var (work, play) = (w.NewBinder("Work", null), w.NewBinder("Play", null));
        Add(app, work, "d"); Add(app, work, "e");
        app.Window.Show(n[0]); app.Window.UpdateLayout();
        using var mouse = new TestMouse(app.Window);
        Assert.Equal("*Main{a, b, c} Work{e, d} Play{}", All(app));
        Assert.Null(Carry(app, mouse, "Play", "Work", 0.2)); Assert.Equal("*Main{a, b, c} Play{} Work{e, d}", All(app));
        Carry(app, mouse, "Work", "Main", 0.2); Assert.Equal("Work{e, d} *Main{a, b, c} Play{}", All(app));
        Carry(app, mouse, "Work", "Play", 0.9); Assert.Equal("*Main{a, b, c} Play{} Work{e, d}", All(app));
        Carry(app, mouse, "Main", "e", 0.5); Assert.Equal("Play{} *Main{a, b, c} Work{e, d}", All(app)); // the upper half of a binder: above it
        Carry(app, mouse, "Main", "d", 0.9); Assert.Equal("Play{} Work{e, d} *Main{a, b, c}", All(app));
        Assert.Equal((ListOrder.Newest, n[0]), (w.Settings.ListOrder, app.Window.Page!.Note));
        // It turns pale with all that is in it, and Esc puts it back
        Carry(app, mouse, "Work", "c", 0.9, drop: false);
        Assert.Equal(["Work", "e", "d"], ListOf(app).Items.Cast<ListRow>().Where(r => r.Shade < 0.5).Select(NameOf));
        app.Window.EndDrag(false); mouse.Up();
        Assert.Equal("Play{} Work{e, d} *Main{a, b, c}", All(app));
        // Where it was
        Carry(app, mouse, "Work", "e", 0.4); Carry(app, mouse, "Work", "Main", 0.1); Carry(app, mouse, "Work", "Play", 0.9);
        Assert.Equal("Play{} Work{e, d} *Main{a, b, c}", All(app));

        // With the keyboard, where the focus stays on it
        var list = ListOf(app);
        list.SelectedItems.Clear(); list.SelectedItem = list.Items.Cast<ListRow>().First(r => NameOf(r) == "Main");
        w.MoveBy(w.Binder, -1); Assert.Equal("Play{} *Main{a, b, c} Work{e, d}", All(app));
    });

    [Fact]
    public void Notes_and_folders_can_be_dragged_to_another_binder() => Ui.Run(() =>
    {
        using var app = Empty();
        var w = app.Work;
        var n = Make(app, "a", "b", "c");
        var work = w.NewBinder("Work", null);
        var d = Add(app, work, "d"); var e = Add(app, work, "e");
        app.Window.Show(n[0]); app.Window.UpdateLayout();
        using var mouse = new TestMouse(app.Window);
        Assert.Equal("*Main{a, b, c} Work{e, d}", All(app));
        // Onto its name: the list stays sorted as it was
        Assert.Equal("Into the binder \"Work\"", Carry(app, mouse, "b", "Work", 0.5));
        Assert.Equal("*Main{a, c} Work{e, d, b}", All(app)); Assert.Equal(ListOrder.Newest, w.Settings.ListOrder);
        Assert.Equal([n[0], n[2]], w.Tabs); Assert.Same(n[0], app.Window.Page!.Note);
        // Between two of its notes; it is the one that is shown, so another tab is shown
        Assert.Equal("To the binder \"Work\"", Carry(app, mouse, "a", "d", 0.1));
        Assert.Equal("*Main{c} Work{e, a, d, b}", All(app)); Assert.Equal(ListOrder.Own, w.Settings.ListOrder);
        Assert.Same(n[2], app.Window.Page!.Note);
        // Within a binder that isn't shown
        Assert.Null(Carry(app, mouse, "b", "e", 0.1)); Assert.Equal("*Main{c} Work{b, e, a, d}", All(app));
        Assert.Null(Carry(app, mouse, "d", "Work", 0.6)); Assert.Equal("*Main{c} Work{d, b, e, a}", All(app));
        // Together with a note of another binder
        app.Window.AskName = (_, text, _) => { Assert.Contains("\"c\" and \"e\"", text); return "Both"; };
        Assert.Equal("New folder with \"c\"", Carry(app, mouse, "e", "c", 0.5));
        Assert.Equal("*Main{[Both: e c]} Work{d, b, a}", All(app));
        // A folder, with the note that is shown in it
        Assert.Same(n[2], app.Window.Page!.Note);
        Assert.Equal("To the binder \"Work\"", Carry(app, mouse, "Both", "b", 0.9));
        Assert.Equal("*Main{} Work{d, b, [Both: e c], a}", All(app));
        Assert.Empty(w.Tabs); Assert.Null(app.Window.Page);
        Assert.Equal("Into the binder \"Main\"", Carry(app, mouse, "a", "Main", 0.6));
        Assert.Equal("Into \"Both\"", Carry(app, mouse, "a", "Both", 0.6));
        Assert.Equal("*Main{} Work{d, b, [Both: e c a]}", All(app));
        Assert.Equal("Into the binder \"Work\"", Carry(app, mouse, "e", "Work", 0.5)); // out of the folder
        Assert.Equal("*Main{} Work{e, d, b, [Both: c a]}", All(app));

        // A closed binder opens when something stays above it, and takes what is let go on it or below it
        Key(app, "Main", System.Windows.Input.Key.Left);
        Carry(app, mouse, "d", "Main", 0.5, drop: false); TestMouse.Wait(1100);
        Assert.Equal((true, "Into the binder \"Main\""), (app.Window.IsDragging, app.Window.DropHint));
        Assert.Equal("*Main{} Work{e, d, b, [Both: c a]}", All(app, pump: false)); // Windows doesn't keep the button of a mouse that isn't there down for long
        mouse.Up(); Assert.Equal("*Main{d} Work{e, b, [Both: c a]}", All(app));
        Key(app, "Work", System.Windows.Input.Key.Left); Assert.Equal("*Main{d} Work-", All(app));
        var end = Spot(app, "Work", 1); var start = Spot(app, "d", 0.5);
        mouse.Move(start.X, start.Y); mouse.Down(); mouse.Move(60, start.Y + 10); mouse.Move(60, end.Y + 80);
        Assert.Equal("Into the binder \"Work\"", app.Window.DropHint);
        mouse.Up(); Assert.Equal("*Main{} Work-", All(app));
        Assert.Equal((work.Id, 5), (d.BinderId, w.In(work).Count()));
        // Nothing got lost
        Assert.Equal(["a", "b", "c", "d", "e"], w.Notes.Select(x => x.Title).Order());
        app.Window.SaveEverything();
        using var again = new NoteStore(AppPaths.Database);
        Assert.All(again.LoadNotes(), x => Assert.Equal(work.Id, x.BinderId));
    });

    [Fact]
    public void Settings_from_when_they_were_called_profiles_still_count()
    {
        var s = AppSettings.Parse("{\"Profile\":\"p2\",\"Folded\":[\"p1\"]}");
        Assert.Equal("p2", s.Binder); Assert.Contains("p1", s.Folded);
        Assert.Contains("\"Profile\":\"p2\"", s.ToJson()); // and the version before could still read them
        Ui.Run(() =>
        {
            using var app = Empty();
            var (w, main) = (app.Work, app.Work.Binder);
            var mine = NoteFormat.Original with { Font = "Georgia", Size = 14 };
            w.SetFormat(mine, main); app.Window.SaveEverything();
            var json = w.Store.Setting("formats")!;
            Assert.Contains($"\"Profiles\":{{\"{main.Id}\"", json); Assert.Contains($"\"Profile\":\"{main.Id}\"", json);
            using var again = new NoteStore(AppPaths.Database);
            var other = new Workspace(again);
            Assert.Equal((14, main.Id), (other.FormatOf(main.Id).Size, other.FormatHistory[0].Binder));
        });
    }

    // ---- One binder at a time ---------------------------------------------------------------------------------------------

    // The tabs above the list, the one that is shown with a star, and then what is in the list
    private static string Tabbed(TestApp app)
    {
        Ui.Pump();
        var tabs = Picks(app);
        Assert.DoesNotContain(ListOf(app).Items.Cast<ListRow>(), r => r is BinderRow);
        return string.Join(" ", tabs.Items.Cast<Binder>().Select(b => (tabs.SelectedItem == b ? "*" : "") + b.Name)) + ": " + Line(ListOf(app).Items.Cast<ListRow>());
    }

    private static ListBox Picks(TestApp app) => Named<ListBox>(app, app.Work.Settings.BinderView == BinderView.Icons ? "BinderIcons" : "BinderTabs");

    private static Rect TabBox(TestApp app, string name)
    {
        var tabs = Picks(app);
        app.Window.UpdateLayout();
        var tab = (FrameworkElement)tabs.ItemContainerGenerator.ContainerFromItem(app.Work.Binders.First(b => b.Name == name));
        return new Rect(tab.TranslatePoint(new Point(), ListOf(app)), tab.RenderSize);
    }

    private static void CarryTo(TestMouse mouse, Point from, Point to)
    {
        mouse.Move(from.X, from.Y); mouse.Down();
        for (int i = 1; i <= 8; i++) mouse.Move(from.X + (to.X - from.X) * i / 8, from.Y + (to.Y - from.Y) * i / 8);
    }

    private static Point Part(Rect box, double x, double y = 0.5) => new(box.Left + box.Width * x, box.Top + box.Height * y);

    private static IEnumerable<T> Inside<T>(DependencyObject from) where T : DependencyObject
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(from, i);
            if (child is T t) yield return t;
            foreach (var inner in Inside<T>(child)) yield return inner;
        }
    }

    private static bool Seen(TestApp app, string name) => Named<FrameworkElement>(app, name).IsVisible;

    [Fact]
    public void The_list_can_show_the_binders_as_tabs() => Ui.Run(() =>
    {
        using var app = Empty();
        var n = Make(app, "a", "b");
        var (main, work) = (app.Work.Binder, app.Work.NewBinder("Work", null));
        var c = Add(app, work, "c");
        app.Window.Show(n[0]);
        Assert.Equal("*Main{a, b} Work{c}", All(app));
        Assert.False(Seen(app, "BinderStrip"));

        app.Window.Do("binders1");
        Assert.Equal("*Main Work: a, b", Tabbed(app));
        Assert.Equal((true, false), (Seen(app, "BinderTabs"), Seen(app, "BinderPick")));
        Assert.Equal(["binders1"], Named<MenuItem>(app, "BinderViewMenu").Items.OfType<MenuItem>().Where(m => m.IsChecked).Select(m => (string)m.Tag));
        Assert.Equal(BinderView.Tabs, AppSettings.Parse(app.Work.Settings.ToJson()).BinderView);
        // A click on a tab goes there; a binder that is closed in the long list has its notes here all the same
        app.Work.Settings.Folded.Add(work.Id);
        using (var mouse = new TestMouse(app.Window))
        {
            var at = Part(TabBox(app, "Work"), 0.5);
            mouse.Move(at.X, at.Y); mouse.Down(); Assert.Equal(main, app.Work.Binder); mouse.Up();
        }
        Assert.Equal("Main *Work: c", Tabbed(app));
        Assert.Same(c, app.Window.Page!.Note);
        // What is new goes in the binder that is shown, and a new binder gets its tab
        Press(app, "NewNoteButton"); Assert.Equal("Main *Work: New note, c", Tabbed(app));
        app.Window.AskBinder = _ => ("Trips", Workspace.Colors[2]);
        Press(app, "NewBinderButton"); Assert.Equal("Main Work *Trips: New note", Tabbed(app));
        app.Work.ChangeBinder(app.Work.Binder, "Trips!", null); Assert.Equal("Main Work *Trips!: New note", Tabbed(app));
        // An empty one says so
        app.Work.ToBin([.. app.Work.In(app.Work.Binder)]); Ui.Pump();
        Assert.StartsWith("Main Work *Trips!: ", Tabbed(app));
        // A search and the archive go over all binders, with their names
        Named<TextBox>(app, "SearchBox").Text = "text"; Ui.Wait(300);
        Assert.Equal("Main{a, b} Work{c}", All(app)); Assert.False(Seen(app, "BinderStrip"));
        Named<TextBox>(app, "SearchBox").Text = ""; Ui.Wait(300);
        Assert.True(Seen(app, "BinderStrip"));
        app.Work.Archive([n[1]]); app.Window.ShowPlace(NotePlace.Archive);
        Assert.Equal("Main{b}", All(app)); Assert.False(Seen(app, "BinderStrip")); Assert.False(Seen(app, "BinderViewButton"));
        app.Window.ShowPlace(NotePlace.Notes);
        // A note of another binder that is opened brings its binder along
        app.Window.Show(n[0]); Assert.Equal("*Main Work Trips!: a", Tabbed(app));
        app.Window.Do("binders0");
        Assert.StartsWith("*Main{a} Work- Trips!", All(app)); // closed again, as it was
    });

    [Fact]
    public void The_list_can_show_the_binders_in_a_menu() => Ui.Run(() =>
    {
        using var app = Empty();
        var n = Make(app, "a", "b");
        var work = app.Work.NewBinder("Work", Workspace.Colors[1]);
        Add(app, work, "c"); Add(app, work, "d"); Add(app, work, "e");
        app.Window.Show(n[0]);
        app.Window.Do("binders2"); Ui.Pump();
        Assert.Equal((false, true), (Seen(app, "BinderTabs"), Seen(app, "BinderPick")));
        Assert.Equal("*Main Work: a, b", Tabbed(app));
        Assert.Equal(("Main", "2"), (Named<TextBlock>(app, "PickName").Text, Named<TextBlock>(app, "PickCount").Text));
        // It drops down, with how many notes each has, and picking one goes there
        var popup = (Popup)typeof(MainWindow).GetField("_binderPopup", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(app.Window)!;
        Press(app, "BinderPick"); Assert.True(popup.IsOpen);
        static IEnumerable<T> Within<T>(DependencyObject from) where T : DependencyObject => LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>().SelectMany(c => (c is T t ? [t] : Enumerable.Empty<T>()).Concat(Within<T>(c)));
        var picks = Within<ButtonBase>(popup.Child).ToList();
        string Words(DependencyObject b) => string.Join(" ", Within<TextBlock>(b).Select(t => t.Text));
        var pick = Assert.Single(picks, b => Words(b).Contains("Work"));
        Assert.Contains("3 notes", Words(pick));
        pick.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Ui.Pump();
        Assert.False(popup.IsOpen);
        Assert.Equal("Main *Work: e, d, c", Tabbed(app));
        Assert.Equal(("Work", "3"), (Named<TextBlock>(app, "PickName").Text, Named<TextBlock>(app, "PickCount").Text));
        // The button beside the search changes the view, and the window starts with it the next time
        Press(app, "BinderViewButton");
        var menu = Assert.Single(PresentationSource.CurrentSources.OfType<PresentationSource>().Where(s => s.RootVisual != null).SelectMany(s => Inside<ContextMenu>(s.RootVisual)), m => m.IsOpen);
        Assert.Equal(["All in one list", "Tabs", "Drop-down menu", "Icons beside the notes"], menu.Items.OfType<MenuItem>().Select(m => m.Header));
        Assert.Equal("Drop-down menu", Assert.Single(menu.Items.OfType<MenuItem>(), m => m.IsChecked).Header);
        void Pick(int i) { menu.Items.OfType<MenuItem>().ElementAt(i).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); Ui.Pump(); }
        Pick(3); Assert.True(Seen(app, "BinderColumn")); Pick(2); Assert.True(Seen(app, "BinderPick"));
        menu.IsOpen = false; Ui.Pump();
        app.Window.SaveEverything();
        using var again = new NoteStore(AppPaths.Database);
        Assert.Equal(BinderView.Menu, new Workspace(again).Settings.BinderView);
        // It fits where the list is narrow
        Named<ColumnDefinition>(app, "ListColumn").Width = new GridLength(180); app.Window.UpdateLayout(); Ui.Pump();
        var (box, list) = (Named<FrameworkElement>(app, "BinderPick"), ListOf(app));
        Assert.InRange(box.ActualWidth, 150, list.ActualWidth);
        Assert.Equal("\uE8CB", Named<Button>(app, "ListAction").Content);
        Assert.InRange(Named<FrameworkElement>(app, "ListAction").TranslatePoint(new Point(), Named<FrameworkElement>(app, "BinderViewButton")).X, 28, 200);
    });

    [Fact]
    public void The_list_can_show_the_binders_as_icons_beside_the_notes() => Ui.Run(() =>
    {
        using var app = Empty();
        var n = Make(app, "a", "b");
        var work = app.Work.NewBinder("Work", Workspace.Colors[1]);
        var c = Add(app, work, "c");
        app.Window.Show(n[0]);
        app.Window.Do("binders3");
        Assert.Equal("*Main Work: a, b", Tabbed(app));
        Assert.Equal((true, false, false), (Seen(app, "BinderColumn"), Seen(app, "BinderStrip"), Seen(app, "BinderTabs")));
        Assert.Equal(BinderView.Icons, AppSettings.Parse(app.Work.Settings.ToJson()).BinderView);
        // The column stands left of the notes, one icon below the other
        var (main, other) = (TabBox(app, "Main"), TabBox(app, "Work"));
        Assert.True(main.Right <= 1); Assert.Equal(main.Left, other.Left); Assert.Equal(main.Bottom, other.Top, 0.5);
        // The mouse on any of them shows the names of all, each beside its icon, and the icons stay where they are
        List<TextBlock> Names() { app.Window.UpdateLayout(); return [.. Inside<TextBlock>(Picks(app)).Where(t => t.IsVisible)]; }
        app.Window.NamesAfter = TimeSpan.Zero;
        using (var mouse = new TestMouse(app.Window))
        {
            Assert.Empty(Names());
            var at = Part(other, 0.5);
            mouse.Move(at.X, at.Y);
            var names = Names();
            Assert.Equal(["Main", "Work"], names.Select(t => t.Text));
            foreach (var (name, icon) in names.Zip([main, other]))
            {
                var spot = name.TranslatePoint(new Point(0, name.ActualHeight / 2), ListOf(app));
                Assert.InRange(spot.Y, icon.Top + 10, icon.Bottom - 10); Assert.InRange(spot.X, -8, 8);
                Assert.True(name.ActualWidth > 20);
            }
            Assert.Equal(other.TopLeft, TabBox(app, "Work").TopLeft); Assert.True(TabBox(app, "Work").Width > other.Width + 20);
            // A click shows the notes of that one, without the names over them, until the mouse goes to another icon
            mouse.Down(); mouse.Up();
            Assert.Equal("Main *Work: c", Tabbed(app));
            Assert.Same(c, app.Window.Page!.Note);
            mouse.Move(at.X, at.Y); mouse.Move(at.X + 2, at.Y); Assert.Empty(Names());
            at = Part(main, 0.5); mouse.Move(at.X, at.Y); Assert.Equal(2, Names().Count);
            // The names can be clicked too, and go when the mouse does
            mouse.Move(20, at.Y); Assert.Equal(2, Names().Count);
            mouse.Down(); mouse.Up(); Assert.Equal("*Main Work: a, b", Tabbed(app)); Assert.Empty(Names());
            at = Part(other, 0.5); mouse.Move(at.X, at.Y); Assert.Equal(2, Names().Count);
            mouse.Move(20, 300); Assert.Empty(Names());
            // Not when it only passes: they wait a moment
            app.Window.NamesAfter = TimeSpan.FromMilliseconds(60);
            mouse.Move(at.X, at.Y); Assert.Empty(Names()); mouse.Move(20, 300); TestMouse.Wait(150); Assert.Empty(Names());
            mouse.Move(at.X, at.Y); TestMouse.Wait(150); Assert.Equal(2, Names().Count);
        }
        app.Window.AskBinder = _ => ("Trips", null);
        Press(app, "NewBinderButton"); Assert.Equal("Main Work *Trips: New note", Tabbed(app));
        app.Window.ShowPlace(NotePlace.Archive); Ui.Pump(); Assert.False(Seen(app, "BinderColumn"));
        app.Window.ShowPlace(NotePlace.Notes); Ui.Pump(); Assert.True(Seen(app, "BinderColumn"));
        // With more than fit, the one that is shown is brought into view
        for (int i = 0; i < 40; i++) app.Work.NewBinder("Binder " + i, null);
        app.Window.Do("binders0"); app.Window.Do("binders3"); Ui.Pump();
        app.Window.Show(app.Work.NewNote(binder: app.Work.Binders[^1])); Ui.Pump(); Ui.Wait(100);
        Assert.InRange(TabBox(app, "Binder 39").Bottom, 30, ListOf(app).ActualHeight + 2);
    });

    [Fact]
    public void Tabs_of_binders_can_be_dragged_and_dropped_on_as_icons() => Ui.Run(() =>
    {
        using var app = Empty();
        var n = Make(app, "a", "b", "c");
        var work = app.Work.NewBinder("Work", null); app.Work.NewBinder("Play", null);
        app.Window.Show(n[0]); app.Window.Do("binders3");
        Assert.Equal("*Main Work Play: a, b, c", Tabbed(app));
        using var mouse = new TestMouse(app.Window);
        CarryTo(mouse, Part(TabBox(app, "Play"), 0.5), Part(TabBox(app, "Main"), 0.5, 0.1)); mouse.Up();
        Assert.Equal("Play *Main Work: a, b, c", Tabbed(app));
        // By its name as well, straight down beside the icons
        app.Window.NamesAfter = TimeSpan.Zero;
        var name = new Point(24, Part(TabBox(app, "Main"), 0.5).Y);
        mouse.Move(-20, name.Y); app.Window.UpdateLayout(); CarryTo(mouse, name, new Point(24, Part(TabBox(app, "Work"), 0.5, 0.9).Y));
        Assert.True(app.Window.IsDragging); mouse.Up();
        Assert.Equal("Play Work *Main: a, b, c", Tabbed(app));
        app.Window.NamesAfter = TimeSpan.FromMinutes(1);
        CarryTo(mouse, Spot(app, "b", 0.5), Part(TabBox(app, "Work"), 0.5)); Assert.Equal("Into the binder \"Work\"", app.Window.DropHint); mouse.Up();
        Assert.Equal("Play Work *Main: a, c", Tabbed(app));
        Assert.Equal(work.Id, n[1].BinderId);
        // Between the notes it still goes up and down
        Carry(app, mouse, "c", "a", 0.1);
        Assert.Equal("Play Work *Main: c, a", Tabbed(app));
    });

    [Fact]
    public void Tabs_of_binders_can_be_dragged_and_dropped_on() => Ui.Run(() =>
    {
        using var app = Empty();
        var n = Make(app, "a", "b", "c", "d");
        var work = app.Work.NewBinder("Work", null); app.Work.NewBinder("Play", null);
        Add(app, work, "e");
        app.Window.Show(n[0]); app.Window.Do("binders1");
        Assert.Equal("*Main Work Play: a, b, c, d", Tabbed(app));
        using var mouse = new TestMouse(app.Window);
        // To the front, to the end, and not when it is let go of far away
        CarryTo(mouse, Part(TabBox(app, "Play"), 0.5), Part(TabBox(app, "Main"), 0.1)); Assert.True(app.Window.IsDragging); mouse.Up();
        Assert.Equal("Play *Main Work: a, b, c, d", Tabbed(app));
        CarryTo(mouse, Part(TabBox(app, "Main"), 0.5), Part(TabBox(app, "Work"), 0.9)); mouse.Up();
        Assert.Equal("Play Work *Main: a, b, c, d", Tabbed(app));
        CarryTo(mouse, Part(TabBox(app, "Main"), 0.5), new Point(60, 200)); Assert.True(app.Window.IsDragging); mouse.Up();
        Assert.Equal("Play Work *Main: a, b, c, d", Tabbed(app));
        // A note on a tab goes in that binder
        CarryTo(mouse, Spot(app, "b", 0.5), Part(TabBox(app, "Work"), 0.5)); Assert.Equal("Into the binder \"Work\"", app.Window.DropHint); mouse.Up();
        Assert.Equal("Play Work *Main: a, c, d", Tabbed(app));
        Assert.Equal(work.Id, n[1].BinderId);
        // In the list it is as always: onto another one makes a folder, and that goes along to a tab too
        Carry(app, mouse, "c", "d", 0.5); Ui.Pump();
        var folder = Assert.Single(app.Work.FoldersIn(app.Work.Binder));
        Assert.Contains(folder.Name, Tabbed(app));
        CarryTo(mouse, Spot(app, folder.Name, 0.5), Part(TabBox(app, "Work"), 0.5)); mouse.Up(); Ui.Pump();
        Assert.Equal(work.Id, folder.BinderId);
        Assert.Equal("Play Work *Main: a", Tabbed(app));
        // Staying on a tab opens it, to put the note in its place there
        CarryTo(mouse, Spot(app, "a", 0.5), Part(TabBox(app, "Play"), 0.5)); TestMouse.Wait(1100);
        Assert.Equal((true, "Play"), (app.Window.IsDragging, app.Work.Binder.Name));
        mouse.Move(60, 40); Assert.Equal("To the binder \"Play\"", app.Window.DropHint); mouse.Up();
        Assert.Equal("*Play Work Main: a", Tabbed(app));
    });

    [Fact]
    public void Something_dragged_over_the_menu_finds_the_binders() => Ui.Run(() =>
    {
        using var app = Empty();
        var n = Make(app, "a", "b");
        var work = app.Work.NewBinder("Work", null);
        app.Window.Show(n[0]); app.Window.Do("binders2"); Ui.Pump(); app.Window.UpdateLayout();
        using var mouse = new TestMouse(app.Window);
        var box = Named<FrameworkElement>(app, "BinderPick");
        CarryTo(mouse, Spot(app, "b", 0.5), box.TranslatePoint(new Point(box.ActualWidth / 2, box.ActualHeight / 2), ListOf(app)));
        Assert.Equal((true, true, false), (app.Window.IsDragging, Seen(app, "BinderTabs"), Seen(app, "BinderPick")));
        var to = Part(TabBox(app, "Work"), 0.5);
        mouse.Move(to.X, to.Y); Assert.Equal("Into the binder \"Work\"", app.Window.DropHint); mouse.Up();
        Assert.Equal((false, true), (Seen(app, "BinderTabs"), Seen(app, "BinderPick")));
        Assert.Equal("*Main Work: a", Tabbed(app));
        Assert.Equal(work.Id, n[1].BinderId);
    });
}
