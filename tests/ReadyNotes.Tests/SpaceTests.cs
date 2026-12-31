using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Editing;
using ReadyNotes.Services;
using ReadyNotes.Views;

namespace ReadyNotes.Tests;

/// <summary>Picture spaces: what they hold, how they are drawn, and what the mouse, the keys and the toolbar do in them.</summary>
public class SpaceTests
{
    // Black and white stripes, two dots wide each
    private static byte[] Stripes(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++) for (int c = 0; c < 4; c++) pixels[(y * width + x) * 4 + c] = (byte)(c == 3 || x / 2 % 2 == 0 ? 255 : 0);
        return DocReader.Png(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4));
    }

    internal static byte[] Plain(int width, int height, byte shade = 120)
    {
        var pixels = Enumerable.Repeat(shade, width * height * 4).ToArray();
        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        return DocReader.Png(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4));
    }

    private static SpaceItem Item(SpaceKind kind, double x, double y, double w, double h) => new() { Kind = kind, X = x, Y = y, Width = w, Height = h, Color = "#FF0000", Thick = 2 };
    private static void Near(double wanted, double got, double by = 0.6) => Assert.True(Math.Abs(wanted - got) <= by, $"{got} isn't near {wanted}");
    private static void Near(Rect wanted, Rect got, double by = 0.6) => Assert.True(Math.Abs(wanted.X - got.X) <= by && Math.Abs(wanted.Y - got.Y) <= by && Math.Abs(wanted.Width - got.Width) <= by && Math.Abs(wanted.Height - got.Height) <= by, $"{got} isn't near {wanted}");

    // ---- What a space holds -----------------------------------------------------------------------------------------------

    [Fact]
    public void Everything_in_a_space_is_kept()
    {
        var space = new Space
        {
            Height = 321.5, Width = 600, Fill = "#D3E6FB",
            Items =
            [
                new() { Kind = SpaceKind.Picture, Id = "0a1b2c", X = -3.25, Y = 4, Width = 300, Height = 200, Angle = 33.5, FlipX = true, Crop = new Crop(0.1, 0.2, 0.05, 0), Color = "#112233", Thick = 4, Opacity = 0.75 },
                new() { Kind = SpaceKind.Text, X = 5, Y = 6, Width = 100, Height = 40, Text = "two\nlines & <signs>  \"here\"\t", Size = 14, Bold = true, Italic = true, Align = ParaAlign.Center, Fill = "#40FFC800" },
                new() { Kind = SpaceKind.Arrow, X = 50, Y = 60, Width = -30, Height = -20, Color = "#E5484D", Thick = 3 },
                SpaceItem.Drawn(SpaceKind.Pen, [new(1, 1), new(20, 5), new(11, 21)]) with { Color = "#00FF00", Thick = 2, FlipY = true },
                new() { Kind = SpaceKind.Step, X = 1, Y = 2, Width = 30, Height = 30, Text = "7", Color = "#E5484D" },
                new() { Kind = SpaceKind.Sticker, X = 11, Y = 12, Width = 72, Height = 72, Angle = -15, FlipX = true, Text = "heart" },
            ],
        };
        var doc = new NoteDoc([new Para(), new SpaceBlock { Space = space }]);
        var back = Assert.Single(DocXml.Read(DocXml.Write(doc)).Blocks.OfType<SpaceBlock>()).Space;
        Assert.Equal(space.Items, back.Items);
        Assert.Equal((321.5, 600d, "#D3E6FB"), (back.Height, back.Width, back.Fill));
        Assert.DoesNotContain("heart", PlainText.Write(doc)); // the name of a sticker isn't something that was written
        Assert.Contains("two\nlines & <signs>", PlainText.Write(doc)); // so the search finds it
        Assert.Contains("[picture]", MarkdownWriter.Write(doc));
    }

    [Fact]
    public void A_damaged_space_can_still_be_shown()
    {
        var doc = DocXml.Read("""<note v="1"><sp h="NaN" w="-5" c="red"><img w="0" h="1e99" a="1e300" ul="0.9" ur="0.9" o="7"/><sh k="Nothing"/><sh k="Oval" x="oops" w="50" h="20" c="#GGG" t="-4"/><what/></sp></note>""");
        var s = Assert.Single(doc.Blocks.OfType<SpaceBlock>()).Space;
        Assert.Equal((Space.UsualHeight, 0d, null), (s.Height, s.Width, s.Fill));
        Assert.Equal([SpaceKind.Picture, SpaceKind.Oval], s.Items.Select(i => i.Kind));
        Assert.All(s.Items, i => Assert.True(i.Width >= SpaceItem.Least && i.Height is >= SpaceItem.Least and <= SpaceItem.Most && i.Crop.IsNone && i.Opacity <= 1 && i.Color == null && i.Thick == 0));
        Assert.Empty(Space.Read("not xml at all").Items);
        Ui.Run(() => Assert.True(SpaceArt.Flat(s with { Items = [.. s.Items.Select(i => i with { Height = Math.Min(i.Height, 200) })] }, new FakeImages(), 300, true, 1).PixelWidth == 300));
    }

    [Fact]
    public void Pieces_turn_and_flip_as_they_should()
    {
        var p = Item(SpaceKind.Picture, 10, 20, 100, 40);
        Near(new Rect(40, -10, 40, 100), p.Turned(90, p.Middle).Bounds);
        Near(p.Bounds, p.Turned(90, p.Middle).Turned(-90, p.Middle).Bounds, 0.001);
        Assert.Equal(180, p.Turned(180, p.Middle).Angle);
        Assert.Equal(-90, p.Turned(270, p.Middle).Angle);
        // In a mirror something that leans right leans left
        var leans = p with { Angle = 30 };
        var seen = leans.Mirrored(true, leans.Middle.X);
        Assert.Equal((-30d, true, false), (seen.Angle, seen.FlipX, seen.FlipY));
        Assert.Equal((30d, false), (seen.Mirrored(true, leans.Middle.X).Angle, seen.Mirrored(true, leans.Middle.X).FlipX));
        // Words stay readable
        var words = (leans with { Kind = SpaceKind.Text }).Mirrored(true, 0);
        Assert.Equal((-30d, false), (words.Angle, words.FlipX));
        var line = Item(SpaceKind.Line, 0, 0, 10, 20);
        Assert.Equal((-10d, 20d), (line.Mirrored(true, 0).Width, line.Mirrored(true, 0).Height));
        Near(new Rect(-20, 0, 20, 10), line.Turned(90, new Point(0, 0)).Bounds);
        // A place on a piece and back
        var at = leans.Outside(leans.Inside(new Point(3, 4)));
        Near(3, at.X, 0.001); Near(4, at.Y, 0.001);
    }

    [Fact]
    public void A_smaller_space_cuts_nothing_off()
    {
        var s = new Space { Height = 300, Items = [Item(SpaceKind.Box, 10, 50, 100, 60), Item(SpaceKind.Oval, 200, 180, 50, 40)] };
        // There is room below: nothing moves
        Assert.Equal(s.Items, s.Resized(230, false).Items);
        Assert.Equal(s.Items, s.Resized(500, false).Items);
        // Then everything moves up
        var up = s.Resized(180, false);
        Near(10, up.Items[0].Y); Near(140, up.Items[1].Y);
        // And only then gets smaller, all by the same
        var small = s.Resized(85, false);
        Near(0, small.Items[0].Y); Near(85, small.Items[1].Bounds.Bottom); Near(50, small.Items[0].Width); Near(1, small.Items[0].Thick, 0.01);
        // From the top the distance to the lower edge stays
        Near(250, s.Resized(500, true).Items[0].Y);
        Near(20, s.Resized(270, true).Items[0].Y);
        Near(0, s.Resized(200, true).Items[0].Y);
        Assert.Equal(Space.LeastHeight, s.Resized(-50, true).Height);
        Assert.Equal(Space.MostHeight, (s with { Items = [] }).Resized(1e9, false).Height);
    }

    [Fact]
    public void What_lies_on_a_picture_goes_along_with_it()
    {
        var p = Item(SpaceKind.Picture, 100, 100, 200, 100);
        var s = new Space { Height = 500, Items = [p, Item(SpaceKind.Blur, 110, 110, 40, 20) with { Color = null, Thick = 9 }, Item(SpaceKind.Arrow, 20, 20, 130, 130), Item(SpaceKind.Text, 400, 20, 50, 20)] };
        Assert.Equal([-1, 0, 0, -1], Enumerable.Range(0, 4).Select(s.HostOf));
        // Moved
        var moved = s.CarryTo(s.With(0, p.Moved(30, -10)));
        Near(new Rect(140, 100, 40, 20), moved.Items[1].Bounds, 0.01); Near(50, moved.Items[2].X, 0.01); Assert.Equal(s.Items[3], moved.Items[3]);
        // Half as large, a quarter turned, flipped: always on the same part of the picture
        var half = s.CarryTo(s.With(0, p.Scaled(0.5, p.Box.TopLeft)));
        Near(new Rect(105, 105, 20, 10), half.Items[1].Bounds, 0.01); Assert.Equal(9, half.Items[1].Thick);
        var turned = s.CarryTo(s.With(0, p.Turned(90, p.Middle)));
        Near(new Rect(220, 60, 20, 40), turned.Items[1].Bounds, 0.01); Assert.Equal(90, turned.Items[1].Angle);
        var flipped = s.CarryTo(s.With(0, p.Mirrored(true, p.Middle.X)));
        Near(new Rect(250, 110, 40, 20), flipped.Items[1].Bounds, 0.01); Near(-130, flipped.Items[2].Width, 0.01);
        var both = turned.CarryTo(turned.With(0, turned.Items[0].Mirrored(false, 77).Moved(3, 4)));
        Near(turned.Items[1].Bounds.Height, both.Items[1].Bounds.Height, 0.01);
        Near(s.Items[1].Bounds, turned.CarryTo(turned.With(0, p)).Items[1].Bounds, 0.01); // and back
        // Cropping moves nothing
        var cropped = s.CarryTo(s.With(0, p with { X = 150, Width = 150, Crop = new Crop(0.25, 0, 0, 0) }));
        Near(s.Items[1].Bounds, cropped.Items[1].Bounds, 0.01);
        // What was moved itself stays where it was put
        var own = s.With(0, p.Moved(5, 5)).With(1, s.Items[1].Moved(5, 5));
        Assert.Equal(own.Items[1], s.CarryTo(own).Items[1]);
    }

    [Fact]
    public void More_pictures_go_beside_or_below()
    {
        var s = Space.Around(Item(SpaceKind.Picture, 0, 0, 300, 200), 800);
        Assert.Equal((200d, 300d), (s.Height, s.Width));
        s = s.Adding(Item(SpaceKind.Picture, 0, 0, 400, 400), 800); // as high as the one beside it
        Near(new Rect(312, 0, 200, 200), s.Items[1].Bounds);
        Assert.Equal(200, s.Height);
        s = s.Adding(Item(SpaceKind.Picture, 0, 0, 800, 200), 800); // it would be too small there
        s = s.Adding(Item(SpaceKind.Picture, 0, 0, 640, 300), 800);
        Assert.Equal(0, s.Items[3].X);
        Assert.True(s.Items[3].Y > 200 && s.Height >= s.Items[3].Bounds.Bottom - 0.01);
        Assert.All(s.Items, i => Assert.True(i.Bounds.Right <= 800.01));
        // One that is larger than the note becomes as wide as that; one that was held upright stands upright
        Assert.Equal(Space.UsualWidth, Space.Around(Item(SpaceKind.Picture, 0, 0, 5000, 100), 2000).Items[0].Width);
        Near(new Rect(0, 0, 100, 300), Space.Around(Item(SpaceKind.Picture, 0, 0, 300, 100) with { Angle = 90 }, 400).Items[0].Bounds);
    }

    // ---- How it is drawn ------------------------------------------------------------------------------------------------------

    private static (byte Least, byte Most) Shades(BitmapSource picture, Int32Rect part)
    {
        var pixels = new byte[part.Width * part.Height * 4];
        picture.CopyPixels(part, pixels, part.Width * 4, 0);
        var greens = pixels.Where((_, i) => i % 4 == 1).ToList();
        return (greens.Min(), greens.Max());
    }

    [Theory, InlineData(SpaceKind.Blur, 0), InlineData(SpaceKind.Pixels, 0), InlineData(SpaceKind.Blur, 45)]
    public void What_is_blurred_cannot_be_read_any_more(SpaceKind kind, double angle) => Ui.Run(() =>
    {
        var images = new FakeImages();
        var photo = new SpaceItem { Kind = SpaceKind.Picture, Id = images.Add(Stripes(300, 200)), Width = 300, Height = 200 };
        var space = new Space { Height = 200, Width = 300, Items = [photo, new() { Kind = kind, X = 100, Y = 60, Width = 80, Height = 80, Thick = 10, Angle = angle }, Item(SpaceKind.Box, 130, 90, 20, 20) with { Fill = "#00FF00", Color = null }] };
        var sharp = SpaceArt.Flat(space with { Items = [photo] }, images, 300, false, 1);
        Assert.Equal((0, 255), Shades(sharp, new Int32Rect(110, 95, 12, 12)));
        var flat = SpaceArt.Flat(space, images, 300, false, 1);
        var (least, most) = Shades(flat, new Int32Rect(110, 95, 12, 12));
        Assert.True(most - least < 60, $"{least} to {most}");
        Assert.Equal((0, 255), Shades(flat, new Int32Rect(20, 95, 30, 12))); // beside it all is as before
        Assert.Equal((255, 255), Shades(flat, new Int32Rect(135, 95, 10, 10))); // and what lies on it stays sharp
    });

    [Fact]
    public void Every_kind_is_drawn_and_looks_different() => Ui.Run(() =>
    {
        var images = new FakeImages();
        var seen = new HashSet<string>();
        foreach (var kind in Enum.GetValues<SpaceKind>())
        {
            var item = new SpaceItem { Kind = kind, X = 10, Y = 10, Width = 80, Height = 60, Color = "#D02020", Thick = 3, Text = kind == SpaceKind.Step ? "3" : kind == SpaceKind.Sticker ? "heart" : "Words", Size = kind == SpaceKind.Text ? 12 : 0, Points = "0,0 0.5,1 1,0", Id = kind == SpaceKind.Picture ? images.Add(Plain(20, 20)) : "" };
            if (kind == SpaceKind.Marker) item = item with { Thick = 16, Opacity = 0.4 };
            var under = Item(SpaceKind.Diamond, 5, 5, 60, 60);
            var flat = SpaceArt.Flat(new Space { Height = 80, Width = 100, Items = item.Hides ? [under, item] : [item] }, images, 100, false, 1);
            var pixels = new byte[100 * 80 * 4];
            flat.CopyPixels(pixels, 400, 0);
            Assert.True(pixels.Any(p => p != 0), $"{kind} shows nothing");
            Assert.True(seen.Add(Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(pixels))), $"{kind} looks like another one");
        }
        // Cropped, only that part of the picture shows, as large as it was
        var stripes = new SpaceItem { Kind = SpaceKind.Picture, Id = images.Add(Stripes(100, 80)), Width = 50, Height = 80, Crop = new Crop(0.5, 0, 0, 0) };
        Near(new Rect(-50, 0, 100, 80), SpaceArt.Whole(stripes));
    });

    [Fact]
    public void Words_without_a_color_can_be_read_on_every_ground() => Ui.Run(() =>
    {
        var art = new SpaceArt(_ => null, Brushes.Gold, new FontFamily("Segoe UI"));
        var words = new SpaceItem { Kind = SpaceKind.Text, Size = 12, Width = 100, Height = 20 };
        Assert.Equal(Brushes.Gold, art.InkOf(words, null));
        Assert.Equal(Brushes.Black, art.InkOf(words, "#FFFFFF"));
        Assert.Equal(Brushes.White, art.InkOf(words, "#1F2F4A"));
        Assert.Equal(Brushes.Black, art.InkOf(words with { Fill = "#FFF3B0" }, "#1F2F4A"));
        Assert.Equal(Colors.Red, ((SolidColorBrush)art.InkOf(words with { Color = "#FF0000" }, "#FFFFFF")).Color);
    });

    // ---- In the text ------------------------------------------------------------------------------------------------------------

    /// <summary>A note in the window, and a hand for its picture spaces.</summary>
    internal sealed class Hand : IDisposable
    {
        public TestApp App { get; } = new();
        public MainWindow Window => App.Window;
        public NoteEditor E => Window.Page!.Editor;
        public SpaceLayer S => Window.Spaces;
        public SpaceBar Bar => (SpaceBar)S.Bar!;
        public ModifierKeys Keys;
        private Point _at;

        public Hand(string text = "above\nbelow", bool space = true)
        {
            Window.Show(App.Work.NewNote(NoteDoc.FromText(text)));
            Ui.Pump();
            (S.MouseAt, S.Held, S.IsDown) = (e => e == S ? _at : S.TranslatePoint(_at, e), () => Keys, () => true);
            if (!space) return;
            E.CaretPosition = E.AllParagraphs().First().ContentEnd;
            E.InsertImage(Plain(300, 200));
            Ui.Pump();
        }

        /// <summary>A place in the space, in the layer.</summary>
        public Point In(double x, double y) => S.View!.TranslatePoint(new Point(x * S.View.Scale, SpaceArt.Edge + y * S.View.Scale), S);
        public void Press(Point p, int clicks = 1) { _at = p; S.Down(MouseButton.Left, p, clicks); }
        public void To(Point p) { _at = p; S.Drag(p); }
        public void Drag(Point from, Point to, bool drops = true) { Press(from); To(from + (to - from) / 2); To(to); if (drops) S.LetGo(true); }
        public void Drag(double x, double y, double x2, double y2) => Drag(In(x, y), In(x2, y2));
        public void Click(double x, double y, int clicks = 1) { Press(In(x, y), clicks); S.LetGo(true); }
        public void Key(Key key, ModifierKeys keys = ModifierKeys.None)
        {
            Keys = keys;
            S.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(S)!, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
            Keys = ModifierKeys.None;
        }

        public Space Space => Assert.Single(E.Read().Blocks.OfType<SpaceBlock>()).Space;
        public SpaceItem this[int i] => Space.Items[i];
        public ButtonBase Button(string starts) => Bar.Buttons.FirstOrDefault(b => (string)b.ToolTip == starts) ?? Bar.Buttons.Single(b => ((string)b.ToolTip).StartsWith(starts, StringComparison.Ordinal));
        public void Push(string starts) { var b = Button(starts); Assert.True(b.IsEnabled && b.Visibility == Visibility.Visible, starts); b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Ui.Pump(); }
        public void Dispose() => App.Dispose();
    }

    private static string Text(NoteEditor e) => string.Join("|", e.AllParagraphs().Select(p => new TextRange(p.ContentStart, p.ContentEnd).Text));

    [Fact]
    public void A_picture_gets_a_space_as_high_as_it_is_and_as_wide_as_the_note() => Ui.Run(() =>
    {
        using var h = new Hand();
        var view = Assert.Single(h.E.Spaces);
        Assert.Equal((200d, SpaceKind.Picture), (Math.Round(h.Space.Height / 2) * 2, h[0].Kind));
        Near(h.E.TextWidth, view.ActualWidth, 1);
        Near(h.Space.Height + 2 * SpaceArt.Edge, view.ActualHeight, 1);
        Assert.Null(h.Space.Fill); // the background stays that of the note
        // It can be worked with at once, with the toolbar beside it
        Assert.True(h.S.IsActive);
        Assert.Equal([0], h.S.PickedAt);
        Assert.Equal(Visibility.Visible, h.Bar.Visibility);
        // Undone and done again, it is all there
        h.E.Undo();
        Assert.Empty(h.E.Spaces);
        Ui.Pump();
        Assert.False(h.S.IsActive);
        h.E.Redo();
        Ui.Pump();
        view = Assert.Single(h.E.Spaces);
        Assert.NotNull(view.Picture(h[0].Id));
        Near(h.Space.Height + 2 * SpaceArt.Edge, view.ActualHeight, 1);
        // Also when it was deleted with everything around it
        h.E.SelectAll();
        h.E.Selection.Text = "";
        Assert.Empty(h.E.Spaces);
        h.E.Undo();
        Ui.Pump();
        Assert.Single(h.Space.Items);
        Assert.Equal("above|below", Text(h.E));
    });

    [Fact]
    public void Writing_goes_on_beside_a_space_and_deleting_only_picks_it() => Ui.Run(() =>
    {
        using var h = new Hand();
        var block = h.E.Spaces.Single().Block!;
        h.S.Stop();
        h.E.CaretPosition = block.ContentEnd;
        h.E.InsertText("after");
        h.E.CaretPosition = h.E.Spaces.Single().Block!.ContentStart;
        h.E.InsertText("before");
        Assert.Equal("above|before|after|below", Text(h.E));
        // Backspace right below it, Delete right above it
        h.E.CaretPosition = h.E.AllParagraphs().ElementAt(2).ContentStart;
        Assert.True(h.E.Back());
        Assert.True(h.S.IsActive);
        Assert.Single(h.E.Spaces);
        // Right beside it as well, which is where the caret is after Esc
        h.Key(Key.Escape); h.Key(Key.Escape);
        Assert.False(h.S.IsActive);
        Assert.True(h.E.Back());
        Assert.True(h.S.IsActive);
        Assert.Single(h.E.Spaces);
        h.S.Stop();
        h.E.CaretPosition = h.E.AllParagraphs().ElementAt(1).ContentEnd;
        Assert.True(h.E.DeleteBreak());
        Assert.True(h.S.IsActive);
        Assert.Equal("above|before|after|below", Text(h.E));
        // Elsewhere they delete as ever
        h.S.Stop();
        h.E.CaretPosition = h.E.AllParagraphs().ElementAt(1).ContentEnd;
        Assert.False(h.E.Back());
        EditingCommands.Backspace.Execute(null, h.E);
        Assert.Equal("above|befor|after|below", Text(h.E));
        // From the space with the keys
        h.S.Start(h.E.Spaces.Single());
        h.Key(Key.Enter);
        Assert.False(h.S.IsActive);
        h.E.InsertText("new");
        Assert.Equal("above|befor|new|after|below", Text(h.E));
        h.S.Start(h.E.Spaces.Single());
        h.Key(Key.Enter, ModifierKeys.Shift);
        h.E.InsertText("over");
        Assert.Equal("above|befor|over|new|after|below", Text(h.E));
        // An empty line below it goes with Backspace
        h.S.Start(h.E.Spaces.Single());
        h.Key(Key.Enter);
        Assert.Equal("above|befor|over||new|after|below", Text(h.E));
        Assert.True(h.E.Back());
        Assert.Equal("above|befor|over|new|after|below", Text(h.E));
        Assert.Single(h.E.Spaces);
    });

    [Fact]
    public void Several_pictures_at_once_share_a_space_and_files_go_into_the_one_that_is_open() => Ui.Run(() =>
    {
        using var h = new Hand(space: false);
        foreach (var n in new[] { 1, 2, 3 }) File.WriteAllBytes(h.App.Temp[$"{n}.png"], Plain(150 + n, 100, (byte)(n * 40)));
        File.WriteAllText(h.App.Temp["not.png"], "no picture");
        h.Window.BringInFiles([h.App.Temp["1.png"], h.App.Temp["2.png"]]);
        Assert.Equal(2, h.Space.Items.Count);
        Assert.Equal(h[0].Y, h[1].Y);
        h.Window.BringInFiles([h.App.Temp["3.png"]]);
        Assert.Equal(3, h.Space.Items.Count);
        Assert.Equal([2], h.S.PickedAt);
        h.S.Stop();
        h.Window.BringInFiles([h.App.Temp["3.png"]]);
        Assert.Equal(2, h.E.Spaces.Count());
        // An empty one, which goes away with the Delete key
        h.S.Stop();
        h.Window.AddSpace();
        Assert.Equal(3, h.E.Spaces.Count());
        Assert.Empty(h.S.View!.Space.Items);
        h.S.Delete();
        Assert.Equal(2, h.E.Spaces.Count());
        Assert.False(h.S.IsActive);
        // One with something in it doesn't
        h.S.Start(h.E.Spaces.First());
        h.S.Pick();
        h.S.Delete();
        Assert.Equal(2, h.E.Spaces.Count());
    });

    // ---- The mouse ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Pictures_can_be_moved_sized_turned_and_flipped() => Ui.Run(() =>
    {
        using var h = new Hand();
        h.S.SetHeight(400);
        h.Keys = ModifierKeys.Alt; // no snapping
        h.Drag(150, 100, 250, 180);
        h.Keys = ModifierKeys.None;
        Near(new Rect(100, 80, 300, 200), h[0].Bounds, 1.5);
        // One step to undo
        h.E.Undo(); Near(0, h[0].X); h.E.Redo(); Near(100, h[0].X, 1.5);
        // Never out of the space
        h.Drag(200, 200, -900, 5000);
        Near(0, h[0].X); Near(h.Space.Height, h[0].Bounds.Bottom);
        Assert.Equal(400, h.Space.Height);
        // It snaps to the middle of the space
        double middle = h.S.View!.Room / 2;
        h.Drag(150, 300, middle + 3, 203);
        Near(middle, h[0].Middle.X, 0.1); Near(200, h[0].Middle.Y, 0.1);

        // By a corner it keeps its shape, with Shift it doesn't
        var before = h[0];
        h.Drag(h.In(before.X + before.Width, before.Y + before.Height), h.In(before.X + before.Width / 2, before.Y + before.Height / 2));
        Near(before.Width / 2, h[0].Width, 1.5); Near(1.5, h[0].Width / h[0].Height, 0.01); Near(before.X, h[0].X); Near(before.Y, h[0].Y);
        h.Keys = ModifierKeys.Shift;
        var now = h[0];
        h.Drag(h.In(now.X, now.Y), h.In(now.X - 50, now.Y - 10));
        h.Keys = ModifierKeys.None;
        Near(now.Width + 50, h[0].Width, 1.5); Near(now.Height + 10, h[0].Height, 1.5); Near(now.Box.Right, h[0].Box.Right); Near(now.Box.Bottom, h[0].Box.Bottom);

        // Turned by its grip, which is above it
        now = h[0];
        var grip = h.In(now.Middle.X, now.Y) - new Vector(0, 26);
        h.Drag(grip, h.In(now.Middle.X, now.Middle.Y) + new Vector(100, 0));
        Near(90, h[0].Angle, 1);
        Near(now.Middle.X, h[0].Middle.X); Near(now.Middle.Y, h[0].Middle.Y);
        // Turned, the corner that stays still stays there too
        now = h[0];
        Point corner = now.Outside(now.Box.BottomRight), still = now.Outside(now.Box.TopLeft);
        h.Drag(h.In(corner.X, corner.Y), h.In(corner.X - 30, corner.Y + 40));
        var after = h[0].Outside(h[0].Box.TopLeft);
        Near(still.X, after.X, 1); Near(still.Y, after.Y, 1);
        Assert.True(h[0].Width > now.Width + 10);

        h.S.Flip(true);
        Assert.True(h[0].FlipX);
        h.S.Flip(true);
        h.S.Flip(false);
        Assert.Equal((false, true), (h[0].FlipX, h[0].FlipY));
        h.S.Turn(90);
        Near(0, h[0].Angle, 1.1); // upside down it leaned the other way
        h.S.Turn(45);
        h.S.Original();
        Assert.Equal((0d, false), (h[0].Angle, h[0].FlipY));
        Near(300, h[0].Width, 1);
    });

    [Fact]
    public void Esc_puts_back_what_is_held_and_then_steps_out() => Ui.Run(() =>
    {
        using var h = new Hand();
        var xml = h.Space.Xml();
        h.S.SetHeight(300);
        h.Drag(h.In(100, 100), h.In(300, 150), drops: false);
        Assert.True(h.S.IsHolding);
        h.Key(Key.Escape);
        Assert.False(h.S.IsHolding);
        Near(0, h[0].X);
        h.S.Tool = SpaceKind.Oval;
        h.Key(Key.Escape);
        Assert.Null(h.S.Tool);
        h.S.Pick(0);
        h.Key(Key.Escape);
        Assert.Empty(h.S.PickedAt);
        Assert.True(h.S.IsActive);
        h.Key(Key.Escape);
        Assert.False(h.S.IsActive);
        Assert.Equal(h.E, FocusManager.GetFocusedElement(h.Window));
        h.E.Undo();
        Assert.Equal(xml, h.Space.Xml()); // only the height was a change
    });

    [Fact]
    public void Several_are_picked_with_a_frame_or_with_Ctrl_and_move_together() => Ui.Run(() =>
    {
        using var h = new Hand();
        h.S.SetHeight(500);
        h.S.AddPictures([Plain(200, 100, 50)]);
        double x = h[1].X, y = h[1].Y;
        h.S.Pick();
        h.Drag(700, 480, 10, 10);
        Assert.Equal([0, 1], h.S.PickedAt.Order());
        h.Keys = ModifierKeys.Alt;
        h.Drag(100, 100, 150, 160);
        h.Keys = ModifierKeys.None;
        Near(50, h[0].X, 1.5); Near(x + 50, h[1].X, 1.5); Near(y + 60, h[1].Y, 1.5);
        h.Keys = ModifierKeys.Control;
        h.Click(100, 100);
        h.Keys = ModifierKeys.None;
        Assert.Equal([1], h.S.PickedAt);
        // What lies on top
        h.S.Pick(0);
        h.S.Lift(2);
        Assert.Equal(300, Math.Round(h[1].Width));
        Assert.Equal([1], h.S.PickedAt);
        h.S.Lift(-1);
        Assert.Equal(300, Math.Round(h[0].Width));
        h.S.PickAll();
        h.S.Align(false, -1);
        Near(h[0].Y, h[1].Y, 0.01);
        h.S.LineUp();
        Near(0, h[0].Y); Near(h[0].Bounds.Height, h[1].Bounds.Height); Assert.True(h[0].Bounds.Right < h[1].Bounds.Left || h[1].Bounds.Right < h[0].Bounds.Left);
        h.S.FitHeight();
        Near(h[0].Bounds.Height, h.Space.Height, 1);
        h.S.Delete();
        Assert.Empty(h.Space.Items);
    });

    [Fact]
    public void The_bars_make_the_space_higher_and_lower() => Ui.Run(() =>
    {
        using var h = new Hand(string.Join("\n", Enumerable.Range(1, 60).Select(i => $"line {i}")));
        var v = h.S.View!;
        Point Lower() => v.TranslatePoint(new Point(v.BarAt, v.ActualHeight - SpaceArt.Edge / 2), h.S);
        Point Upper() => v.TranslatePoint(new Point(v.BarAt, SpaceArt.Edge / 2), h.S);
        Assert.Equal((1, 2), (v.BarUnder(new Point(v.BarAt, 4)), v.BarUnder(new Point(v.BarAt, v.ActualHeight - 4))));
        double height = h.Space.Height;
        var from = Lower();
        h.Drag(from, from + new Vector(0, 80));
        Near(height + 80, h.Space.Height, 1);
        Near(height + 80 + 2 * SpaceArt.Edge, v.ActualHeight, 1);
        Near(0, h[0].Y); // the picture stays where it was
        h.E.Undo();
        Near(height, h.Space.Height, 0.1); // one step
        h.E.Redo();
        // Dragged up at its upper edge it gets room above the picture, and what is below stays where it is as far as the note can scroll
        h.E.ScrollToVerticalOffset(200);
        h.E.CaretPosition = h.E.AllParagraphs().ElementAt(30).ContentStart;
        h.S.Stop();
        h.E.CaretPosition = h.E.AllParagraphs().ElementAt(30).ContentEnd;
        h.E.InsertImage(Plain(200, 100));
        Ui.Pump();
        v = h.S.View!;
        h.E.ScrollToVerticalOffset(h.E.VerticalOffset + v.TranslatePoint(default, h.E).Y - 200);
        h.E.UpdateLayout();
        Space Now() => v.Space;
        double was = Now().Height, bottom = v.TranslatePoint(new Point(0, v.ActualHeight), h.E).Y;
        from = Upper();
        h.Drag(from, from - new Vector(0, 60));
        Near(was + 60, Now().Height, 1);
        Near(60, Now().Items[0].Y, 1);
        Near(bottom, v.TranslatePoint(new Point(0, v.ActualHeight), h.E).Y, 1.5);
        // And lower again: first the room goes, then the picture gets smaller
        from = Upper();
        h.Drag(from, from + new Vector(0, 60));
        Near(was, Now().Height, 1); Near(0, Now().Items[0].Y, 1); Near(200, Now().Items[0].Width, 1);
        from = Lower();
        h.Drag(from, from - new Vector(0, 50));
        Near(was - 50, Now().Height, 1); Near(Now().Height, Now().Items[0].Bounds.Bottom, 1); Assert.True(Now().Items[0].Width < 120);
    });

    [Fact]
    public void A_blurred_spot_stays_on_what_it_hides() => Ui.Run(() =>
    {
        using var h = new Hand();
        h.S.SetHeight(500);
        h.S.Tool = SpaceKind.Blur; h.Drag(100, 100, 180, 140);
        h.S.Pick(0);
        h.Keys = ModifierKeys.Alt;
        h.Drag(30, 30, 80, 60);
        Near(new Rect(150, 130, 80, 40), h[1].Bounds, 2);
        h.Keys = ModifierKeys.None;
        h.Key(Key.Right);
        Near(151, h[1].X, 2);
        h.S.Turn(90);
        Near(40, h[1].Bounds.Width, 1);
        Assert.True(h[0].Bounds.Contains(h[1].Bounds));
        h.E.Undo(); // the picture and what is on it in one step
        Near(80, h[1].Bounds.Width, 1);
        // Not when it is switched off
        h.S.Carries = false;
        var was = h[1];
        h.S.Pick(0);
        h.Key(Key.Right);
        Assert.Equal(was, h[1]);
        // By itself it can always be moved
        h.S.Carries = true;
        h.Drag(was.Middle.X, was.Middle.Y, was.Middle.X, was.Middle.Y - 40);
        Assert.True(h[1].Y < was.Y - 20);
    });

    [Fact]
    public void Shapes_lines_and_drawings_are_made_with_the_mouse() => Ui.Run(() =>
    {
        using var h = new Hand();
        h.S.SetHeight(400);
        foreach (var kind in new[] { SpaceKind.Box, SpaceKind.Round, SpaceKind.Oval, SpaceKind.Triangle, SpaceKind.Diamond, SpaceKind.Star, SpaceKind.Bubble, SpaceKind.Blur, SpaceKind.Pixels })
        {
            h.S.Tool = kind;
            h.Drag(350, 100, 450, 160);
            var made = h.Space.Items[^1];
            Assert.Equal(kind, made.Kind);
            Near(new Rect(350, 100, 100, 60), made.Bounds, 1);
            Assert.Null(h.S.Tool); // back to picking, with the new one picked
            Assert.Equal([h.Space.Items.Count - 1], h.S.PickedAt);
            Assert.True(made.Hides ? made.Thick >= 2 && made.Color == null : made.Color != null && made.Thick > 0);
        }
        // Shift makes circles and straight lines
        h.Keys = ModifierKeys.Shift;
        h.S.Tool = SpaceKind.Oval; h.Drag(350, 100, 450, 160);
        Near(h.Space.Items[^1].Width, h.Space.Items[^1].Height, 0.01);
        h.S.Tool = SpaceKind.Arrow; h.Drag(350, 100, 450, 112);
        Assert.Equal(0, h.Space.Items[^1].Height, 3);
        h.Keys = ModifierKeys.None;
        // Up and to the left
        h.S.Tool = SpaceKind.Line; h.Drag(450, 160, 350, 100);
        Near(-100, h.Space.Items[^1].Width, 1); Near(-60, h.Space.Items[^1].Height, 1);
        // Its end can be moved
        h.Drag(350, 100, 380, 300);
        Near(300, h.Space.Items[^1].Y + h.Space.Items[^1].Height, 1); Near(450, h.Space.Items[^1].X, 1);
        // Only clicked, it has a usual size and lies in the space
        h.S.Tool = SpaceKind.Star; h.Click(2, 2);
        Assert.True(h.Space.Items[^1].Width > 50 && h.Space.Items[^1].X >= 0 && h.Space.Items[^1].Y >= 0);
        // Numbers count on, and the pen draws on
        h.S.Tool = SpaceKind.Step;
        h.Click(400, 50); h.Click(450, 50);
        Assert.Equal(["1", "2"], h.Space.Items.Where(i => i.Kind == SpaceKind.Step).Select(i => i.Text));
        Assert.Equal(SpaceKind.Step, h.S.Tool);
        h.S.Tool = SpaceKind.Pen;
        h.Drag(20, 20, 90, 70);
        h.Drag(20, 90, 90, 95);
        Assert.Equal(2, h.Space.Items.Count(i => i.Kind == SpaceKind.Pen));
        Near(new Rect(20, 20, 70, 50), h.Space.Items[^2].Bounds, 2);
        Assert.Equal(SpaceKind.Pen, h.S.Tool);
        // Each is one step
        int count = h.Space.Items.Count;
        h.E.Undo();
        Assert.Equal(count - 1, h.Space.Items.Count);
        // Black, to cover something
        h.S.Cover();
        h.Drag(10, 10, 60, 40);
        Assert.Equal((SpaceKind.Box, "#000000"), (h.Space.Items[^1].Kind, h.Space.Items[^1].Fill));
        Assert.False(h.S.Covers);
    });

    [Fact]
    public void Text_boxes_are_written_in_and_saved_as_one_step() => Ui.Run(() =>
    {
        using var h = new Hand();
        h.S.SetHeight(300);
        int count = h.Space.Items.Count;
        h.S.Tool = SpaceKind.Text;
        h.Drag(400, 50, 560, 60);
        var box = h.S.Writing;
        Assert.NotNull(box);
        Assert.Null(h[count].Fill);
        double low = h[count].Height;
        foreach (var text in new[] { "H", "He", "Hello", "Hello\r\nthere, this goes on for more than one line of it" }) box!.Text = text;
        Assert.Equal("Hello\nthere, this goes on for more than one line of it", h[count].Text); // in the note at once
        Assert.True(h[count].Height > low * 2);
        h.Key(Key.Escape);
        Assert.Null(h.S.Writing);
        h.Window.Page!.SaveNow();
        Assert.Contains("Hello", h.App.Work.Notes.Single(n => n.Id == h.Window.Page!.Note.Id).Text);
        h.E.Undo();
        Assert.Equal(count, h.Space.Items.Count); // the box and all that was written are one step
        h.E.Redo();
        Assert.StartsWith("Hello", h[count].Text);
        // A double-click goes on writing
        h.Click(450, 60, clicks: 2);
        Assert.NotNull(h.S.Writing);
        h.S.Writing!.Text = "Other words";
        h.S.SetBold(true);
        h.S.SetSize(20);
        Assert.Equal(("Other words", true, 20d), (h[count].Text, h[count].Bold, h[count].Size));
        Assert.NotNull(h.S.Writing);
        h.S.Stop();
        h.E.Undo();
        Assert.StartsWith("Hello", h[count].Text);
        Assert.False(h[count].Bold);
        // One left empty goes away; one on a picture has white paper
        h.S.Start(h.E.Spaces.Single());
        h.S.Tool = SpaceKind.Text;
        h.Drag(30, 50, 200, 60);
        Assert.Equal("#FFFFFF", h.Space.Items[^1].Fill);
        h.S.Stop();
        Assert.Equal(count + 1, h.Space.Items.Count);
        // What the note says is under the words that were typed: Ctrl+Z goes on from there
        h.E.Undo();
        Assert.True(h.Space.Items.Count <= count + 1);
    });

    [Fact]
    public void Pictures_can_be_cropped_and_uncropped() => Ui.Run(() =>
    {
        using var h = new Hand();
        h.S.SetHeight(260);
        h.S.Cropping = true;
        Assert.True(h.S.Cropping);
        h.Drag(300, 100, 200, 100);
        Near(200, h[0].Width, 1); Near(1 / 3.0, h[0].Crop.Right, 0.01); Near(0, h[0].X);
        h.Drag(0, 100, 50, 100);
        Near(new Rect(50, 0, 150, 200), h[0].Bounds, 1.5);
        Near(new Rect(0, 0, 300, 200), SpaceArt.Whole(h[0]), 1);
        // Flipped, it is still the side one drags
        h.S.Cropping = false;
        h.S.Flip(true);
        h.S.Cropping = true;
        var now = h[0];
        h.Drag(200, 100, 170, 100);
        Near(50, h[0].X, 1); Near(120, h[0].Width, 1.5); Near(now.Crop.Right, h[0].Crop.Right, 0.001); Assert.True(h[0].Crop.Left > now.Crop.Left + 0.05);
        // Back out as far as the picture goes, no farther
        h.Drag(170, 100, 600, 100);
        Near(0, h[0].Crop.Left, 0.001);
        h.Key(Key.Escape);
        Assert.False(h.S.Cropping);
        h.S.Original();
        Assert.True(h[0].Crop.IsNone);
    });

    [Fact]
    public void Keys_move_delete_and_repeat() => Ui.Run(() =>
    {
        using var h = new Hand();
        h.S.SetHeight(300);
        h.Key(Key.Right); h.Key(Key.Down, ModifierKeys.Shift);
        Near(1, h[0].X, 0.01); Near(10, h[0].Y, 0.01);
        h.Key(Key.Left, ModifierKeys.Shift);
        Near(0, h[0].X, 0.01);
        h.Key(Key.D, ModifierKeys.Control);
        Assert.Equal(2, h.Space.Items.Count);
        Near(16, h[1].X, 0.1);
        h.Key(Key.OemOpenBrackets, ModifierKeys.Control);
        Assert.Equal([0], h.S.PickedAt);
        h.Key(Key.Tab);
        Assert.Equal([1], h.S.PickedAt);
        ApplicationCommands.SelectAll.Execute(null, h.S);
        Assert.Equal(2, h.S.PickedAt.Count);
        ApplicationCommands.Undo.Execute(null, h.S);
        ApplicationCommands.Redo.Execute(null, h.S);
        h.S.Pick(1);
        ApplicationCommands.Delete.Execute(null, h.S);
        Assert.Single(h.Space.Items);
        h.S.Pick(0);
        h.Key(Key.Back);
        Assert.Empty(h.Space.Items);
        h.Key(Key.Down);
        Assert.False(h.S.IsActive);
        Assert.Equal("below", new TextRange(h.E.CaretPosition.Paragraph!.ContentStart, h.E.CaretPosition.Paragraph.ContentEnd).Text);
    });

    [Fact]
    public void Copied_pieces_can_be_pasted_in_a_space_in_a_note_and_elsewhere() => Ui.Run(() =>
    {
        using var h = new Hand();
        h.S.Tool = SpaceKind.Oval;
        h.Drag(400, 20, 500, 90);
        ApplicationCommands.Copy.Execute(null, h.S);
        Assert.NotNull(Clipboard.GetData("PNG")); // for other programs
        ApplicationCommands.Paste.Execute(null, h.S);
        Assert.Equal([SpaceKind.Picture, SpaceKind.Oval, SpaceKind.Oval], h.Space.Items.Select(i => i.Kind));
        Assert.NotEqual(h[1].Bounds, h[2].Bounds);
        h.S.Pick(1, 2);
        ApplicationCommands.Cut.Execute(null, h.S);
        Assert.Single(h.Space.Items);
        // In the text they get a space of their own
        h.S.Stop();
        h.E.CaretPosition = h.E.Document.ContentEnd;
        h.E.Paste();
        Assert.Equal(2, h.E.Spaces.Count());
        Assert.Equal(2, h.E.Spaces.Last().Space.Items.Count);
        // Words become a text box
        h.S.Start(h.E.Spaces.First());
        Clipboard.SetText("some words");
        ApplicationCommands.Paste.Execute(null, h.S);
        Assert.Equal("some words", h.E.Spaces.First().Space.Items[^1].Text);
        // A picture from elsewhere goes into the open space
        Clipboard.SetImage(BitmapFrame.Create(new MemoryStream(Plain(40, 30))));
        ApplicationCommands.Paste.Execute(null, h.S);
        Assert.Equal(SpaceKind.Picture, h.E.Spaces.First().Space.Items[^1].Kind);
        // All of the note copied and pasted has its spaces, and a web page gets them as pictures
        h.S.Stop();
        h.E.SelectAll();
        h.E.Copy();
        Assert.Contains("<img", (string)Clipboard.GetData(DataFormats.Html)!);
        h.E.CaretPosition = h.E.Document.ContentEnd;
        h.E.Paste();
        Assert.Equal(4, h.E.Spaces.Count());
        Clipboard.Clear();
    });

    // ---- The toolbar and the window -------------------------------------------------------------------------------------------------

    [Fact]
    public void The_toolbar_does_what_it_says() => Ui.Run(() =>
    {
        using var h = new Hand();
        h.S.SetHeight(300);
        foreach (var (name, kind) in new[] { ("Rectangle", SpaceKind.Box), ("Circle", SpaceKind.Oval), ("Arrow", SpaceKind.Arrow), ("Line", SpaceKind.Line), ("Pen", SpaceKind.Pen), ("Highlighter", SpaceKind.Marker), ("Text box", SpaceKind.Text), ("Numbers", SpaceKind.Step), ("Blur", SpaceKind.Blur) })
        {
            h.Push(name);
            Assert.Equal(kind, h.S.Tool);
            Assert.True(((ToggleButton)h.Button(name)).IsChecked);
            Assert.False(((ToggleButton)h.Button("Select")).IsChecked);
            h.Push(name);
            Assert.Null(h.S.Tool);
        }
        h.Push("More shapes");
        var star = Children<Button>(h.Bar.Open.Child).Single(b => (string)b.ToolTip == "Star");
        star.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(SpaceKind.Star, h.S.Tool);
        h.S.Tool = null;

        void Color(string button, string name)
        {
            h.Push(button);
            Children<Button>(h.Bar.Open.Child).Single(b => (string?)b.ToolTip == name || b.Content as string == name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Ui.Pump();
            Assert.False(h.Bar.Open.IsOpen);
        }
        void Pick(string button, string item)
        {
            h.Push(button);
            h.Bar.Menu!.Items.OfType<MenuItem>().Single(m => ((m.Header as string) ?? System.Windows.Automation.AutomationProperties.GetName(m)).Replace("_", "") == item).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            h.Bar.Menu.IsOpen = false;
            Ui.Pump();
        }
        h.S.Pick(0);
        Color("Color of lines", "Blue");
        Assert.Equal(("#3B82E6", 3d), (h[0].Color, h[0].Thick)); // a frame
        Pick("Thickness", "8 wide");
        Assert.Equal(8, h[0].Thick);
        Pick("Thickness", "No frame");
        Assert.Equal(0, h[0].Thick);
        h.Push("Rotate right"); Near(90, h[0].Angle);
        h.Push("Rotate left"); Near(0, h[0].Angle);
        h.Push("Flip horizontally"); Assert.True(h[0].FlipX);
        h.Push("Flip vertically"); Assert.True(h[0].FlipY);
        h.Push("Crop"); Assert.True(h.S.Cropping);
        h.Push("Crop"); Assert.False(h.S.Cropping);
        h.Push("Duplicate"); Assert.Equal(2, h.Space.Items.Count);
        Pick("Order", "Send to back"); Assert.Equal([0], h.S.PickedAt);
        h.Push("Delete"); Assert.Single(h.Space.Items);
        Color("Background color", "Mint"); Assert.Equal("#D3F2D8", h.Space.Fill);
        Color("Background color", "No color: like the note"); Assert.Null(h.Space.Fill);

        h.Push("Rectangle"); h.Drag(400, 20, 480, 60);
        Color("Fill", "Yellow"); Assert.Equal("#FFC800", h.Space.Items[^1].Fill);
        Color("Color of lines", "No line"); Assert.Null(h.Space.Items[^1].Color);
        Color("Fill", "No fill"); Assert.True(h.Space.Items[^1] is { Fill: null, Color: not null, Thick: > 0 }); // something of it stays to be seen
        h.Push("Blur"); h.Drag(10, 10, 100, 60);
        Assert.False(h.Button("Color of lines").IsEnabled);
        Pick("How strong", "Strong"); Assert.Equal(18, h.Space.Items[^1].Thick);
        Pick("More ways", "Pixelate"); Assert.Equal(SpaceKind.Pixels, h.S.Tool);
        Pick("More ways", "Cover in black"); Assert.True(h.S.Covers);
        h.S.Tool = SpaceKind.Text; h.Drag(400, 100, 500, 110);
        h.S.Writing!.Text = "words";
        h.Push("Bold"); h.Push("Italic"); Pick("Text size", "24"); Pick("Align the text", "Center");
        Assert.NotNull(h.S.Writing);
        Assert.True(h.Space.Items[^1] is { Bold: true, Italic: true, Size: 24, Align: ParaAlign.Center });
        Assert.Equal(Visibility.Collapsed, h.Button("Crop").Visibility);
        h.Push("Done");
        Assert.False(h.S.IsActive);
        Assert.Equal(Visibility.Collapsed, h.Bar.Visibility);
    });

    private static IEnumerable<T> Children<T>(DependencyObject? of) where T : DependencyObject
    {
        if (of == null) yield break;
        foreach (var c in LogicalTreeHelper.GetChildren(of).OfType<DependencyObject>()) { if (c is T t) yield return t; foreach (var d in Children<T>(c)) yield return d; }
    }

    [Fact]
    public void The_menu_of_a_space_does_what_it_says() => Ui.Run(() =>
    {
        using var h = new Hand();
        void Pick(string item)
        {
            h.Push("More");
            h.Bar.Menu!.Items.OfType<MenuItem>().Single(m => ((string)m.Header).Replace("_", "") == item).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            if (h.Bar.Menu != null) h.Bar.Menu.IsOpen = false;
            Ui.Pump();
        }
        Pick("Move annotations with picture"); Assert.False(h.S.Carries); Assert.False(h.App.Work.Settings.PiecesGoAlong);
        Pick("Move annotations with picture"); Assert.True(h.S.Carries);
        h.S.SetHeight(350);
        Pick("Fit space to contents"); Near(200, h.Space.Height, 1.1);
        h.S.Tool = SpaceKind.Blur; h.Drag(20, 20, 120, 80);
        string? asked = null;
        h.Window.Sure = (title, _, _) => { asked = title; return false; };
        Pick("Flatten to single image..."); Assert.Equal(2, h.Space.Items.Count);
        Assert.NotNull(asked);
        h.Window.Sure = (_, _, _) => true;
        var old = h[0].Id;
        Pick("Flatten to single image...");
        Assert.Equal(SpaceKind.Picture, Assert.Single(h.Space.Items).Kind);
        Assert.NotEqual(old, h[0].Id);
        Near(new Rect(0, 0, 300, 200), h[0].Bounds, 1);
        h.Window.Sure = (_, _, _) => false;
        Pick("Delete picture space..."); Assert.Single(h.E.Spaces);
        h.Window.Sure = (_, _, _) => true;
        Pick("Delete picture space..."); Assert.Empty(h.E.Spaces);
        Assert.False(h.S.IsActive);
        h.E.Undo();
        Assert.Single(h.E.Spaces);
    });

    [Fact]
    public void The_window_knows_when_a_space_is_worked_in() => Ui.Run(() =>
    {
        using var h = new Hand("first\nzebra in the text\nlast");
        var bold = (UIElement)h.Window.FindName("BoldButton");
        var picture = (UIElement)h.Window.FindName("PictureButton");
        Ui.Pump();
        Assert.False(bold.IsEnabled);
        Assert.True(picture.IsEnabled);
        h.Window.Do("date");
        Assert.Equal(DateTime.Now.ToString("D"), h.Space.Items[^1].Text);
        h.Window.Do("table"); // only says where that can be done
        Assert.Single(h.E.Read().Blocks.OfType<SpaceBlock>());
        Assert.Empty(h.E.Read().Blocks.OfType<TableBlock>());
        h.S.Stop();
        Ui.Pump();
        Assert.True(bold.IsEnabled);

        // Found and replaced in the text and in the boxes
        h.S.Start(h.E.Spaces.Single());
        h.S.AddWords("a zebra, and a zebra", null);
        h.S.Stop();
        h.Window.Page!.SaveNow();
        Assert.Contains("a zebra, and", h.Window.Page!.Note.Text); // what the search over all notes looks in
        h.Window.Do("replace");
        var find = (TextBox)h.Window.FindName("FindBox");
        find.Text = "zebra";
        Assert.Equal("1 of 3", ((TextBlock)h.Window.FindName("FindCount")).Text);
        h.Window.Do("findnext");
        Assert.Equal("2 of 3", ((TextBlock)h.Window.FindName("FindCount")).Text);
        Assert.Equal((1, 2), (h.E.Spaces.Single().Found.All.Count, h.E.Spaces.Single().Found.Now));
        ((TextBox)h.Window.FindName("ReplaceBox")).Text = "horse";
        h.Window.Do("replaceall");
        Assert.Equal("a horse, and a horse", h.Space.Items[^1].Text);
        Assert.Contains("horse in the text", Text(h.E));
        h.Window.Do("findclose");

        // Another note: the space is left, and nothing is lost
        var note = h.Window.Page!.Note;
        h.S.Start(h.E.Spaces.Single());
        h.Window.Show(h.App.Work.NewNote());
        Ui.Pump();
        Assert.False(h.S.IsActive);
        h.Window.Show(note);
        Ui.Pump();
        Assert.Equal(3, h.Space.Items.Count);
        // Beside another note only the side that is written in has one open, and a post-it takes over too
        h.S.Start(h.E.Spaces.Single());
        var first = h.S;
        h.Window.Do("beside");
        Ui.Pump();
        Assert.False(first.IsActive);
        h.Window.Do("beside");
        Ui.Pump();
        if (h.Window.Page!.Note != note) { h.Window.Show(note); Ui.Pump(); }
        // One that can only be read can't be worked in
        h.App.Work.Archive([note]);
        h.Window.Show(note);
        Ui.Pump();
        Assert.False(h.S.Start(h.E.Spaces.Single()));
    });

    [Fact]
    public void A_picture_in_the_text_can_be_put_in_a_space() => Ui.Run(() =>
    {
        using var h = new Hand("one two", space: false);
        var id = h.E.ItemOf(Plain(60, 40))!.Id;
        var para = new Para();
        para.Inlines.Add(new ImageInline { Id = id });
        h.E.CaretPosition = h.E.AllParagraphs().First().ContentStart;
        h.E.Insert(new NoteDoc([para]));
        var image = (Image)h.E.AllParagraphs().SelectMany(p => p.Inlines).OfType<InlineUIContainer>().Single().Child;
        h.E.SpaceFrom(image);
        Assert.Empty(h.E.Read().Images());
        Assert.Equal(id, Assert.Single(h.Space.Items).Id);
        h.E.Undo();
        Assert.Empty(h.E.Spaces);
        Assert.Single(h.E.Read().Images());
    });

    [Fact]
    public void A_narrow_note_shows_a_wide_space_smaller() => Ui.Run(() =>
    {
        using var h = new Hand();
        h.S.SetHeight(300);
        h.S.Tool = SpaceKind.Box; h.Drag(500, 50, 700, 150);
        var before = h[1];
        h.Window.Width = 760;
        Ui.Pump();
        var v = h.S.View!;
        Assert.True(v.Scale < 0.95);
        Near(v.ActualWidth, v.Room * v.Scale, 0.1);
        Near(300 * v.Scale + 2 * SpaceArt.Edge, v.ActualHeight, 1.1);
        // The mouse still finds everything where it is seen, and nothing changes its size by that
        h.Keys = ModifierKeys.Alt;
        h.Drag(600, 100, 560, 120);
        h.Keys = ModifierKeys.None;
        Near(before.X - 40, h[1].X, 1.5); Near(before.Width, h[1].Width, 0.1);
        h.Window.Width = 1180;
        Ui.Pump();
        Assert.Equal(1, h.S.View!.Scale);
        // Larger on the screen
        h.E.Zoom = 1.5;
        Ui.Pump();
        h.S.Pick(1);
        h.Drag(560, 120, 500, 90);
        Assert.True(h[1].X < before.X - 60);
    });

    [Fact]
    public void With_long_lines_that_do_not_wrap_a_space_stays_in_sight() => Ui.Run(() =>
    {
        using var h = new Hand("Title\n" + string.Join(" ", Enumerable.Repeat("some words", 75)) + "\nshort\n\nlast", space: false);
        h.App.Work.Settings.WordWrap = false;
        h.Window.Do("wrap"); h.Window.Do("wrap");
        void Settle() { Ui.Pump(); Ui.Wait(60); Ui.Pump(); }
        double Left(SpaceView v) => v.TranslatePoint(new Point(), h.E).X;
        // As wide as the window shows, not as the long line
        void Seen(double across)
        {
            Settle();
            Near(across, h.E.HorizontalOffset, 1);
            foreach (var v in h.E.Spaces)
            {
                Assert.InRange(v.ActualWidth, h.E.ViewportWidth * 0.8, h.E.ViewportWidth);
                Assert.InRange(Left(v), 0, h.E.ActualWidth - v.ActualWidth * h.E.Zoom);
                Assert.InRange(v.BarAt, 0, v.ActualWidth);
            }
        }
        Settle();
        Assert.False(h.E.Wrap);
        double page = h.E.ExtentWidth;
        Assert.True(page > 4 * h.E.ViewportWidth);
        h.E.CaretPosition = h.E.AllParagraphs().ElementAt(2).ContentEnd;
        h.E.InsertPictures([Plain(300, 200)]);
        Seen(0);
        Near(page, h.E.ExtentWidth, 1);
        Assert.Equal(1, h.S.View!.Scale);
        // Beside it the caret is at the end of the page, and the note doesn't go there: not when something is undone, nor by the keys
        h.Drag(100, 100, 140, 130);
        h.S.Stop(); Seen(0);
        h.E.Undo(); Seen(0);
        h.E.Redo(); Seen(0);
        h.E.CaretPosition = h.E.Spaces.Single().Block!.ContentStart; h.E.Focus(); Seen(0);
        EditingCommands.SelectRightByCharacter.Execute(null, h.E); Assert.False(h.E.Selection.IsEmpty); Seen(0);
        h.E.Selection.Select(h.E.AllParagraphs().Last().ContentEnd, h.E.Spaces.Single().Block!.ContentEnd); Seen(0);
        h.E.Zoom = 1.5; h.E.CaretPosition = h.E.AllParagraphs().First().ContentStart; Seen(0);
        h.E.CaretPosition = h.E.Spaces.Single().Block!.ContentEnd; Seen(0);
        h.E.Zoom = 1; Seen(0);
        // What is dropped to the right doesn't make the page wider
        h.S.Start(h.E.Spaces.Single()); Settle();
        h.Drag(200, 100, 3000, 100); Seen(0);
        Assert.True(h[0].Bounds.Right <= h.E.ViewportWidth);
        Near(page, h.E.ExtentWidth, 1);
        // Scrolled along the long line it comes along, with its grips, and the mouse finds it
        h.S.Pick(0);
        double left = Left(h.S.View!), was = h.S.Whole.X;
        h.E.ScrollToHorizontalOffset(1500); Seen(1500);
        Near(left, Left(h.S.View!), 1); Near(was, h.S.Whole.X, 1);
        double x = h[0].X;
        h.Keys = ModifierKeys.Alt; h.Drag(h[0].X + 50, h[0].Y + 50, h[0].X + 10, h[0].Y + 50); h.Keys = ModifierKeys.None;
        Near(x - 40, h[0].X, 1); Seen(1500);
        // Other sizes
        h.Window.Width = 820; Seen(1500);
        h.E.Zoom = 1.5; Seen(h.E.HorizontalOffset);
        h.E.Zoom = 1; h.Window.Width = 1180; Seen(h.E.HorizontalOffset);
        // One that is added at the end of a long line brings the view back to where the notes are
        h.S.Stop();
        h.E.CaretPosition = h.E.AllParagraphs().ElementAt(1).ContentEnd; h.E.Focus(); Settle();
        Assert.True(h.E.HorizontalOffset > 1000); // there it goes along with the writing, as before
        h.E.InsertPictures([Plain(300, 200)]);
        Seen(0);
        Assert.Equal(2, h.E.Spaces.Count());
        // With lines that wrap it is as it was
        h.E.ScrollToHorizontalOffset(900); Settle();
        h.Window.Do("wrap"); Settle();
        Assert.True(h.E.Wrap);
        foreach (var v in h.E.Spaces) { Assert.Equal(0, v.Shift); Near(h.E.TextWidth, v.ActualWidth, 1); }
    });

    // The dots of a row of what is drawn, seen from a picture space
    private static List<uint> Row(FrameworkElement drawn, SpaceView v, double y)
    {
        var at = v.TranslatePoint(new Point(4, y), drawn);
        var all = new RenderTargetBitmap((int)drawn.ActualWidth, (int)drawn.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        all.Render(drawn);
        var dots = new uint[(int)v.ActualWidth - 8];
        all.CopyPixels(new Int32Rect((int)at.X, (int)at.Y, dots.Length, 1), dots, dots.Length * 4, 0);
        return [.. dots.Distinct()];
    }

    [Fact]
    public void The_lines_and_bars_show_only_while_a_space_is_worked_in() => Ui.Run(() =>
    {
        using var h = new Hand();
        var v = h.E.Spaces.Single();
        double[] lines = [SpaceArt.Edge / 2, v.ActualHeight - SpaceArt.Edge / 2];
        bool Shown(FrameworkElement on, int more = 1) => lines.All(y => Row(on, v, y).Count > more) || (lines.Any(y => Row(on, v, y).Count > more) ? throw new Xunit.Sdk.XunitException("only one of them shows") : false);
        Assert.True(h.S.IsActive);
        Assert.All(lines, y => Assert.DoesNotContain(0u, Row(h.S, v, y))); // right across the note
        double top = h.E.AllParagraphs().Last().ContentStart.GetCharacterRect(LogicalDirection.Forward).Top;
        // A click in the text: they are gone, and nothing moves
        h.E.Focus(); h.E.CaretPosition = h.E.AllParagraphs().First().ContentStart; Ui.Pump();
        Assert.False(h.S.IsActive);
        Assert.All(lines, y => Assert.Equal([0u], Row(h.S, v, y)));
        Assert.False(Shown(h.E));
        Near(top, h.E.AllParagraphs().Last().ContentStart.GetCharacterRect(LogicalDirection.Forward).Top, 0.1);
        // Nor on paper and in files
        var flat = SpaceArt.Flat(h.Space, new FakeImages(), 400, true, 1);
        foreach (int y in new[] { 4, flat.PixelHeight - 5 }) Assert.Equal((0, 0), Shades(flat, new Int32Rect(0, y, 400, 1)));
        // A click on it: there they are again
        h.S.Start(v); Ui.Pump();
        Assert.All(lines, y => Assert.DoesNotContain(0u, Row(h.S, v, y)));
        // The color behind it stays without them
        h.S.SetGround("#D3E6FB"); h.S.Stop(); Ui.Pump();
        Assert.False(Shown(h.E));
        // One with nothing in it keeps its lines: else nobody would find it again
        h.S.Start(v); h.S.SetGround(null); h.S.PickAll(); h.S.Delete(); h.S.Stop(); Ui.Pump();
        Assert.Empty(h.Space.Items);
        lines[1] = v.ActualHeight - SpaceArt.Edge / 2;
        Assert.False(h.S.IsActive);
        var paper = Row(h.E, v, 20);
        Assert.All(lines, y => Assert.NotEqual(paper, Row(h.E, v, y)));
    });

    [Fact]
    public void Stickers_are_stamped_and_are_pieces_like_others() => Ui.Run(() =>
    {
        using var h = new Hand();
        h.S.SetHeight(400);
        var layer = h.Window.Stamps;
        h.Window.StickerPicker.Popup.StaysOpen = true; // or it closes when another window on this computer comes to the front
        void Take(string says)
        {
            h.Push("Stickers");
            Assert.True(h.Window.StickerPicker.IsOpen);
            h.Window.StickerPicker.Shown.Single(b => (string)b.ToolTip == says).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Ui.Pump();
            Assert.False(h.Window.StickerPicker.IsOpen);
        }
        void Stamp(string name, double x, double y) { layer.Stamp(Stickers.Of(name)!); layer.Down(h.In(x, y)); Ui.Pump(); }
        Take("Heart");
        Assert.Equal("heart", layer.Stamping!.Name);
        Assert.True(((ToggleButton)h.Button("Stickers")).IsChecked);
        Assert.True(h.S.IsActive); // the space stays open for it
        // As many as wanted, one for each click, with their middle where it is clicked
        foreach (var (x, y) in new[] { (400, 100), (500, 100), (500, 250) }) { layer.Down(h.In(x, y)); Ui.Pump(); }
        Assert.Equal("heart", layer.Stamping!.Name);
        Assert.Empty(h.E.Stamps); // they are in the space, not on the text
        Assert.Equal(["heart", "heart", "heart"], h.Space.Items.Skip(1).Select(i => i.Text));
        Assert.All(h.Space.Items.Skip(1), i => Assert.Equal((SpaceKind.Sticker, i.Height), (i.Kind, i.Width)));
        double size = h[1].Width;
        Near(400, h[1].Middle.X); Near(100, h[1].Middle.Y);
        h.E.Undo(); Assert.Equal(3, h.Space.Items.Count); // one step each
        h.E.Redo(); Assert.Equal(4, h.Space.Items.Count);
        // Not over the edge
        Stamp("star", 3, 3); Near(new Rect(0, 0, size, size), h[4].Bounds);
        Stamp("great", 500, 330);
        var label = Stickers.Of("great")!.Size;
        Near(label.Width / label.Height, h[5].Width / h[5].Height, 0.05);
        // Another tool, and it is done with
        h.Push("Rectangle"); Assert.Null(layer.Stamping); Assert.Equal(SpaceKind.Box, h.S.Tool);
        Assert.False(((ToggleButton)h.Button("Stickers")).IsChecked);
        h.S.Tool = null;
        h.Click(400, 100); Assert.Equal([1], h.S.PickedAt); // it is picked now, and not stamped on
        foreach (var no in new[] { "Color of lines", "Fill color", "Thickness" }) Assert.False(h.Button(no).IsEnabled);
        // Moved, turned, flipped, seen through, deleted; colors and lines leave it as it is
        h.Keys = ModifierKeys.Alt; h.Drag(400, 100, 430, 120); h.Keys = ModifierKeys.None;
        Near(430, h[1].Middle.X, 1); Near(120, h[1].Middle.Y, 1);
        h.Push("Rotate right"); Assert.Equal(90, h[1].Angle);
        h.Push("Flip horizontally"); Assert.True(h[1].FlipX);
        h.S.SetOpacity(0.5); Assert.Equal(0.5, h[1].Opacity);
        var was = h[1];
        h.S.SetColor("#00FF00"); h.S.SetFill("#00FF00"); h.S.SetThick(5); Assert.Equal(was, h[1]);
        h.S.Pick(5); Assert.False(h.Button("Flip horizontally").IsEnabled); // words stay readable
        // Its corner: it keeps its shape, and there are no grips to squeeze it. The next one is as large
        h.S.Pick(3);
        var b = h[3].Box;
        h.Drag(b.Right, b.Bottom, b.Right + 40, b.Bottom + 5);
        Near(h[3].Width, h[3].Height, 0.1); Assert.True(h[3].Width > b.Width + 10);
        double wide = h[3].Width;
        Stamp("sun", 200, 330); Near(wide, h.Space.Items[^1].Width, 1);
        layer.Stop(); h.S.Pick(h.Space.Items.Count - 1); int all = h.Space.Items.Count; h.S.Delete(); Assert.Equal(all - 1, h.Space.Items.Count);
        // On a picture it goes along with it
        Stamp("check", 150, 100); layer.Stop(); h.S.Pick(0);
        double x0 = h.Space.Items[^1].X, from = h[0].X;
        h.Keys = ModifierKeys.Alt; h.Drag(60, 180, 90, 180); h.Keys = ModifierKeys.None;
        Assert.True(h[0].X > from + 20); Near(h[0].X - from, h.Space.Items[^1].X - x0, 0.1);
        // A space that isn't worked in takes them too, and stays closed
        h.S.Stop(); all = h.Space.Items.Count;
        var there = h.E.Spaces.Single().TranslatePoint(new Point(450, 200), layer);
        layer.Stamp(Stickers.Of("leaf")!); layer.Down(there); Ui.Pump();
        Assert.Equal(all + 1, h.Space.Items.Count); Assert.False(h.S.IsActive); Near(450, h.Space.Items[^1].Middle.X, 1);
        layer.Stop();
        // Kept with the note
        var kept = h.Space; var note = DocXml.Write(h.E.Read());
        Assert.Equal(kept.Items, Assert.Single(DocXml.Read(note).Blocks.OfType<SpaceBlock>()).Space.Items);
    });

    [Fact]
    public void The_real_mouse_finds_everything() => Ui.Run(() =>
    {
        using var h = new Hand("above\nbelow this");
        h.S.SetHeight(300);
        h.S.Stop();
        Ui.Pump();
        (h.S.MouseAt, h.S.Held, h.S.IsDown) = (Mouse.GetPosition, () => ModifierKeys.Alt, () => Mouse.LeftButton == MouseButtonState.Pressed);
        using var mouse = new FolderTests.TestMouse(h.Window);
        var list = (ListBox)h.Window.FindName("NoteList");
        var v = h.E.Spaces.Single();
        void To(FrameworkElement over, double x, double y) { var at = over.TranslatePoint(new Point(x, y), list); mouse.Move(at.X, at.Y); }
        void Click(FrameworkElement over, double x, double y) { To(over, x, y); mouse.Down(); mouse.Up(); h.Window.UpdateLayout(); Ui.Pump(); }
        void Drag(FrameworkElement over, Point from, Point to)
        {
            var (a, b) = (over.TranslatePoint(from, list), over.TranslatePoint(to, list));
            mouse.Move(a.X, a.Y); mouse.Down();
            for (int i = 1; i <= 5; i++) mouse.Move(a.X + (b.X - a.X) * i / 5, a.Y + (b.Y - a.Y) * i / 5);
            mouse.Up(); h.Window.UpdateLayout(); Ui.Pump();
        }
        // One press on a picture in a space that isn't open yet opens it, picks the picture and drags it
        Drag(v, new Point(100, 80), new Point(160, 130));
        Assert.True(h.S.IsActive);
        Assert.Equal([0], h.S.PickedAt);
        Near(60, h[0].X, 2); Near(50, h[0].Y, 2);
        // The bars don't show while the space isn't open, so there a press only opens it
        h.S.Stop(); Ui.Pump();
        Drag(v, new Point(v.BarAt, v.ActualHeight - 4), new Point(v.BarAt, v.ActualHeight + 56));
        Assert.True(h.S.IsActive); Near(300, h.Space.Height, 2);
        Drag(v, new Point(v.BarAt, v.ActualHeight - 4), new Point(v.BarAt, v.ActualHeight + 56));
        Near(360, h.Space.Height, 2);
        // The toolbar, without taking the keyboard, and what it makes
        var circle = h.Button("Circle");
        Click(circle, 12, 12);
        Assert.Equal(SpaceKind.Oval, h.S.Tool);
        Drag(v, new Point(450, 100), new Point(550, 180));
        Assert.Equal(SpaceKind.Oval, h.Space.Items[^1].Kind);
        Near(new Rect(450, 100 - SpaceArt.Edge, 100, 80), h.Space.Items[^1].Bounds, 2);
        // A corner of it, by its grip
        Drag(v, new Point(550, 180), new Point(600, 230));
        Near(150, h.Space.Items[^1].Width, 2); Near(130, h.Space.Items[^1].Height, 2);
        // Writing: a click where there is no text box yet, and one in it to go on
        Click(h.Button("Text box"), 12, 12);
        Click(v, 620, 40);
        Assert.NotNull(h.S.Writing);
        h.S.Writing!.Text = "some words";
        Click(h.S.Writing, 8, 12);
        Assert.NotNull(h.S.Writing);
        Assert.True(h.S.Writing!.CaretIndex <= 1);
        Click(h.Button("Bold"), 12, 12);
        Assert.NotNull(h.S.Writing);
        Assert.True(h.Space.Items[^1].Bold);
        // Beside everything nothing is picked; the space stays open
        Click(v, 700, 330);
        Assert.Null(h.S.Writing);
        Assert.Empty(h.S.PickedAt);
        Assert.True(h.S.IsActive);
        // The right button opens the menu for what it was pressed on
        To(v, 200, 160); mouse.RightClick(); Ui.Pump();
        Assert.Equal([0], h.S.PickedAt);
        Assert.True(h.Bar.Menu is { IsOpen: true } menu && menu.Items.OfType<MenuItem>().Any(m => (string)m.Header == "C_rop picture"));
        h.Bar.Menu!.IsOpen = false; Ui.Pump();
        Assert.True(h.S.IsActive);
        // A click in the text goes on there
        var line = h.E.AllParagraphs().Last().ContentStart.GetCharacterRect(LogicalDirection.Forward);
        h.S.Pick();
        var under = h.E.TranslatePoint(new Point(line.X + 30, line.Y + line.Height / 2), h.S);
        if (new Rect(Canvas.GetLeft(h.Bar), Canvas.GetTop(h.Bar), h.Bar.ActualWidth, h.Bar.ActualHeight).Contains(under)) { h.S.Stop(); Ui.Pump(); } // the toolbar lies on it
        Click(h.E, line.X + 30, line.Y + line.Height / 2);
        Assert.False(h.S.IsActive);
        Assert.Equal("below this", new TextRange(h.E.CaretPosition.Paragraph!.ContentStart, h.E.CaretPosition.Paragraph.ContentEnd).Text);
        // The wheel over a space scrolls the note as it does beside it
        h.S.Start(v);
        h.S.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = Mouse.MouseWheelEvent });
    });

    // ---- On paper and in files ----------------------------------------------------------------------------------------------------

    private static (NoteDoc Doc, FakeImages Images) Sample()
    {
        var images = new FakeImages();
        var space = new Space { Height = 200, Width = 400, Fill = "#D3F2D8", Items = [new() { Kind = SpaceKind.Picture, Id = images.Add(Stripes(300, 200)), Width = 300, Height = 200 }, new() { Kind = SpaceKind.Blur, X = 50, Y = 50, Width = 100, Height = 60, Thick = 10 }, new() { Kind = SpaceKind.Text, X = 310, Y = 10, Width = 90, Height = 40, Size = 11, Text = "walrus" }] };
        var doc = NoteDoc.FromText("before\nafter");
        doc.Blocks.Insert(1, new SpaceBlock { Space = space });
        return (doc, images);
    }

    [Theory, InlineData(".md"), InlineData(".html"), InlineData(".rtf"), InlineData(".docx"), InlineData(".pdf"), InlineData(".txt")]
    public void A_note_with_a_space_can_be_saved_as(string kind) => Ui.Run(() =>
    {
        using var temp = new TempFolder();
        var (doc, images) = Sample();
        var original = images.Get(((SpaceBlock)doc.Blocks[1]).Space.Items[0].Id)!;
        var file = temp["note" + kind];
        Exporter.Save(doc, "note", file, NoteLook.Default, images);
        var data = File.ReadAllBytes(file);
        var text = Encoding.UTF8.GetString(data);
        switch (kind)
        {
            case ".txt": Assert.Contains("walrus", text); break;
            case ".md":
                var picture = Assert.Single(Directory.GetFiles(temp["note pictures"]));
                Assert.NotEqual(original, File.ReadAllBytes(picture));
                Assert.Contains(Path.GetFileNameWithoutExtension(picture), text);
                break;
            case ".html": Assert.Contains("data:image/png;base64,", text); Assert.DoesNotContain(Convert.ToBase64String(original)[60..160], text); break;
            case ".rtf": Assert.Contains("\\pict", text); break;
            case ".docx":
                using (var zip = ZipFile.OpenRead(file)) Assert.Single(zip.Entries, e => e.FullName.StartsWith("word/media/", StringComparison.Ordinal));
                break;
            case ".pdf": Assert.StartsWith("%PDF", text); Assert.Contains("/Image", text); break;
        }
        // It can be opened again
        if (kind is ".rtf" or ".html" or ".md") Assert.Contains("after", PlainText.Write(Exporter.Open(file, NoteLook.Default, new FakeImages())));
    });

    [Fact]
    public void Spaces_are_on_the_pages_and_fit_them() => Ui.Run(() =>
    {
        var (doc, images) = Sample();
        ((SpaceBlock)doc.Blocks[1]).Space = ((SpaceBlock)doc.Blocks[1]).Space with { Height = 3000 }; // higher than a page
        var page = PageSetup.Original;
        var pages = new NotePages(doc, "t", NoteLook.Default, images, page, page.Sheet, new PrintSetup());
        var draft = new NotePages(doc, "t", NoteLook.Default, images, page, page.Sheet, new PrintSetup(), draws: false);
        Assert.Equal(pages.PageCount, draft.PageCount);
        Assert.InRange(pages.PageCount, 2, 3);
        Assert.Equal(pages.Starts(), draft.Starts());
        Assert.Contains(pages.Starts(), s => s.Paragraph == -1); // the page break is above the space
        // Something is drawn on that page
        var drawn = new RenderTargetBitmap((int)page.Sheet.Width, (int)page.Sheet.Height, 96, 96, PixelFormats.Pbgra32);
        drawn.Render(pages.GetPage(1).Visual);
        var dots = new byte[drawn.PixelWidth * drawn.PixelHeight * 4];
        drawn.CopyPixels(dots, drawn.PixelWidth * 4, 0);
        Assert.Contains(Enumerable.Range(0, dots.Length / 4), i => dots[i * 4 + 2] == 0xD3 && dots[i * 4 + 1] == 0xF2 && dots[i * 4] == 0xD8);
        // With page breaks shown in the window
        using var h = new Hand();
        h.Window.Do("pages");
        Ui.Wait(600);
        Assert.True(h.S.View == null || h.S.View.ActualWidth > 100);
        Near(h.E.TextWidth, h.E.Spaces.Single().ActualWidth, 1);
    });

    [Fact]
    public void A_backup_has_the_space_and_shows_it_as_one_picture() => Ui.Run(() =>
    {
        using var h = new Hand("marmalade\nbelow");
        h.S.SetHeight(260);
        h.S.Tool = SpaceKind.Blur; h.Drag(20, 20, 120, 80);
        h.S.Stop();
        h.Window.Page!.SaveNow();
        // Made as it is by itself, on another thread
        var made = Task.Run(() => Backup.Make(AppPaths.Database, h.App.Temp["b"], true, DateTime.Now));
        while (!made.IsCompleted) Ui.Wait(20);
        using var zip = ZipFile.OpenRead(made.Result.File!);
        var note = zip.Entries.Single(e => e.FullName.EndsWith(".md", StringComparison.Ordinal) && Read(e).Contains("marmalade"));
        var picture = Assert.Single(zip.Entries, e => e.FullName.StartsWith("Notes/pictures/", StringComparison.Ordinal));
        Assert.Contains(Path.GetFileName(picture.FullName), Read(note));
        Assert.DoesNotContain(h[0].Id, picture.FullName); // the one with the blurred spot, not the picture below it
        static string Read(ZipArchiveEntry e) { using var r = new StreamReader(e.Open()); return r.ReadToEnd(); }
    });

    [Fact]
    public void Pictures_of_a_space_are_kept_and_locked_with_their_note() => Ui.Run(() =>
    {
        using var h = new Hand();
        var id = h[0].Id;
        h.S.Stop();
        h.Window.Page!.SaveNow();
        h.App.Store.DropUnusedImages();
        Assert.NotNull(h.App.Store.Get(id));
        // A note with only a shape isn't an empty one
        var shapes = new NoteDoc([new SpaceBlock { Space = new Space { Items = [Item(SpaceKind.Oval, 1, 2, 30, 40)] } }]);
        var only = h.App.Work.NewNote(shapes);
        Assert.Contains("<sh ", h.App.Store.LoadDoc(only.Id));
        h.Window.Show(only);
        Ui.Pump();
        Assert.Single(h.E.Spaces);
    });
}
