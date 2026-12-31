using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Editing;
using ReadyNotes.Services;
using ReadyNotes.Views;

namespace ReadyNotes.Tests;

/// <summary>Stickers that are stamped on the text of a note.</summary>
public class StickerTests
{
    private const string Long = "Top line\n\nSome words to write about, and more of them so that the line goes on to the next one, which it does when it is long enough for that here, and then a third one.";
    private const string Table = "\n\n| What | When | Who |\n| --- | --- | --- |\n| tent | today | me |\n| map | later | you |\n\nbelow it";

    private static void Near(double expected, double actual, double by = 1) => Assert.True(Math.Abs(expected - actual) <= by, $"{actual} instead of {expected}");
    private static void Near(Rect expected, Rect actual, double by = 1) => Assert.True(Math.Abs(expected.X - actual.X) <= by && Math.Abs(expected.Y - actual.Y) <= by && Math.Abs(expected.Width - actual.Width) <= by && Math.Abs(expected.Height - actual.Height) <= by, $"{actual} instead of {expected}");
    private static Point Middle(Rect b) => new(b.X + b.Width / 2, b.Y + b.Height / 2);

    internal sealed class Hand : IDisposable
    {
        public TestApp App { get; } = new();
        public MainWindow Window => App.Window;
        public NoteEditor E => Window.Page!.Editor;
        public StickerLayer S => Window.Stamps;
        public ModifierKeys Keys;
        private Point _at;

        public Hand(string markdown = Long + Table)
        {
            Window.Show(App.Work.NewNote(MarkdownParser.Parse(markdown)));
            Settle();
            foreach (var layer in Window.Sides.Select(s => s.Stickers)) (layer.MouseAt, layer.Held, layer.IsDown) = (_ => _at, () => Keys, () => true);
            StickerLayer.KeepSize("star", 72);
            Window.StickerPicker.Popup.StaysOpen = true; // or it closes when another window on this computer comes to the front
        }

        public void Settle() { Ui.Pump(); Window.UpdateLayout(); Ui.Pump(); }

        /// <summary>The middle of a word on the screen.</summary>
        public Point On(string word) { var b = Word(word); return new Point(b.X + 8 * E.Zoom, b.Y + b.Height / 2); }
        public Rect Word(string word)
        {
            foreach (var p in E.AllParagraphs())
                if (new TextRange(p.ContentStart, p.ContentEnd).Text.IndexOf(word, StringComparison.Ordinal) is >= 0 and var i) return Places.At(p, i).GetCharacterRect(LogicalDirection.Forward);
            throw new InvalidOperationException(word);
        }

        public PlacedStamp Stamp(string name, Point at)
        {
            int before = E.Stamps.Count;
            S.Stamp(Stickers.Of(name)!); S.Down(at); S.Stop(); Settle();
            Assert.Equal(before + 1, E.Stamps.Count);
            return E.Stamps[^1];
        }

        public Rect Box(int i) => E.BoxOf(E.Stamps[i])!.Value;
        /// <summary>How far a sticker is from a word.</summary>
        public Vector From(string word, int i) => Box(i).TopLeft - Word(word).TopLeft;
        public void Drag(Point from, Point to, bool drops = true) { S.Down(from); _at = to; S.Drag(from + (to - from) / 2); S.Drag(to); if (drops) S.LetGo(true); Settle(); }
        public void Click(Point at) { S.Down(at); S.LetGo(true); Settle(); }
        public void Key(Key key, ModifierKeys keys = ModifierKeys.None)
        {
            Keys = keys;
            S.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(S)!, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
            Keys = ModifierKeys.None;
            Settle();
        }

        /// <summary>The Enter key in the text.</summary>
        public void Enter(TextPointer at) { E.CaretPosition = at; Keyboard.Focus(E); if (!E.Enter(false)) EditingCommands.EnterParagraphBreak.Execute(null, E); }
        public Paragraph Line(string with) => E.AllParagraphs().First(p => new TextRange(p.ContentStart, p.ContentEnd).Text.Contains(with));

        public string Xml => DocXml.Write(E.Read());
        public T Named<T>(string name) where T : class => (T)Window.FindName(name);
        public void Dispose() => App.Dispose();
    }

    // ---- What is kept ---------------------------------------------------------------------------------------------------

    [Fact]
    public void Stickers_are_kept_with_the_note()
    {
        var doc = NoteDoc.FromText("a\nb");
        Assert.DoesNotContain(DocXml.StampMark, DocXml.Write(doc));
        doc.Stamps.Add(new Stamp { Name = "heart", ByWord = true, X = -12.25, Below = -30, Width = 72, Height = 72, Angle = -15, FlipX = true, Opacity = 0.5, Paragraph = 1, At = 1 });
        doc.Stamps.Add(new Stamp { Name = "one from later", X = 300, Below = 4, Width = 100, Height = 40, FlipY = true });
        doc.Stickies.Add(new Sticky { Text = "post" });
        var again = DocXml.Read(DocXml.Write(doc));
        Assert.Equal(doc.Stamps, again.Stamps);
        Assert.Equal("a\nb", PlainText.Write(again));
        Assert.Equal("post", Assert.Single(again.Stickies).Text);
        // Whatever a file says, they can be shown
        var odd = DocXml.Read("<note v=\"1\"><p><r>a</r></p><sk id=\"x\" n=\"sun\" p=\"-3\" x=\"1e99\" y=\"-1e9\" w=\"0\" h=\"99999\" r=\"7000\" o=\"9\"/><sk id=\"x\"/><sk p=\"q\" by=\"word\"/></note>").Stamps;
        Assert.Equal(2, odd.Count);
        Assert.Equal((0, 100_000.0, -100_000.0, Stamp.Least, Stamp.Most, 1.0), (odd[0].Paragraph, odd[0].X, odd[0].Below, odd[0].Width, odd[0].Height, odd[0].Opacity));
        Assert.InRange(odd[0].Angle, -180, 180);
        Assert.True(odd[1].ByWord && odd[1].Id.Length > 0);
    }

    [Fact]
    public void They_can_be_stamped_anywhere_and_are_there_again_later() => Ui.Run(() =>
    {
        using var h = new Hand();
        var n = h.Window.Page!.Note;
        var text = PlainText.Write(h.E.Read());
        // The button in the toolbar opens them, and it is a sticker for every click from then on
        var button = h.Named<ToggleButton>("StickerButton");
        button.IsChecked = true; button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Ui.Pump();
        Assert.True(h.Window.StickerPicker.IsOpen);
        h.Window.StickerPicker.Shown.Single(b => (string)b.ToolTip == "Star").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Ui.Pump();
        Assert.False(h.Window.StickerPicker.IsOpen);
        Assert.Equal("star", h.S.Stamping!.Name);
        Assert.True(button.IsChecked); Assert.True(h.S.HintBar.IsVisible);
        // On a word, on empty paper beside the text, in a cell with words, beside the words in one, and far below everything
        var last = h.Word("below");
        Point[] at = [h.On("write"), new(h.Word("Some").X + 420, h.Word("What").Y - 12), h.On("today"), new(h.Word("later").X + 120, h.On("later").Y), new(last.X + 300, last.Bottom + 120)];
        foreach (var p in at) { h.S.Down(p); h.Settle(); }
        Assert.Equal(5, h.E.Stamps.Count);
        Assert.NotNull(h.S.Stamping);
        for (int i = 0; i < at.Length; i++) { Near(at[i].X, Middle(h.Box(i)).X); Near(at[i].Y, Middle(h.Box(i)).Y); Near(72, h.Box(i).Width); Near(72, h.Box(i).Height); }
        Assert.Equal([true, false, true, true, false], h.E.Stamps.Select(s => s.Look.ByWord)); // in a table they belong to their cell
        // At the edge all of it stays on the paper
        h.S.Down(new Point(h.E.View.Left + 3, 3)); h.Settle();
        Near(new Rect(h.E.View.Left, 0, 72, 72), h.Box(5));
        h.S.Stop();
        Assert.False(button.IsChecked); Assert.False(h.S.HintBar.IsVisible);
        // The text is what it was; the note is saved with them and opens with them
        Assert.Equal(text, PlainText.Write(h.E.Read()));
        var boxes = Enumerable.Range(0, 6).Select(h.Box).ToList();
        var xml = h.Xml;
        h.Window.SaveEverything();
        Assert.Equal(xml, h.App.Store.LoadDoc(n.Id));
        h.E.Load(DocXml.Read(xml)); h.Settle();
        Assert.Equal(xml, h.Xml);
        for (int i = 0; i < 6; i++) Near(boxes[i], h.Box(i));
        // Each one is a step to undo
        h.Window.Do("new"); h.Settle(); Assert.Empty(h.E.Stamps); h.Window.Show(n); h.Settle(); Assert.Equal(6, h.E.Stamps.Count);
    });

    [Fact]
    public void A_note_with_only_stickers_is_not_an_empty_note() => Ui.Run(() =>
    {
        using var h = new Hand("");
        var n = h.Window.Page!.Note;
        Assert.True(h.App.Work.IsEmpty(n));
        h.Stamp("sun", new Point(h.E.View.Left + 200, 150));
        Assert.False(h.App.Work.IsEmpty(n));
        h.Window.Do("close"); h.Settle();
        Assert.NotNull(h.App.Work.Find(n.Id));
        h.Window.Show(n); h.Settle();
        Near(200, Middle(h.Box(0)).X - h.E.View.Left);
        // Written below or above it, the note goes on as ever
        h.E.CaretPosition = h.E.Document.ContentStart; h.E.CaretPosition.InsertTextInRun("words"); h.Settle();
        Near(150, Middle(h.Box(0)).Y);
        h.S.Pick(h.E.Stamps[0]); h.S.Delete(); h.Settle();
        Assert.Empty(h.E.Stamps);
        h.E.Undo(); h.E.Undo(); h.Settle(); Assert.Single(h.E.Stamps); Assert.Equal("", PlainText.Write(h.E.Read()));
    });

    // ---- Where they are -------------------------------------------------------------------------------------------------

    [Fact]
    public void A_sticker_goes_along_with_its_word() => Ui.Run(() =>
    {
        using var h = new Hand();
        h.Stamp("star", h.On("third")); // 0: on a word in the last line
        h.Stamp("great", h.On("later")); // 1: in a cell
        h.Stamp("sun", new Point(h.Word("below").X + 400, h.On("below").Y)); // 2: beside a line
        var (third, later, below) = (h.From("third", 0), h.From("later", 1), h.From("below", 2));
        void Same() { h.Settle(); double z = h.E.Zoom; Near(third.X * z, h.From("third", 0).X); Near(third.Y * z, h.From("third", 0).Y); Near(later.X * z, h.From("later", 1).X); Near(later.Y * z, h.From("later", 1).Y); Near(below.X * z, h.From("below", 2).X); Near(below.Y * z, h.From("below", 2).Y); }
        // More words before it, a line above it, and undone again
        Places.At(h.Line("third"), 0).InsertTextInRun("Quite a few more words. "); Same();
        int lines = h.E.AllParagraphs().Count();
        h.Enter(Places.At(h.Line("third"), 6)); Same(); Assert.Equal(lines + 1, h.E.AllParagraphs().Count());
        h.Enter(Places.At(h.Line("later"), 0)); Same(); h.E.Undo(); Same();
        h.E.Undo(); Same(); h.E.Undo(); Same(); h.E.Redo(); Same();
        // Another width, where the word is in another line; larger; without numbers; scrolled
        double line = h.Word("third").Y;
        h.Window.Width = 860; Same();
        Assert.NotEqual(line, h.Word("third").Y);
        h.Window.Width = 1180; h.E.Zoom = 1.5; Same(); h.E.Zoom = 1; Same();
        h.E.Numbered = !h.E.Numbered; Same(); h.E.Numbered = !h.E.Numbered; Same();
        h.Window.Height = 320; h.Settle(); h.E.ScrollToVerticalOffset(60); Same(); Assert.True(h.E.VerticalOffset > 40);
        h.E.ScrollToVerticalOffset(0); h.Window.Height = 780; Same();
        // Lines that go on without wrapping, scrolled sideways
        h.E.Wrap = false; h.Settle(); Ui.Wait(60); Same();
        h.E.ScrollToHorizontalOffset(150); Same();
        h.E.Wrap = true; Same();
        // On sheets of paper
        h.Window.Do("pages"); Same(); h.Window.Do("pages"); Same();
        // Another font for all of the note
        var xml = h.Xml;
        h.E.SetLook(h.E.Look with { Size = 15 }); h.Settle();
        Near(Math.Max(third.X, h.E.View.Left - h.Word("third").X), h.From("third", 0).X); Assert.Equal(3, h.E.Stamps.Count); // at the start of a line it stays on the paper Assert.Equal(xml, h.Xml);
    });

    [Fact]
    public void When_its_words_go_a_sticker_stays_and_undoing_brings_both_back() => Ui.Run(() =>
    {
        using var h = new Hand("one\n\ntwo words here\n\nthree\n\nfour");
        h.Stamp("star", h.On("words"));
        h.Stamp("sun", new Point(h.Word("three").X + 300, h.On("three").Y));
        var (words, three) = (h.From("words", 0), h.From("three", 1));
        var xml = h.Xml;
        var paragraphs = h.E.AllParagraphs().ToList();
        h.E.Selection.Select(paragraphs[1].ContentStart, paragraphs[^2].ContentEnd);
        h.E.Selection.Text = ""; h.Settle();
        Assert.Equal(2, h.E.Stamps.Count); h.Box(0); h.Box(1);
        h.E.Undo(); h.Settle();
        Assert.Equal(xml, h.Xml);
        Near(words.X, h.From("words", 0).X); Near(three.Y, h.From("three", 1).Y);
        h.E.SelectAll(); EditingCommands.Delete.Execute(null, h.E); h.Settle();
        Assert.Equal(2, h.E.Stamps.Count);
        h.E.Undo(); h.Settle(); Assert.Equal(xml, h.Xml);
        h.E.Undo(); h.E.Undo(); h.Settle(); Assert.Empty(h.E.Stamps); Assert.False(h.E.CanUndo);
        h.E.Redo(); h.E.Redo(); h.Settle(); Assert.Equal(xml, h.Xml);
        Near(words.X, h.From("words", 0).X);
    });

    // ---- What can be done with them ---------------------------------------------------------------------------------------

    [Fact]
    public void They_can_be_moved_resized_turned_and_deleted() => Ui.Run(() =>
    {
        using var h = new Hand();
        h.Stamp("star", h.On("write"));
        h.Stamp("heart", new Point(h.Word("below").X + 200, h.On("below").Y));
        Assert.Null(h.S.Picked);
        // A click picks one; dragged it is on another word, and belongs to that
        h.Click(h.On("write")); Assert.Equal("star", h.S.Picked!.Look.Name);
        var to = h.On("later");
        h.Drag(Middle(h.Box(0)), to);
        Near(to.X, Middle(h.Box(0)).X); Near(to.Y, Middle(h.Box(0)).Y);
        Assert.Equal("star", h.S.Picked!.Look.Name);
        Assert.Equal(2, h.E.Stamps.Count);
        h.E.Undo(); h.Settle(); Near(h.On("write").X, Middle(h.Box(0)).X); Near(h.On("write").Y, Middle(h.Box(0)).Y);
        h.E.Redo(); h.Settle(); Near(to.X, Middle(h.Box(0)).X);
        // Let go of with Esc it goes back
        var xml = h.Xml;
        h.Drag(Middle(h.Box(0)), new Point(to.X + 90, to.Y - 60), drops: false); h.Key(Key.Escape);
        Near(to.X, Middle(h.Box(0)).X); Assert.Equal(xml, h.Xml);
        // A corner: it keeps its shape, and the corner across stays. The next one is as large
        h.Click(Middle(h.Box(0))); var b = h.Box(0);
        h.Drag(b.BottomRight, new Point(b.Right + 40, b.Bottom + 40));
        Near(new Rect(b.X, b.Y, 112, 112), h.Box(0));
        h.Stamp("great", h.On("Some") + new Vector(300, 0)); Near(58 * 1.12, h.Box(2).Height); Near(150 * 1.12, h.Box(2).Width);
        h.E.Undo(); h.Settle();
        h.Click(Middle(h.Box(0))); h.Drag(h.Box(0).TopLeft, h.Box(0).TopLeft + new Vector(500, 500)); Assert.InRange(h.Box(0).Width, 9, 14); // not smaller than can be seen
        h.E.Undo(); h.Settle();
        // The round grip turns it, in steps of 15 degrees with Shift
        h.Click(Middle(h.Box(0))); b = h.Box(0);
        var middle = Middle(b);
        h.Drag(new Point(middle.X, b.Top - 24), new Point(middle.X + 80, middle.Y + 1)); Assert.Equal(90, h.E.Stamps[0].Look.Angle);
        Near(b, h.Box(0));
        h.Keys = ModifierKeys.Shift; h.Drag(new Point(b.Right + 24, middle.Y), new Point(middle.X + 60, middle.Y + 70)); h.Keys = ModifierKeys.None;
        Assert.Equal(135, h.E.Stamps[0].Look.Angle);
        // Its corners are turned too
        var corner = new RotateTransform(135, middle.X, middle.Y).Transform(b.BottomRight);
        h.Drag(corner, corner + (corner - middle) * 0.5); Near(b.Width * 1.25, h.Box(0).Width, 1.5); Assert.Equal(135, h.E.Stamps[0].Look.Angle);
        // Keys
        b = h.Box(1); h.Click(Middle(b)); Assert.Equal("heart", h.S.Picked!.Look.Name);
        h.Key(Key.Right); h.Key(Key.Down, ModifierKeys.Shift); Near(new Rect(b.X + 1, b.Y + 10, b.Width, b.Height), h.Box(1), 0.3);
        h.Key(Key.D, ModifierKeys.Control); Assert.Equal(3, h.E.Stamps.Count); Assert.Equal(h.E.Stamps[2].Id, h.S.Picked!.Id);
        Assert.Equal(3, h.E.Stamps.Select(s => s.Id).Distinct().Count());
        h.Key(Key.OemOpenBrackets, ModifierKeys.Control); Assert.Equal(h.E.Stamps[0].Id, h.S.Picked!.Id);
        h.Key(Key.OemCloseBrackets, ModifierKeys.Control); Assert.Equal(h.E.Stamps[2].Id, h.S.Picked!.Id);
        h.Key(Key.Tab); Assert.Equal(h.E.Stamps[0].Id, h.S.Picked!.Id); h.Key(Key.Tab, ModifierKeys.Shift); Assert.Equal(h.E.Stamps[2].Id, h.S.Picked!.Id);
        ApplicationCommands.Delete.Execute(null, h.S); h.Settle(); Assert.Equal(2, h.E.Stamps.Count); Assert.Null(h.S.Picked);
        ApplicationCommands.Undo.Execute(null, h.S); h.Settle(); Assert.Equal(3, h.E.Stamps.Count);
        // Flipped as in a mirror, seen through; words stay readable
        h.S.Pick(h.E.Stamps[0]); h.S.Flip(true); Assert.Equal((-135.0, true, false), (h.E.Stamps[0].Look.Angle, h.E.Stamps[0].Look.FlipX, h.E.Stamps[0].Look.FlipY));
        h.S.Change(l => l with { Opacity = 0.5 }); Assert.Equal(0.5, h.E.Stamps[0].Look.Opacity);
        h.S.Pick(null); Assert.Null(h.S.Picked);
        // All the way back
        int steps = 0; while (h.E.CanUndo && steps++ < 60) h.E.Undo();
        Assert.Empty(h.E.Stamps);
        while (h.E.CanRedo && steps-- > 0) h.E.Redo();
        Assert.Equal(3, h.E.Stamps.Count); Assert.Equal(0.5, h.E.Stamps[0].Look.Opacity);
    });

    [Fact]
    public void The_menu_of_a_sticker_does_what_it_says() => Ui.Run(() =>
    {
        using var h = new Hand();
        h.Stamp("leaf", h.On("write")); h.Stamp("great", h.On("later"));
        MenuItem Item(string name) => h.Window.StickerMenuShown!.Items.OfType<MenuItem>().Single(m => ((string)m.Header).Replace("_", "") == name);
        void Choose(int which, string name)
        {
            h.S.Pick(h.E.Stamps[which]); h.S.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(h.S)!, 0, System.Windows.Input.Key.Apps) { RoutedEvent = Keyboard.KeyDownEvent }); Ui.Pump();
            var item = Item(name); Assert.True(item.IsEnabled, name);
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); h.Window.StickerMenuShown!.IsOpen = false; h.Settle();
        }
        Choose(0, "Rotate right"); Assert.Equal(90, h.E.Stamps[0].Look.Angle);
        Choose(0, "Rotate left"); Choose(0, "Rotate left"); Assert.Equal(-90, h.E.Stamps[0].Look.Angle);
        Choose(0, "Reset rotation"); Assert.Equal(0, h.E.Stamps[0].Look.Angle);
        Choose(0, "Flip horizontally"); Choose(0, "Flip vertically"); Assert.True(h.E.Stamps[0].Look is { FlipX: true, FlipY: true });
        Choose(0, "Bring to front"); Assert.Equal(["great", "leaf"], h.E.Stamps.Select(s => s.Look.Name));
        Choose(1, "Send to back"); Assert.Equal(["leaf", "great"], h.E.Stamps.Select(s => s.Look.Name));
        Choose(0, "Duplicate"); Assert.Equal(["leaf", "great", "leaf"], h.E.Stamps.Select(s => s.Look.Name));
        Choose(2, "Delete"); Assert.Equal(2, h.E.Stamps.Count);
        h.S.Pick(h.E.Stamps[1]); h.Key(Key.Apps); Assert.False(Item("Flip horizontally").IsEnabled); // words
        h.Window.StickerMenuShown!.IsOpen = false; Ui.Pump();
        Choose(1, "Stamp another"); Assert.Equal("great", h.S.Stamping!.Name); Assert.Null(h.S.Picked);
        h.S.Stop();
    });

    [Fact]
    public void Stamping_ends_when_it_should() => Ui.Run(() =>
    {
        using var h = new Hand();
        var star = Stickers.Of("star")!;
        void Escape() { h.Window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(h.Window)!, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent }); Ui.Pump(); }
        h.S.Stamp(star); Escape(); Assert.Null(h.S.Stamping);
        h.S.Stamp(star); h.Window.Do("sticker"); Assert.Null(h.S.Stamping); Assert.False(h.Window.StickerPicker.IsOpen);
        // Another note, and another side
        h.S.Stamp(star); h.Window.Do("new"); h.Settle(); Assert.Null(h.S.Stamping);
        h.S.Stamp(star); var first = h.S; h.Window.Do("beside"); h.Settle(); Assert.NotSame(first, h.S); Assert.Null(first.Stamping);
        h.S.Stamp(star); h.S.Down(new Point(h.E.View.Left + 100, 100)); Assert.Single(h.E.Stamps); Assert.Empty(first.Editor!.Stamps);
        h.Window.Do("beside"); h.Settle();
        // A note that is only read shows its stickers, and nothing can be done with them
        var n = h.App.Work.NewNote(DocXml.Read("<note v=\"1\"><p><r>words</r></p><sk id=\"a\" n=\"sun\" p=\"0\" by=\"word\" x=\"0\" y=\"0\" w=\"72\" h=\"72\"/></note>"));
        h.Window.Show(n); h.Settle(); h.App.Work.Archive([n]); h.Window.Show(n); h.Settle();
        Assert.True(h.E.IsReadOnly); var box = h.Box(0);
        h.S.Stamp(star); Assert.Null(h.S.Stamping);
        h.Click(Middle(box)); Assert.Null(h.S.Picked);
        Assert.False(h.E.Stamp("star", new Point(200, 200), 0.7)); h.E.RemoveStamp(h.E.Stamps[0]); Assert.Single(h.E.Stamps);
        h.Window.Do("sticker"); Assert.False(h.Window.StickerPicker.IsOpen); Assert.False(h.Named<ToggleButton>("StickerButton").IsChecked);
    });

    [Fact]
    public void Going_back_to_an_older_version_brings_its_stickers() => Ui.Run(() =>
    {
        using var h = new Hand("one line\n\nand two\n\nmore\n\nlast two");
        h.Stamp("star", h.On("two"));
        h.Window.AddSticky(); h.Settle();
        var then = h.E.Read(); var xml = DocXml.Write(then);
        h.S.Pick(h.E.Stamps[0]); h.S.Delete(); h.Stamp("sun", h.On("one"));
        var now = h.Xml;
        h.Window.Page!.Replace(DocXml.Read(xml)); h.Settle();
        Assert.Equal("star", Assert.Single(h.E.Stamps).Look.Name); Assert.Single(h.E.Stickies);
        Near(h.On("two").X, Middle(h.Box(0)).X); Near(h.On("two").Y, Middle(h.Box(0)).Y);
        h.E.Undo(); h.Settle(); Assert.Equal("sun", Assert.Single(h.E.Stamps).Look.Name); Assert.Equal(now, h.Xml);
        h.E.Redo(); h.Settle(); Assert.Equal("star", Assert.Single(h.E.Stamps).Look.Name); Near(h.On("two").X, Middle(h.Box(0)).X);
    });

    [Theory, InlineData(1), InlineData(2), InlineData(3), InlineData(4)]
    public void Any_order_of_changes_can_be_undone(int seed) => Ui.Run(() =>
    {
        using var h = new Hand(Long + Table + "\n\nmore\n\nand the last");
        var random = new Random(seed);
        var names = Stickers.Topics.SelectMany(g => g.Stickers).Select(s => s.Name).ToList();
        var steps = new List<string> { h.Xml };
        Point Any() => new(random.Next((int)h.E.View.Left + 20, (int)h.E.View.Right - 20), random.Next(5, (int)h.E.View.Bottom - 40));
        for (int i = 0; i < 45; i++)
        {
            var one = h.E.Stamps.Count > 0 ? h.E.Stamps[random.Next(h.E.Stamps.Count)] : null;
            switch (random.Next(9))
            {
                case 0 or 1: h.E.Stamp(names[random.Next(names.Count)], Any(), 0.6); break;
                case 2: if (one != null) h.E.PutStamp(one, new Rect(Any(), new Size(60, 60))); break;
                case 3: if (one != null) h.E.ChangeStamp(one, l => l with { Angle = random.Next(-170, 170) }); break;
                case 4: if (one != null) h.E.RemoveStamp(one); break;
                case 5: if (one != null) h.E.LiftStamp(one, random.Next(2) == 0); break;
                case 6: h.E.CaretPosition = h.E.GetPositionFromPoint(Any(), true)!; h.E.BeginChange(); h.E.CaretPosition.InsertTextInRun("w" + i + " "); h.E.EndChange(); break;
                case 7: if (h.E.GetPositionFromPoint(Any(), true) is { Paragraph: { Parent: FlowDocument } } at) h.Enter(at); break;
                case 8: var ps = h.E.Document.Blocks.OfType<Paragraph>().ToList(); if (ps.Count > 3) { var p = ps[random.Next(ps.Count)]; h.E.BeginChange(); h.E.Document.Blocks.Remove(p); h.E.EndChange(); } break;
            }
            h.E.UpdateLayout();
            var xml = h.Xml;
            Assert.Equal(h.E.Stamps.Count, h.E.Stamps.Select(s => s.Id).Distinct().Count());
            Assert.All(h.E.Stamps, s => Assert.True(h.E.BoxOf(s) != null));
            if (xml != steps[^1]) steps.Add(xml);
        }
        Assert.True(steps.Count > 25);
        // Every step back is one that was there, in the same order
        int at2 = steps.Count - 1;
        for (int n = 0; h.E.CanUndo && n < 200; n++) { h.E.Undo(); h.E.UpdateLayout(); var xml = h.Xml; if (xml != steps[at2]) { at2--; Assert.Equal(steps[at2], xml); } }
        Assert.Equal(0, at2);
        for (int n = 0; h.E.CanRedo && n < 200; n++) { h.E.Redo(); h.E.UpdateLayout(); var xml = h.Xml; if (xml != steps[at2]) { at2++; Assert.Equal(steps[at2], xml); } }
        Assert.Equal(steps.Count - 1, at2);
    });

    [Fact]
    public void Undoing_one_does_not_make_the_note_jump() => Ui.Run(() =>
    {
        using var h = new Hand(string.Join("\n\n", Enumerable.Range(1, 80).Select(i => $"line number{i}")));
        h.E.CaretPosition = h.E.Document.ContentStart; h.Settle();
        h.E.ScrollToVerticalOffset(1200); h.Settle();
        double down = h.E.VerticalOffset;
        h.Stamp("star", new Point(h.E.View.Left + 300, 200)); Near(down, h.E.VerticalOffset);
        h.E.Undo(); h.Settle(); Near(down, h.E.VerticalOffset); Assert.Empty(h.E.Stamps);
        h.E.Redo(); h.Settle(); Near(down, h.E.VerticalOffset);
        // Where one was written last stays, as long as it can be seen
        var at = h.E.GetPositionFromPoint(new Point(h.E.View.Left + 60, 300), true)!; h.E.CaretPosition = at;
        h.Stamp("sun", new Point(h.E.View.Left + 300, 100)); Assert.Equal(0, h.E.CaretPosition.CompareTo(at));
    });

    [Fact]
    public void Saving_while_a_note_gets_another_look_loses_nothing() => Ui.Run(() =>
    {
        using var h = new Hand("one line\n\nand two\n\nmore\n\nlast two");
        var n = h.Window.Page!.Note;
        h.Stamp("star", h.On("last"));
        h.Window.AddSticky(); h.Settle(); h.Window.SaveEverything();
        var xml = h.Xml;
        Assert.Equal(xml, h.App.Store.LoadDoc(n.Id));
        // Windows says that another window is the active one now, just as the note is being put in again
        int times = 0;
        void Now() { times++; Assert.True(h.E.IsLoading); h.App.Work.SaveAll(); }
        h.E.StickiesChanged += Now; h.E.TextChanged += (_, _) => { if (h.E.IsLoading) h.App.Work.SaveAll(); };
        h.E.SetLook(h.E.Look with { Size = 14 });
        h.E.StickiesChanged -= Now;
        Assert.True(times > 0); Assert.False(h.E.IsLoading);
        Assert.Equal(xml, h.App.Store.LoadDoc(n.Id));
        h.Settle(); h.Window.SaveEverything();
        Assert.Equal(xml, h.App.Store.LoadDoc(n.Id)); Assert.Equal(xml, h.Xml); Assert.False(h.Window.Page!.IsDirty);
    });

    // ---- The real mouse -------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_real_mouse_stamps_and_drags() => Ui.Run(() =>
    {
        using var h = new Hand();
        (h.S.MouseAt, h.S.Held, h.S.IsDown) = (Mouse.GetPosition, () => ModifierKeys.None, () => Mouse.LeftButton == MouseButtonState.Pressed);
        using var mouse = new FolderTests.TestMouse(h.Window);
        var list = (ListBox)h.Window.FindName("NoteList");
        void To(FrameworkElement over, Point p) { var at = over.TranslatePoint(p, list); mouse.Move(at.X, at.Y); }
        void Click(FrameworkElement over, Point p) { To(over, p); mouse.Down(); mouse.Up(); h.Settle(); }
        void Drag(Point from, Point to) { To(h.S, from); mouse.Down(); for (int i = 1; i <= 5; i++) To(h.S, from + (to - from) * i / 5); mouse.Up(); h.Settle(); }
        // The mouse reaches the text as long as nothing is stamped
        Click(h.S, h.On("write")); Assert.Empty(h.E.Stamps); Assert.NotEqual(0, h.E.CaretPosition.CompareTo(h.E.Document.ContentStart));
        h.S.Stamp(Stickers.Of("star")!); h.Settle();
        Click(h.S, h.On("write")); Click(h.S, h.On("later"));
        Assert.Equal(2, h.E.Stamps.Count);
        // The bar below ends it, and a click on it stamps nothing
        var done = LogicalTreeHelper.GetChildren(((Border)h.S.HintBar).Child).OfType<Button>().Single(b => (string)b.Content == "Done");
        Click(done, new Point(10, 10)); Assert.Null(h.S.Stamping); Assert.Equal(2, h.E.Stamps.Count);
        // Dragged; a click beside it is for the text again, and lets go of it
        var to = h.On("below") + new Vector(200, 0);
        Drag(Middle(h.Box(0)), to); Near(to.X, Middle(h.Box(0)).X, 2); Near(to.Y, Middle(h.Box(0)).Y, 2); Assert.NotNull(h.S.Picked);
        Click(h.S, h.On("tent"));
        Assert.Equal("tent", new TextRange(h.E.CaretPosition.Paragraph!.ContentStart, h.E.CaretPosition.Paragraph.ContentEnd).Text);
        h.S.Pick(null);
        // On the line of a table it is the sticker that is meant, and the line again beside it
        static IEnumerable<TableCell> Cells(NoteEditor e) => CellRoom.Tables(e.Document.Blocks).First().RowGroups[0].Rows[0].Cells;
        h.S.Pick(null); h.Settle();
        var second = Cells(h.E).ElementAt(1); var words = second.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetCharacterRect(LogicalDirection.Forward);
        var line = new Point(words.Left - 7.5, (words.Top + words.Bottom) / 2); var sheet = h.E.TranslatePoint(line, h.S);
        Assert.NotNull(h.E.TableLineAt(line));
        h.S.Stamp(Stickers.Of("star")!); h.Settle(); Click(h.S, sheet); h.S.Stop(); h.Settle();
        Assert.Equal(3, h.E.Stamps.Count); h.S.Pick(null); var written = DocXml.Write(h.E.Read()); string? Widths() => NoteStyles.GetColumnWidths(CellRoom.Tables(h.E.Document.Blocks).First()); var widths = Widths();
        Drag(sheet, sheet + new Vector(60, 60)); Assert.NotEqual(written, DocXml.Write(h.E.Read())); Assert.Equal(widths, Widths());
        Ui.Wait(700); // or it counts as a double-click
        h.S.Pick(null); h.Settle(); Drag(sheet, sheet + new Vector(-30, 0)); Assert.NotEqual(widths, Widths());
        h.E.Undo(); h.E.Undo(); h.E.Undo(); h.Settle(); Assert.Equal((2, widths), (h.E.Stamps.Count, Widths()));
        // The right button: its menu on a sticker, and the end of stamping
        To(h.S, Middle(h.Box(1))); mouse.RightClick(); Ui.Pump();
        Assert.NotNull(h.S.Picked); Assert.True(h.Window.StickerMenuShown is { IsOpen: true }); h.Window.StickerMenuShown!.IsOpen = false; Ui.Pump();
        h.S.Stamp(Stickers.Of("sun")!); h.Settle(); To(h.S, h.On("tent")); mouse.RightClick(); Ui.Pump(); Assert.Null(h.S.Stamping); Assert.Equal(2, h.E.Stamps.Count);
        // The wheel goes on to the note
        h.Window.Height = 320; h.Settle(); h.S.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = Mouse.MouseWheelEvent }); h.Settle(); Assert.True(h.E.VerticalOffset > 0);
    });

    // ---- On paper and in files ----------------------------------------------------------------------------------------------------

    // The part of a page that has the red of the heart in it
    private static Rect RedOn(NotePages pages, int number)
    {
        using var page = pages.GetPage(number);
        var b = new RenderTargetBitmap((int)page.Size.Width, (int)page.Size.Height, 96, 96, PixelFormats.Pbgra32); b.Render(page.Visual);
        var dots = new byte[b.PixelWidth * b.PixelHeight * 4]; b.CopyPixels(dots, b.PixelWidth * 4, 0);
        var red = Rect.Empty;
        for (int y = 0; y < b.PixelHeight; y++) for (int x = 0; x < b.PixelWidth; x++) { int i = (y * b.PixelWidth + x) * 4; if (dots[i + 2] > 200 && dots[i + 1] < 110 && dots[i] < 130) red.Union(new Rect(x, y, 1, 1)); }
        return red;
    }

    [Fact]
    public void On_paper_a_sticker_is_at_its_word_on_the_right_page() => Ui.Run(() =>
    {
        var images = new FakeImages();
        var doc = NoteDoc.FromText(string.Join("\n", Enumerable.Range(1, 90).Select(i => $"line {i} with words")));
        Stamp Heart(int paragraph, int at, bool word, double x) => new() { Name = "heart", Paragraph = paragraph, At = at, ByWord = word, X = x, Below = -20, Width = 60, Height = 60 };
        NotePages Pages(double scale = 1) => new(doc, "t", NoteLook.Default, images, PageSetup.Original, PageSetup.Original.Sheet, new PrintSetup(Scale: scale));
        int bare = Pages().PageCount; Assert.True(bare > 1);
        doc.Stamps.Add(Heart(4, 7, true, 0)); // on "with" in line 5
        var pages = Pages(); Assert.Equal(bare, pages.PageCount);
        var red = RedOn(pages, 0); Assert.True(RedOn(pages, 1).IsEmpty);
        double left = PageSetup.Original.Left * NoteLook.PxPerPt;
        Assert.InRange(red.X, left + 30, left + 60); Assert.InRange(red.Width, 45, 56);
        // Smaller text, smaller sticker
        Near(red.Width * 0.7, RedOn(Pages(0.7), 0).Width, 2);
        // Counted from the edge of the text; on the last page; at the end of a line and on an empty one
        doc.Stamps.Clear(); doc.Stamps.Add(Heart(4, 0, false, 200)); var beside = RedOn(Pages(), 0); Near(red.Y, beside.Y, 1.5); Near(left + 200 + 4, beside.X, 3);
        doc.Stamps.Clear(); doc.Stamps.Add(Heart(88, 0, false, 200)); pages = Pages(); Assert.True(RedOn(pages, 0).IsEmpty); Assert.False(RedOn(pages, pages.PageCount - 1).IsEmpty);
        doc.Stamps.Clear(); doc.Stamps.Add(Heart(4, 500, true, 0)); Near(red.Y, RedOn(Pages(), 0).Y, 1.5); Assert.True(RedOn(Pages(), 0).X > red.X + 40);
        doc = NoteDoc.FromText("a\n\nb"); doc.Stamps.Add(Heart(1, 0, false, 100)); Assert.False(RedOn(Pages(), 0).IsEmpty);
        // Never beside the sheet
        doc.Stamps.Clear(); doc.Stamps.Add(Heart(0, 0, false, 5000)); doc.Stamps.Add(Heart(0, 0, false, -900) with { Below = 90_000 }); red = RedOn(Pages(), 0); Assert.InRange(red.Width, 740, PageSetup.Original.Sheet.Width); Assert.True(red.Height > 800);
        // The page breaks that the note shows are the same with them
        Assert.Equal(new NotePages(new NoteDoc(doc.Blocks), "t", NoteLook.Default, images, PageSetup.Original, PageSetup.Original.Sheet, new PrintSetup(), draws: false).Starts(), new NotePages(doc, "t", NoteLook.Default, images, PageSetup.Original, PageSetup.Original.Sheet, new PrintSetup(), draws: false).Starts());
    });

    [Fact]
    public void Files_get_their_stickers() => Ui.Run(() =>
    {
        using var temp = new TempFolder();
        var images = new FakeImages();
        var doc = MarkdownParser.Parse("# Title\n\nfirst words here\n\n```\ncode\n```\n\n---\n\n- item" + Table);
        doc.Blocks.Insert(0, new SpaceBlock { Space = new Space { Height = 80, Items = [new() { Kind = SpaceKind.Box, Width = 50, Height = 50, Fill = "#00AA00" }] } });
        var paras = NoteDoc.Paras(doc.Blocks).ToList();
        for (int i = 0; i < paras.Count; i++) doc.Stamps.Add(new Stamp { Name = i == 0 ? "heart" : "great", Paragraph = i, At = i == 0 ? 2 : 0, ByWord = i % 2 == 0, X = 5 + i, Below = -3, Width = 60, Height = 24, Angle = i == 0 ? 30 : 0, Opacity = i == 1 ? 0.5 : 1 });
        doc.Stickies.Add(new Sticky { Text = "on a post-it" });
        var before = DocXml.Write(doc);
        foreach (var ext in new[] { ".txt", ".md", ".html", ".rtf", ".docx", ".pdf" }) Exporter.Save(doc, "t", temp["n" + ext], NoteLook.Default, images);
        Assert.Equal(before, DocXml.Write(doc)); // the note isn't changed by that
        // Each one over the text of the web page, whatever it is on; read again they are left out, and the words are whole
        var html = File.ReadAllText(temp["n.html"]);
        int Count(string text, string part) => text.Split(part).Length - 1;
        Assert.Equal(paras.Count, Count(html, "class=\"sticker\""));
        Assert.Contains("alt=\"Heart\"", html); Assert.Contains("position:absolute", html);
        var again = HtmlParser.Parse(html, new FakeImages());
        Assert.Contains("first words here", PlainText.Write(again)); Assert.Contains("Title", PlainText.Write(again)); Assert.Contains("code", PlainText.Write(again));
        Assert.Single(again.Images()); // the picture space
        // Word: all of them float over the text, and every part is sound
        using (var zip = ZipFile.OpenRead(temp["n.docx"]))
        {
            using var s = zip.GetEntry("word/document.xml")!.Open();
            var body = XDocument.Load(s);
            XNamespace wp = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
            var over = body.Descendants(wp + "anchor").ToList();
            Assert.Equal(paras.Count, over.Count);
            Assert.Equal(["character", "column"], over.Select(a => a.Element(wp + "positionH")!.Attribute("relativeFrom")!.Value).Distinct());
            Assert.Equal(over.Count + 1, body.Descendants(wp + "docPr").Select(p => p.Attribute("id")!.Value).Distinct().Count());
            Assert.Equal(paras.Count + 1, zip.Entries.Count(e => e.FullName.StartsWith("word/media/")));
        }
        // The others have the words, and say in the window that the stickers are left out
        Assert.DoesNotContain("sticker", File.ReadAllText(temp["n.md"]), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("first words here", File.ReadAllText(temp["n.txt"]));
        Assert.Equal([false, false, true, true, true], new[] { ".txt", ".rtf", ".html", ".docx", ".pdf" }.Select(e => Exporter.TakesStickers("n" + e)));
        Assert.StartsWith("%PDF", File.ReadAllText(temp["n.pdf"])[..8]);
        // One without text, and one whose place is gone
        var bare = new NoteDoc(); bare.Stamps.Add(new Stamp { Name = "sun", Width = 50, Height = 50, Paragraph = 9, At = 9 });
        foreach (var ext in new[] { ".html", ".docx", ".pdf", ".txt" }) Exporter.Save(bare, "t", temp["b" + ext], NoteLook.Default, images);
        Assert.Contains("class=\"sticker\"", File.ReadAllText(temp["b.html"]));
    });

    [Fact]
    public void Into_the_text_they_come_at_their_places()
    {
        var doc = NoteDoc.FromText("one two three\nlast");
        Stamp At(int paragraph, int at, string name) => new() { Name = name, Paragraph = paragraph, At = at, Width = 10, Height = 10 };
        foreach (var s in new[] { At(0, 4, "sun"), At(0, 0, "star"), At(0, 4, "leaf"), At(0, 13, "paw"), At(1, 99, "gift"), At(7, 0, "fire") }) doc.Stamps.Add(s);
        var made = Stamp.IntoText(doc);
        string Said(NoteBlock b) => string.Concat(((Para)b).Inlines.Select(i => i switch { TextInline t => t.Text, StampInline s => $"<{s.Stamp.Name}>", _ => "?" }));
        Assert.Equal("<star>one <sun><leaf>two three<paw>", Said(made.Blocks[0]));
        Assert.Equal("<fire>last<gift>", Said(made.Blocks[1]));
        Assert.Equal("one two three\nlast", PlainText.Write(made));
        Assert.Equal("one two three", Said(doc.Blocks[0]));
        doc.Stamps.Clear(); Assert.Same(doc, Stamp.IntoText(doc));
    }
}
