using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ReadyNotes.Core;
using ReadyNotes.Documents;
using ReadyNotes.Editing;

namespace ReadyNotes.Tests;

/// <summary>The stickers there are, and the window to pick one from.</summary>
public class StickerLibraryTests
{
    private static List<Sticker> All => [.. Stickers.Topics.SelectMany(t => t.Stickers).Distinct()];
    private static string[] Said(string words) => [.. Stickers.Find(words).Select(s => s.Says)];

    // ---- What there is ------------------------------------------------------------------------------------------------

    [Fact]
    public void There_are_many_for_every_topic() => Ui.Run(() =>
    {
        Assert.True(All.Count > 1900, $"only {All.Count}");
        Assert.Equal(All.Count, All.Select(s => s.Name).Distinct().Count());
        foreach (var topic in new[]
        {
            "Engineering", "Science", "Cooking", "People", "Architecture", "Food", "Desserts", "Transportation", "Buildings", "Pets", "Animals", "Scenery", "Nature", "Ocean", "Sea animals",
            "Finance", "Stocks", "Medicine", "Healthcare", "Automobiles", "Maps", "Navigation",
        })
        {
            var stickers = Stickers.Topics.Single(t => t.Name == topic).Stickers;
            Assert.True(stickers.Count >= 25, $"{topic} has only {stickers.Count}");
            Assert.Equal(stickers.Count, stickers.Distinct().Count());
        }
        Assert.All(Stickers.Topics, t => Assert.True(t.Stickers.Count >= 25, $"{t.Name} has only {t.Stickers.Count}"));
        Assert.All(All, s => { Assert.Same(s, Stickers.Of(s.Name)); Assert.Matches("^[a-z0-9-]+$", s.Name); Assert.False(string.IsNullOrWhiteSpace(s.Says)); });
        Assert.Null(Stickers.Of("something from later"));
        // Everything written in the list is there; nothing is left out on a Windows that has all symbols
        using var list = new StreamReader(typeof(Stickers).Assembly.GetManifestResourceStream("Stickers.txt")!);
        var symbols = Regex.Matches(list.ReadToEnd().Split("# Basics")[1], @"(?<=\| |\n)(?!# )[^\s=|]+ [^|\r\n]+").Count;
        Assert.Equal(symbols, All.Count(s => s.Name.Length > 3 && s.Name[0] == 'u' && s.Name.Skip(1).All(c => c == '-' || char.IsAsciiHexDigit(c))));
    });

    [Fact]
    public void Notes_with_the_first_ones_show_them_as_before()
    {
        string[] pictures = ["smile", "laugh", "love", "cool", "wink", "surprised", "sad", "angry", "check", "cross", "star", "heart", "question", "attention", "warning", "thumb", "pin", "flag", "bulb", "clock", "sun", "cloud", "rainbow", "flower", "leaf", "paw", "balloon", "gift", "crown", "trophy", "coffee", "fire"];
        string[] words = ["great", "thanks", "wow", "nice", "idea", "todo", "done", "important", "urgent", "new"];
        Assert.All(pictures, n => { Assert.Equal(new Size(100, 100), Stickers.Of(n)!.Size); Assert.False(Stickers.Of(n)!.HasWords); });
        Assert.All(words, n => { Assert.Equal(new Size(150, 58), Stickers.Of(n)!.Size); Assert.True(Stickers.Of(n)!.HasWords); });
    }

    [Theory, InlineData(0), InlineData(1), InlineData(2), InlineData(3)]
    public void Every_one_is_drawn_and_fits_its_box(int part) => Ui.Run(() =>
    {
        var seen = new HashSet<string>();
        foreach (var s in All.Where((_, i) => i % 4 == part))
        {
            Assert.True(s.Drawing.IsFrozen);
            var b = s.Drawing.Bounds;
            Assert.True(new Rect(-0.01, -0.01, s.Size.Width + 0.02, s.Size.Height + 0.02).Contains(b), $"{s.Name} goes over its box: {b}");
            Assert.InRange(Math.Max(s.Size.Width, s.Size.Height), 57, 400);
            var flat = SpaceArt.Flat(new Space { Height = s.Size.Height, Width = s.Size.Width, Items = [new() { Kind = SpaceKind.Sticker, Text = s.Name, Width = s.Size.Width, Height = s.Size.Height }] }, new FakeImages(), s.Size.Width, false, 1);
            var pixels = new byte[flat.PixelWidth * flat.PixelHeight * 4];
            flat.CopyPixels(pixels, flat.PixelWidth * 4, 0);
            Assert.True(pixels.Where((_, i) => i % 4 == 3).Count(a => a > 200) > flat.PixelWidth * flat.PixelHeight / 5, $"{s.Name} shows too little");
            Assert.True(seen.Add(Convert.ToBase64String(SHA256.HashData(pixels))), $"{s.Name} looks like another one");
        }
    });

    [Fact]
    public void Where_Windows_lacks_a_symbol_a_card_says_what_it_is() => Ui.Run(() =>
    {
        // The microscope is there; the last sign there can be never is one
        Assert.True(ColorFont.Here!.Has("\U0001F52C")); Assert.True(ColorFont.Here.Layers("\U0001F9D1\u200D\U0001F52C")!.Count > 5);
        Assert.False(ColorFont.Here.Has("\U0010FFFD")); Assert.Null(ColorFont.Here.Layers("\U0010FFFD")); Assert.False(ColorFont.Here.Has("")); Assert.False(ColorFont.Here.Has("A"));
        Assert.False(ColorFont.Here.Has("\U0001F52C\U0001F52C"));
        var card = Stickers.Symbol("\U0010FFFD", "Microscope");
        Assert.Equal(2, card.Count);
        Assert.All(card, p => Assert.False(p.Way.IsEmpty()));
    });

    // ---- Finding them -------------------------------------------------------------------------------------------------

    [Fact]
    public void They_are_found_by_what_they_show_other_words_and_topic()
    {
        Assert.Equal("Red car", Said("car")[0]);
        Assert.Equal(Said("car"), Said("  CAR ")); Assert.Equal(Said("car"), Said("cars"));
        Assert.Contains("SUV", Said("car")); // by another word
        Assert.True(Array.IndexOf(Said("car"), "SUV") < Array.IndexOf(Said("car"), "Carrot")); // the whole word goes before one that begins like it
        Assert.Contains("Stone bridge", Said("bri")); // while it is typed
        Assert.Equal(["Red heart"], Said("heart red")); // every word counts
        Assert.Contains("Ship's wheel", Said("navigation")); Assert.Contains("Heart monitor", Said("healthcare")); // by topic
        foreach (var (words, says) in new[] { ("doctor", "Stethoscope"), ("money", "Piggy bank"), ("stocks", "Bull market"), ("map", "Compass rose"), ("engineer", "Hard hat"), ("dog", "Dog house"), ("sea", "Octopus"), ("cake", "Layer cake"), ("Fe", "Iron"), ("physics", "Prism") }) Assert.Contains(says, Said(words));
        Assert.Empty(Said("xyzzy")); Assert.Empty(Said("car xyzzy")); Assert.Empty(Said("")); Assert.Empty(Said(" ! "));
        Assert.Equal(Said("a").Length, Said("a").Length); Assert.Equal(Stickers.Find("a").Count, Stickers.Find("a").Distinct().Count());
        // Each is found by its own words
        foreach (var s in All) Assert.True(Stickers.Find(s.Says).Contains(s) || !s.Says.Any(char.IsLetterOrDigit), $"{s.Name} isn't found by \"{s.Says}\"");
    }

    // ---- The window to pick one from ----------------------------------------------------------------------------------

    private static void Press(FrameworkElement on, Key key) { on.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(on)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent }); Ui.Pump(); }
    // Another program's window can have the keyboard while the tests run
    private static void HasKeys(StickerTests.Hand h, UIElement on) => Assert.True(on.IsKeyboardFocused || !h.Window.IsActive);
    private static string[] Shown(StickerPicker p) => [.. p.Shown.Select(b => (string)b.ToolTip)];
    private static void Click(System.Windows.Controls.Primitives.ButtonBase b) { b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Ui.Pump(); }

    [Fact]
    public void One_is_picked_by_topic_or_by_words() => Ui.Run(() =>
    {
        using var h = new StickerTests.Hand();
        var p = h.Window.StickerPicker;
        h.E.Focus();
        h.Window.Do("sticker"); Ui.Pump();
        Assert.True(p.IsOpen); HasKeys(h, p.Search);
        // Nothing was used yet, so that topic isn't there
        Assert.Equal(StickerPicker.RecentTopic, p.Topics.First().Tag); Assert.False(p.Topics.First().IsVisible);
        Assert.Equal(["Basics"], p.Topics.Where(t => t.IsChecked == true).Select(t => t.Tag)); Assert.Equal("Basics", p.Title); Assert.Equal(32, p.Shown.Count);
        Assert.Equal(Stickers.Topics.Select(t => t.Name), p.Topics.Skip(1).Select(t => (string)t.Tag));
        foreach (var (name, stickers) in Stickers.Topics)
        {
            Click(p.Topics.Single(t => (string)t.Tag == name));
            Assert.Equal(stickers.Select(s => s.Says), Shown(p));
            Assert.Equal([name], p.Topics.Where(t => t.IsChecked == true).Select(t => t.Tag));
            // Nothing is cut off: there is room for the whole picture in its button
            Assert.All(p.Shown, b => { var i = (Image)b.Content; Assert.True(LayoutInformation.GetLayoutClip(i) == null && i.ActualHeight <= b.ActualHeight - 4 && i.ActualWidth <= b.ActualWidth - 4, $"{b.ToolTip} is cut off: {i.RenderSize} in {b.RenderSize}"); });
        }
        // Words that are typed look in all of them
        p.Search.Text = "bridge"; Ui.Pump();
        Assert.Equal(Said("bridge"), Shown(p)); Assert.Equal($"{p.Shown.Count} stickers", p.Title); Assert.DoesNotContain(p.Topics, t => t.IsChecked == true);
        p.Search.Text = "xyzzy"; Ui.Pump(); Assert.Empty(p.Shown); Assert.StartsWith("No sticker", p.Title); Press(p.Search, Key.Enter); Assert.True(p.IsOpen);
        p.Search.Text = "s"; Ui.Pump(); Assert.Equal(160, p.Shown.Count); Assert.StartsWith("The first 160 of", p.Title);
        // Esc: the words first, then the window; the keyboard is back at the note
        Press(p.Search, Key.Escape); Assert.True(p.IsOpen); Assert.Equal("", p.Search.Text); Assert.Equal(Stickers.Topics[^1].Name, p.Title);
        Press(p.Search, Key.Escape); Assert.False(p.IsOpen); HasKeys(h, h.E); Assert.Null(h.S.Stamping);
        Ui.Wait(300);
        // Enter takes the first one, and it is stamped
        h.Window.Do("sticker"); Ui.Pump();
        Assert.Equal(Stickers.Topics[^1].Name, p.Title); // where it was
        p.Search.Text = "microscope"; Ui.Pump(); Press(p.Search, Key.Enter);
        Assert.False(p.IsOpen); HasKeys(h, h.E); Assert.Equal("u1f52c", h.S.Stamping!.Name);
        h.S.Down(h.On("write")); h.S.Stop(); h.Settle();
        Assert.Equal("u1f52c", h.E.Stamps.Single().Look.Name);
        Ui.Wait(300);
        // Down goes to the stickers, and up from the first row back to the words
        h.Window.Do("sticker"); Ui.Pump(); Press(p.Search, Key.Down); HasKeys(h, p.Shown[0]);
        Press(p.Shown[0], Key.Up); HasKeys(h, p.Search);
        p.IsOpen = false; Ui.Pump(); HasKeys(h, h.E);
    });

    [Fact]
    public void Those_used_last_are_there_first() => Ui.Run(() =>
    {
        using var h = new StickerTests.Hand();
        var (p, s) = (h.Window.StickerPicker, h.App.Work.Settings);
        void Take(string words) { p.Open(h.Window); Ui.Pump(); p.Search.Text = words; Ui.Pump(); Press(p.Search, Key.Enter); h.S.Stop(); }
        Take("excavator"); Take("octopus"); Take("excavator"); Take("congratulations");
        Assert.Equal(["w-congrats", "excavator", "u1f419"], s.Stickers);
        Assert.Equal(s.Stickers, AppSettings.Parse(h.App.Store.Setting("app")).Stickers); // kept for the next time
        p.Open(h.Window); Ui.Pump(); Assert.True(p.Topics.First().IsVisible); Click(p.Topics.First());
        Assert.Equal(["Congratulations", "Excavator", "Octopus"], Shown(p));
        p.IsOpen = false; Ui.Pump();
        // One that isn't known here is passed over; there are never too many
        s.Stickers = ["from-later", .. All.Take(60).Select(a => a.Name)];
        p.Open(h.Window); Ui.Pump(); Assert.Equal(StickerPicker.RecentTopic, p.Title); Assert.Equal(60, p.Shown.Count); p.IsOpen = false; Ui.Pump();
        Take("octopus"); Assert.Equal(40, s.Stickers.Count); Assert.Equal("u1f419", s.Stickers[0]);
        Assert.Empty(AppSettings.Parse("""{"Stickers":null}""").Stickers); Assert.Equal(["star"], AppSettings.Parse("""{"Stickers":["star",null,"","star"]}""").Stickers);
    });

    [Fact]
    public void In_a_picture_space_the_window_leaves_it_open() => Ui.Run(() =>
    {
        using var h = new StickerTests.Hand();
        var layer = h.Window.Spaces;
        h.Window.Do("space"); h.Settle();
        Assert.True(layer.IsActive);
        var p = h.Window.StickerPicker;
        p.Open(h.Window); Ui.Pump(); HasKeys(h, p.Search); Assert.True(layer.IsActive);
        Press(p.Search, Key.Escape); Assert.False(p.IsOpen); Assert.True(layer.IsActive);
    });
}
