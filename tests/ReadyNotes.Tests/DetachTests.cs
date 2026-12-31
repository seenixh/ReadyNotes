using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using ReadyNotes.Documents;
using ReadyNotes.Editing;
using ReadyNotes.Services;
using ReadyNotes.Views;

namespace ReadyNotes.Tests;

/// <summary>Pictures that are taken out of their picture space, moved about the note, and put into one again.</summary>
public class DetachTests
{
    private static void Near(Rect wanted, Rect got, double by = 1.5) => Assert.True(Math.Abs(wanted.X - got.X) <= by && Math.Abs(wanted.Y - got.Y) <= by && Math.Abs(wanted.Width - got.Width) <= by && Math.Abs(wanted.Height - got.Height) <= by, $"{got} isn't near {wanted}");
    private static Point Middle(Rect b) => new(b.X + b.Width / 2, b.Y + b.Height / 2);

    private sealed class Hand : IDisposable
    {
        public TestApp App { get; } = new();
        public MainWindow Window => App.Window;
        public NoteEditor E => Window.Page!.Editor;
        public SpaceLayer S => Window.Spaces;
        public StickerLayer P => Window.Stamps;
        private Point _at;

        public Hand(params (int Width, int Height)[] pictures) : this("above\nbelow\n" + string.Join("\n", Enumerable.Range(1, 24).Select(i => $"line {i}")), pictures) { }

        public Hand(string text, params (int Width, int Height)[] pictures)
        {
            Window.Show(App.Work.NewNote(NoteDoc.FromText(text))); Settle();
            (P.MouseAt, P.Held, P.IsDown) = (_ => _at, () => ModifierKeys.None, () => true);
            E.CaretPosition = E.AllParagraphs().First().ContentEnd;
            byte shade = 90;
            if (pictures.Length > 0) E.InsertPictures(pictures.Select(p => SpaceTests.Plain(p.Width, p.Height, shade += 30)));
            Settle();
        }

        public void Settle() { Ui.Pump(); Window.UpdateLayout(); Ui.Pump(); }
        public Rect Box(int i) => E.BoxOf(E.Stamps[i])!.Value;
        public SpaceView View => Assert.Single(E.Spaces);
        public Space Space => View.Space;
        /// <summary>Where a piece of the space is in the editor.</summary>
        public Rect In(int i) { var (b, by) = (Space.Items[i].Box, View.Scale); return View.TransformToAncestor(E).TransformBounds(new Rect(b.X * by, b.Y * by + SpaceArt.Edge, b.Width * by, b.Height * by)); }
        public void Detach(params int[] which) { S.Start(View); S.Pick(which); S.Detach(); Settle(); }
        /// <summary>Drags a detached picture so that its middle comes to a place, and holds it there this long before letting go.</summary>
        public void Drag(int i, Point to, int holds = 0, Action? before = null)
        {
            var from = Middle(Box(i));
            _at = from; P.Down(from);
            for (int k = 1; k <= 4; k++) { _at = from + (to - from) * k / 4; P.Drag(_at); }
            if (holds > 0) Ui.Wait(holds);
            before?.Invoke();
            P.LetGo(true); Settle();
        }
        public string Xml => DocXml.Write(E.Read());
        public Rect Line(string with) => E.AllParagraphs().First(p => new TextRange(p.ContentStart, p.ContentEnd).Text == with).ContentStart.GetCharacterRect(LogicalDirection.Forward);
        public void Dispose() => App.Dispose();
    }

    [Fact]
    public void A_detached_picture_stays_where_it_is_and_can_go_anywhere() => Ui.Run(() =>
    {
        using var h = new Hand((200, 120), (150, 100));
        var (space, was, xml) = (h.Space, h.In(1), h.Xml);
        h.Detach(1);
        Assert.Single(h.Space.Items); Assert.Equal(space.Items[0], h.Space.Items[0]);
        var s = Assert.Single(h.E.Stamps);
        Assert.True(s.Look.IsPicture); Assert.Equal(space.Items[1].Id, s.Look.Pieces[0].Id);
        Near(was, h.Box(0));
        Assert.Same(s, h.P.Picked); // it can be dragged at once
        // One step back, and forth
        h.E.Undo(); h.Settle(); Assert.Empty(h.E.Stamps); Assert.Equal(xml, h.Xml);
        h.E.Redo(); h.Settle(); Assert.Single(h.E.Stamps); Assert.Single(h.Space.Items); Near(was, h.Box(0));
        // To the lines far below, over their words
        var to = new Point(420, h.Line("line 8").Y);
        h.Drag(0, to);
        var now = Middle(h.Box(0));
        Assert.InRange(now.X, 418, 422); Assert.InRange(now.Y, to.Y - 2, to.Y + 2);
        Assert.Single(h.Space.Items);
        // It is saved like that, and there again
        var saved = h.Xml;
        Assert.Contains("<sp ", saved[saved.IndexOf("<sk ", StringComparison.Ordinal)..]);
        Assert.Equal(saved, DocXml.Write(DocXml.Read(saved)));
        var box = h.Box(0);
        var other = h.App.Work.NewNote(NoteDoc.FromText("other"));
        var id = h.Window.Page!.Note;
        h.Window.Show(other); h.Settle(); h.Window.Show(id); h.Settle();
        Near(box, h.Box(0));
    });

    [Fact]
    public void The_last_picture_takes_its_space_along() => Ui.Run(() =>
    {
        using var h = new Hand((300, 160));
        var (was, below, xml) = (h.In(0), h.Line("below").Y, h.Xml);
        h.Detach(0);
        Assert.Empty(h.E.Spaces); Near(was, h.Box(0));
        Assert.True(h.Line("below").Y < below - 100); // the lines move up to where the space was
        h.E.Undo(); h.Settle();
        Assert.Equal(xml, h.Xml); Assert.Empty(h.E.Stamps);
        // Also when it is the first thing in the note
        using var top = new Hand("");
        top.E.InsertPictures([SpaceTests.Plain(200, 90)]); top.Settle();
        if (top.E.Document.Blocks.FirstBlock is Paragraph first) { top.E.Document.Blocks.Remove(first); top.Settle(); }
        var there = top.In(0);
        top.Detach(0);
        Assert.Empty(top.E.Spaces); Near(there, top.Box(0), 14);
    });

    [Fact]
    public void What_lies_on_a_picture_goes_along() => Ui.Run(() =>
    {
        using var h = new Hand((240, 160), (100, 80));
        var p = h.Space.Items[0];
        SpaceItem blur = new() { Kind = SpaceKind.Blur, X = p.X + 20, Y = p.Y + 20, Width = 60, Height = 30, Thick = 10 }, words = new() { Kind = SpaceKind.Text, X = p.X + 30, Y = p.Y + 90, Width = 120, Height = 30, Text = "secret plan", Size = 14 };
        h.E.SetSpace(h.View, h.Space with { Items = [.. h.Space.Items, blur, words] }); h.Settle();
        var on = h.In(3);
        h.S.Carries = true; h.Detach(0);
        Assert.Single(h.Space.Items); // the other picture
        var s = Assert.Single(h.E.Stamps);
        Assert.Equal([SpaceKind.Picture, SpaceKind.Blur, SpaceKind.Text], s.Look.Pieces.Select(i => i.Kind));
        Near(on, s.Look.All(h.Box(0))[2].Box);
        // It is moved, turned and made larger with it
        h.P.Change(l => l with { Angle = 90 }); h.Settle();
        var all = h.E.Stamps[0].Look.All(h.Box(0));
        Assert.Equal(90, all[2].Angle);
        // Its words are found, and changed
        h.App.Work.SaveAll(); Assert.Contains("secret plan", h.Window.Page!.Note.Text);
        h.Window.Do("find"); ((TextBox)h.Window.FindName("FindBox")).Text = "secret"; h.Settle();
        Assert.Equal("1 of 1", ((TextBlock)h.Window.FindName("FindCount")).Text);
        Assert.Equal((s.Id, 2), h.P.Found.Now);
        ((TextBox)h.Window.FindName("ReplaceBox")).Text = "open"; h.Window.Do("replaceone"); h.Settle();
        Assert.Equal("open plan", h.E.Stamps[0].Look.Pieces[2].Text);
        h.Window.Do("findclose");
        // Without that setting the words stay behind, but never what hides something
        using var other = new Hand((240, 160), (100, 80));
        other.E.SetSpace(other.View, other.Space with { Items = [.. other.Space.Items, blur, words] }); other.Settle();
        other.S.Carries = false; other.Detach(0);
        Assert.Equal([SpaceKind.Picture, SpaceKind.Text], other.Space.Items.Select(i => i.Kind));
        Assert.Equal([SpaceKind.Picture, SpaceKind.Blur], other.E.Stamps[0].Look.Pieces.Select(i => i.Kind));
    });

    [Fact]
    public void Hovering_over_a_picture_space_merges_it() => Ui.Run(() =>
    {
        using var h = new Hand((200, 120), (150, 100));
        h.Detach(1);
        var there = Middle(h.In(0)) + new Vector(60, 10);
        h.Drag(0, new Point(500, h.Line("line 9").Y));
        var before = h.Xml;
        // Only moved over it, nothing happens
        h.Drag(0, there, before: () => Assert.Equal(StickerLayer.HoverPrompt, h.P.PromptNow));
        Assert.Null(h.P.PromptNow); Assert.Single(h.E.Stamps); Assert.Single(h.Space.Items);
        h.E.Undo(); h.Settle(); Assert.Equal(before, h.Xml);
        // Held there, it goes in when it is let go of
        Rect let = default;
        h.Drag(0, there, 1300, () => { Assert.Equal(StickerLayer.ReleasePrompt, h.P.PromptNow); let = new Rect(there.X - 75, there.Y - 50, 150, 100); });
        Assert.Null(h.P.PromptNow); Assert.Empty(h.E.Stamps); Assert.Equal(2, h.Space.Items.Count);
        Near(let, h.In(1), 3);
        Assert.Equal([1], h.S.PickedAt); Assert.Same(h.View, h.S.View);
        h.E.Undo(); h.Settle(); Assert.Equal(before, h.Xml);
        // Away again before it is let go of, it stays free; and nothing is said over the text
        h.Drag(0, new Point(520, h.Line("line 12").Y), 1100, () => Assert.Null(h.P.PromptNow));
        Assert.Single(h.E.Stamps);
        // From the menu, when it lies on one
        Assert.False(h.P.CanMerge);
        h.Drag(0, there); Assert.True(h.P.CanMerge);
        h.P.Merge(); h.Settle(); Assert.Empty(h.E.Stamps); Assert.Equal(2, h.Space.Items.Count);
    });

    [Fact]
    public void Two_detached_pictures_make_a_picture_space() => Ui.Run(() =>
    {
        using var h = new Hand((200, 120), (150, 100));
        h.Detach(0, 1);
        Assert.Empty(h.E.Spaces); Assert.Equal(2, h.E.Stamps.Count);
        h.Drag(1, new Point(480, h.Line("line 14").Y));
        h.Drag(0, new Point(300, h.Line("line 9").Y));
        var before = h.Xml;
        h.Drag(1, Middle(h.Box(0)) + new Vector(50, 20), 1300);
        Assert.Empty(h.E.Stamps);
        Assert.Equal(2, h.Space.Items.Count);
        var (low, high) = (h.Space.Items[0].Middle, h.Space.Items[1].Middle);
        Assert.Equal((50, 20), (Math.Round(low.X - high.X), Math.Round(low.Y - high.Y)) is var d && d.Item1 < 0 ? (-d.Item1, -d.Item2) : d);
        h.E.Undo(); h.Settle(); Assert.Equal(before, h.Xml);
        // No empty line is left behind, and the lines are as they were
        string Lines() => string.Join("|", h.E.AllParagraphs().Select(p => new TextRange(p.ContentStart, p.ContentEnd).Text));
        var lines = Lines();
        h.E.Redo(); h.Settle(); Assert.Equal(lines, Lines()); Assert.Empty(h.E.Stamps); h.E.Undo(); h.Settle();
        // One alone gets a space of its own
        h.P.Pick(h.E.Stamps[0]); h.P.ToSpace(); h.Settle();
        Assert.Single(h.E.Stamps); Assert.Single(h.Space.Items); Assert.True(h.S.IsActive);
        h.E.Undo(); h.Settle(); Assert.Equal(before, h.Xml);
    });

    [Fact]
    public void Its_menu_and_keys_work() => Ui.Run(() =>
    {
        using var h = new Hand((200, 120), (150, 100));
        h.Detach(1);
        MenuItem Item(string name) => h.Window.StickerMenuShown!.Items.OfType<MenuItem>().Single(m => (string)m.Header == name);
        void Pick(string name) { h.P.Focus(); h.P.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(h.P)!, 0, Key.Apps) { RoutedEvent = Keyboard.KeyDownEvent }); Ui.Pump(); var i = Item(name); h.Window.StickerMenuShown!.IsOpen = false; Assert.True(i.IsEnabled, name); i.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, i)); h.Settle(); }
        Pick("Rotate _right"); Assert.Equal(90, h.E.Stamps[0].Look.Angle);
        Pick("Reset rotati_on"); Assert.Equal(0, h.E.Stamps[0].Look.Angle);
        Pick("Flip _horizontally"); Assert.True(h.E.Stamps[0].Look.FlipX);
        Pick("D_uplicate"); Assert.Equal(2, h.E.Stamps.Count); Assert.Equal(2, h.E.Stamps.Select(s => s.Id).Distinct().Count());
        Pick("_Delete"); Assert.Single(h.E.Stamps);
        h.P.Pick(h.E.Stamps[0]);
        h.P.Change(l => l with { Width = 60, Height = 40 }); h.Settle();
        Pick("Reset to original si_ze"); Assert.Equal((150, 100, false), (Math.Round(h.E.Stamps[0].Look.Width), Math.Round(h.E.Stamps[0].Look.Height), h.E.Stamps[0].Look.FlipX));
        Pick("_New picture space from picture"); Assert.Empty(h.E.Stamps); Assert.Equal(2, h.E.Spaces.Count());
    });

    [Fact]
    public void Files_and_paper_have_it() => Ui.Run(() =>
    {
        var images = new FakeImages();
        var id = images.Add(SpaceTests.Plain(120, 80));
        var doc = NoteDoc.FromText("first\nsecond\nthird");
        SpaceItem picture = new() { Kind = SpaceKind.Picture, Id = id, X = 10, Y = 10, Width = 120, Height = 80, Angle = 10 };
        doc.Stamps.Add(Stamp.Of(picture, [new SpaceItem { Kind = SpaceKind.Pixels, X = 30, Y = 30, Width = 40, Height = 30, Thick = 8 }, new SpaceItem { Kind = SpaceKind.Text, X = 40, Y = 60, Width = 60, Height = 20, Text = "hello", Size = 12 }]) with { X = 100, Below = 5, Paragraph = 1 });
        doc.Stamps.Add(new Stamp { Name = "heart", X = 10, Below = 2, Width = 40, Height = 40 });
        using var temp = new TempFolder();
        foreach (var ext in new[] { ".txt", ".md", ".html", ".rtf", ".docx", ".pdf" }) Exporter.Save(doc, "t", temp["n" + ext], NoteLook.Default, images);
        Assert.Equal("first\r\nsecond\r\nhello\r\nthird", File.ReadAllText(temp["n.txt"]).TrimEnd());
        Exporter.Save(doc, "t", temp["n.bat"], NoteLook.Default, images);
        Assert.Equal("first\r\nsecond\r\nthird", File.ReadAllText(temp["n.bat"]).TrimEnd()); // in a program its words would do harm
        Assert.Contains("n%20pictures/", File.ReadAllText(temp["n.md"]));
        Assert.Single(Directory.GetFiles(temp["n pictures"]));
        var html = File.ReadAllText(temp["n.html"]);
        Assert.Contains("class=\"picture\"", html); Assert.Contains("alt=\"Heart\"", html, StringComparison.OrdinalIgnoreCase);
        // What was blurred can't be made sharp again: the picture itself isn't in there
        Assert.DoesNotContain(Convert.ToBase64String(images.Get(id)!)[60..120], html);
        // From the web page it comes back as a picture, and the sticker doesn't
        Assert.Single(HtmlParser.Parse(html, new FakeImages()).Images());
        using (var word = System.IO.Compression.ZipFile.OpenRead(temp["n.docx"])) Assert.Equal(2, word.Entries.Count(e => e.FullName.StartsWith("word/media/", StringComparison.Ordinal)));
        Assert.Contains("\\pict", File.ReadAllText(temp["n.rtf"]));
        // On paper it is drawn where it lies
        var pages = new NotePages(doc, "t", NoteLook.Default, images, PageSetup.Original, new Size(816, 1056), new PrintSetup());
        var paper = new RenderTargetBitmap(816, 1056, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        paper.Render(pages.GetPage(0).Visual);
        var dots = new byte[816 * 1056 * 4]; paper.CopyPixels(dots, 816 * 4, 0);
        Assert.InRange(Enumerable.Range(0, 816 * 1056).Count(i => dots[i * 4 + 3] == 255 && dots[i * 4] == 120 && dots[i * 4 + 1] == 120), 120 * 80 / 2, 120 * 80 + 400);
    });

    [Fact]
    public void Its_picture_is_kept_and_locked_with_the_note() => Ui.Run(() =>
    {
        using var h = new Hand((200, 120));
        h.Detach(0);
        var id = h.E.Stamps[0].Look.Pieces[0].Id;
        h.Window.SaveEverything();
        h.App.Store.DropUnusedImages();
        Assert.NotNull(h.App.Store.Get(id));
        var note = h.Window.Page!.Note;
        h.App.Work.SetPassword(h.App.Work.Binder, "secret for a test"); h.Settle();
        h.App.Work.Lock(h.App.Work.Binder); h.Settle();
        Assert.Null(h.App.Store.Get(id));
        h.App.Work.Unlock(h.App.Work.Binder, "secret for a test"); h.Settle();
        Assert.NotNull(h.App.Store.Get(id));
        Assert.True(h.App.Work.Read(h.App.Work.Find(note.Id)!).Stamps[0].IsPicture);
        // A copy of the note has one of its own
        var copy = h.App.Work.Duplicate(h.App.Work.Find(note.Id)!);
        Assert.Equal(id, Assert.Single(h.App.Work.Read(copy).Stamps).Pieces[0].Id);
    });
}

/// <summary>The buttons in the row of the menu, the one for word wrap, and the hint at the lines of tables.</summary>
public class TopBarTests
{
    [Fact]
    public void The_buttons_stand_where_they_are_looked_for() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var w = app.Window;
        w.Show(app.Work.NewNote(NoteDoc.FromText("x"))); Ui.Pump();
        T Named<T>(string name) where T : class => (T)w.FindName(name);
        double X(FrameworkElement e, bool end = false) => e.TranslatePoint(new Point(end ? e.ActualWidth : 0, 0), w).X;
        var (menu, bar, pin, settings) = (Named<Menu>("MainMenu"), Named<StackPanel>("NoteBar"), Named<ToggleButton>("PinButton"), Named<Button>("SettingsButton"));
        var items = menu.Items.OfType<MenuItem>().ToList();
        var help = items.Single(i => i.Header is "_Help");
        Assert.True(X(items[items.IndexOf(help) - 2], true) <= X(bar) && X(bar, true) <= X(help) + 1, "the buttons are left of Help");
        Assert.Equal(6, bar.Children.Count);
        Assert.True(X(settings, true) <= X(pin) + 1 && X(pin) - X(settings, true) < 6, "the settings are beside the pin");
        Assert.True(X(pin, true) > ((FrameworkElement)w.Content).ActualWidth - 20);
        Assert.Equal("settings", settings.Tag);
        // A click does what it says, also when a menu is open
        using var mouse = new FolderTests.TestMouse(w);
        var list = Named<ListBox>("NoteList");
        void Click(FrameworkElement e) { var at = e.TranslatePoint(new Point(e.ActualWidth / 2, e.ActualHeight / 2), list); mouse.Move(at.X, at.Y); mouse.Down(); mouse.Up(); Ui.Pump(); }
        var headings = Named<ToggleButton>("HeadingsButton");
        bool shown = app.Work.Settings.ShowHeadings;
        Click(headings); Assert.Equal(!shown, app.Work.Settings.ShowHeadings);
        Click(headings); Assert.Equal(shown, app.Work.Settings.ShowHeadings);
        Click(items[0]); Assert.True(items[0].IsSubmenuOpen);
        Click(headings); Assert.False(items[0].IsSubmenuOpen); Assert.Equal(!shown, app.Work.Settings.ShowHeadings); Assert.Null(Mouse.Captured);
        // In a narrow window everything can still be reached
        w.Width = 700; Ui.Pump(); w.UpdateLayout();
        foreach (var e in new FrameworkElement[] { bar, help, settings, pin }) Assert.InRange(X(e, true), 1, ((FrameworkElement)w.Content).ActualWidth + 1);
    });

    [Fact]
    public void The_wrap_button_shows_whether_it_is_on() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var w = app.Window;
        w.Show(app.Work.NewNote(NoteDoc.FromText("x"))); Ui.Pump();
        var b = (ToggleButton)w.FindName("WrapButton");
        var (on, off) = ((FrameworkElement)w.FindName("WrapOnShape"), (FrameworkElement)w.FindName("WrapOffShape"));
        void Is(bool wraps)
        {
            Assert.Equal((wraps, wraps, wraps, !wraps), (app.Work.Settings.WordWrap, b.IsChecked, on.IsVisible, off.IsVisible));
            Assert.Equal(wraps, ((MenuItem)w.FindName("WrapItem")).IsChecked);
            Assert.StartsWith(wraps ? "Word wrap is on" : "Word wrap is off", (string)b.ToolTip);
        }
        bool first = app.Work.Settings.WordWrap;
        Is(first);
        b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Ui.Pump(); Is(!first);
        w.Do("wrap"); Ui.Pump(); Is(first);
    });

    [Fact]
    public void A_line_inside_a_table_says_what_Ctrl_does() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var w = app.Window;
        w.Show(app.Work.NewNote(MarkdownParser.Parse("| a | b | c |\n| --- | --- | --- |\n| d | e | f |\n| g | h | i |\n\nend"))); Ui.Pump();
        var e = w.Page!.Editor;
        using var mouse = new FolderTests.TestMouse(w);
        var list = (ListBox)w.FindName("NoteList");
        void To(Point p) { var at = e.TranslatePoint(p, list); mouse.Move(at.X, at.Y); }
        Rect Cell(string words) { var c = e.AllParagraphs().First(p => new TextRange(p.ContentStart, p.ContentEnd).Text == words); return c.ContentStart.GetCharacterRect(LogicalDirection.Forward); }
        // Between two cells of the middle row
        double? line = null;
        for (double x = Cell("d").X + 20; x < Cell("e").X; x += 1) if (e.TableLineAt(new Point(x, Cell("e").Y + 8)) is { IsColumn: true }) { line = x + 2; break; }
        Assert.NotNull(line);
        var on = new Point(line!.Value, Cell("e").Y + 8);
        To(on); Assert.Null(e.Hint);
        FolderTests.TestMouse.Wait(650); Assert.Equal("Ctrl + drag to resize cell", e.Hint);
        To(new Point(Cell("e").X + 4, on.Y)); Ui.Pump(); Assert.Null(e.Hint);
        FolderTests.TestMouse.Wait(650); Assert.Null(e.Hint);
        // Along the line it stays, and a press takes it away
        To(on); FolderTests.TestMouse.Wait(650); Assert.NotNull(e.Hint);
        mouse.Down(); Assert.Null(e.Hint); mouse.Up(); Ui.Pump();
        // Not at a line between rows, or at the edge of the table
        double low = (Cell("e").Bottom + Cell("h").Top) / 2;
        for (double y = low - 6; y < low + 6; y += 1) if (e.TableLineAt(new Point(Cell("e").X + 3, y)) is { IsColumn: false }) { To(new Point(Cell("e").X + 3, y)); break; }
        FolderTests.TestMouse.Wait(650); Assert.Null(e.Hint);
        for (double x = Cell("f").X + 30; x < e.ActualWidth; x += 2) if (e.TableLineAt(new Point(x, on.Y)) is { IsColumn: true }) { To(new Point(x + 1, on.Y)); break; }
        FolderTests.TestMouse.Wait(650); Assert.Null(e.Hint);
    });
}
