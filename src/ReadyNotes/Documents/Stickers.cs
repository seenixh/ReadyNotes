using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace ReadyNotes.Documents;

/// <summary>A sticker to stamp on a note. Notes keep its name, so a name never changes.</summary>
public sealed class Sticker
{
    private const double Rim = 4.5;

    private readonly Lazy<(Drawing Drawing, Size Size)> _made;

    /// <param name="size">What it is drawn in. Without one it is as large as what is drawn, with the longer side 100.</param>
    /// <param name="finds">Words it is found by, besides those that say what it shows.</param>
    internal Sticker(string name, string says, Size? size, bool hasWords, Func<IEnumerable<Part>> parts, string finds = "")
    {
        (Name, Says, HasWords, Finds) = (name, says, hasWords, finds);
        _made = new(() => Make(parts, size));
    }

    public string Name { get; }
    /// <summary>What it shows, in words.</summary>
    public string Says { get; }
    /// <summary>Other words it is found by.</summary>
    public string Finds { get; }
    /// <summary>What it was drawn in: only how wide it is for its height matters.</summary>
    public Size Size => _made.Value.Size;
    /// <summary>Words aren't shown as in a mirror.</summary>
    public bool HasWords { get; }

    /// <summary>It in its <see cref="Size"/>. It can't be changed, so every thread can draw it.</summary>
    public Drawing Drawing => _made.Value.Drawing;

    public void Draw(DrawingContext d, Rect box)
    {
        d.PushTransform(new MatrixTransform(box.Width / Size.Width, 0, 0, box.Height / Size.Height, box.X, box.Y));
        d.DrawDrawing(Drawing);
        d.Pop();
    }

    // Like one that was cut out of paper: a white rim around all of it, and a fine shade around that, so it stands out on white too
    private static (Drawing, Size) Make(Func<IEnumerable<Part>> made, Size? given)
    {
        const double Shade = 0.9, Edge = Rim + Shade, Long = 100;
        var parts = made().ToList();
        var (by, move, size) = (1.0, new Vector(), given ?? new Size(Long, Long));
        if (given == null && parts.Count > 0)
        {
            var all = Rect.Empty;
            foreach (var p in parts) all.Union(p.Line == null ? p.Way.Bounds : p.Way.GetRenderBounds(p.Pen(p.Line, p.Thick)));
            by = (Long - 2 * Edge) / Math.Max(all.Width, all.Height);
            (move, size) = (new Vector(Edge - all.X * by, Edge - all.Y * by), new Size(all.Width * by + 2 * Edge, all.Height * by + 2 * Edge));
        }
        // What is only filled gets its rim in one go
        var filled = new GeometryGroup { FillRule = FillRule.Nonzero };
        foreach (var p in parts.Where(p => p.Line == null)) filled.Children.Add(p.Way);
        var rims = parts.Where(p => p.Line != null).Append(new(filled, Brushes.White, null, 0)).ToList();

        var drawing = new DrawingGroup();
        using (var d = drawing.Open())
        {
            // Holds the place, so that it always fills the same box
            d.DrawRectangle(Brushes.Transparent, null, new Rect(size));
            d.PushTransform(new MatrixTransform(by, 0, 0, by, move.X, move.Y));
            foreach (var (color, wide) in new[] { (Color.FromRgb(0xB4, 0xB4, 0xBA), Edge), (Colors.White, Rim) })
            {
                var brush = new SolidColorBrush(color);
                foreach (var p in rims) d.DrawGeometry(p.Fill == null ? null : brush, p.Pen(brush, p.Thick + 2 * wide / by), p.Way);
            }
            foreach (var p in parts) d.DrawGeometry(p.Fill, p.Line == null ? null : p.Pen(p.Line, p.Thick), p.Way);
            d.Pop();
        }
        drawing.Freeze();
        return (drawing, size);
    }

    internal sealed record Part(Geometry Way, Brush? Fill, Brush? Line, double Thick)
    {
        public Pen Pen(Brush color, double thick) => new(color, thick) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
    }
}

/// <summary>
/// The stickers there are. Which topics there are and what is in them is written in Stickers.txt. Some are drawn here and
/// in Stickers.Drawn.cs; most are Windows' own color symbols, which are never saved with a note or the app, only their names.
/// </summary>
public static partial class Stickers
{
    // The first ones there were. Notes have them with the size they are drawn in, so that never changes
    private static IEnumerable<Sticker> First() =>
    [
        One("smile", "Smile", () => [.. Face(), .. Eyes(), Line("M29,60 Q50,82 71,60", Dark, 5)]),
        One("laugh", "Laugh", () => [.. Face(), Line("M26,44 Q35,32 44,44 M56,44 Q65,32 74,44", Dark, 5), Fill("M26,55 L74,55 Q72,82 50,82 Q28,82 26,55 Z", "#7A2E00"), Fill("M36,75 Q50,63 64,75 Q58,82 50,82 Q42,82 36,75 Z", "#FF7B7B")]),
        One("love", "In love", () => [.. Face(), Heart("#E8364F", 0.29, 19, 27), Heart("#E8364F", 0.29, 52, 27), Fill("M31,60 L69,60 Q66,81 50,81 Q34,81 31,60 Z", "#7A2E00")]),
        One("cool", "Cool", () => [.. Face(), Fill("M15,35 L85,35 L83,43 Q80,59 67,59 Q55,59 53,44 L47,44 Q45,59 33,59 Q20,59 17,43 Z", "#26262B"), Line("M26,41 L22.5,48 M61,41 L57.5,48", "#8C8C96", 3), Line("M34,69 Q52,80 68,66", Dark, 5)]),
        One("wink", "Wink", () => [.. Face(), Oval(35, 42, 5, 7.5, Dark), Line("M56,44 Q65,35 74,44", Dark, 5), Line("M29,60 Q50,82 71,60", Dark, 5)]),
        One("surprised", "Surprised", () => [.. Face(), .. Eyes(), Line("M27,28 Q34,22 41,26 M73,28 Q66,22 59,26", Dark, 3.5), Oval(50, 69, 9, 11.5, "#7A2E00")]),
        One("sad", "Sad", () => [.. Face(), .. Eyes(), Line("M32,74 Q50,56 68,74", Dark, 5), Fill("M74,50 Q84,65 74,69 Q64,65 74,50 Z", "#4AA8EA")]),
        One("angry", "Angry", () => [.. Face("#FF8F5E", "#D9622F"), Oval(36, 48, 5, 6, Dark), Oval(64, 48, 5, 6, Dark), Line("M24,32 L43,41 M76,32 L57,41", Dark, 5), Line("M33,73 Q50,58 67,73", Dark, 5)]),
        One("check", "Check mark", () => [Oval(50, 50, 42, 42, "#35A853"), Line("M28,52 L44,68 L73,35", White, 10)]),
        One("cross", "Cross", () => [Oval(50, 50, 42, 42, "#E5484D"), Line("M34,34 L66,66 M66,34 L34,66", White, 10)]),
        One("star", "Star", () => [new(SpaceArt.Shape(SpaceKind.Star, new Rect(10, 10, 80, 77)), Brush("#FFC928"), Brush("#EBA900"), 4)]),
        One("heart", "Heart", () => [Heart("#F0435A", 1, 0, 0), Line("M21,33 Q22,22 33,21", "#FFB3BE", 5)]),
        One("question", "Question", () => [Oval(50, 50, 42, 42, "#3B82E6"), Words("?", new Rect(20, 22, 60, 56), White)]),
        One("attention", "Attention", () => [Oval(50, 50, 42, 42, "#F2792B"), Line("M50,26 L50,54", White, 11), Oval(50, 73, 6.5, 6.5, White)]),
        One("warning", "Warning", () => [new(Way("M50,16 L88,84 L12,84 Z"), Brush("#FFC928"), Brush("#FFC928"), 9), Line("M50,38 L50,60", "#43330A", 8), Oval(50, 74, 5, 5, "#43330A")]),
        One("thumb", "Thumbs up", () => [Fill("M10,46 L27,46 L27,88 L10,88 Z", "#3B82E6"), new(Way("M32,50 L45,21 Q47,10 56,12 Q67,15 63,31 L60,42 L82,42 Q92,43 90,54 L85,79 Q83,88 73,88 L41,88 Q32,88 32,81 Z"), Brush("#FFD04F"), Brush("#E0A030"), 2.5), Line("M66,57 L88,57 M65,72 L85,72", "#E0A030", 2.5)]),
        One("pin", "Pin", () => Turned(25, [Line("M50,58 L50,91", "#8A8F98", 5), Fill("M33,12 L67,12 L64,20 L64,38 Q75,45 75,58 L25,58 Q25,45 36,38 L36,20 Z", "#E5484D"), Line("M43,22 L43,38", "#F7A3A6", 5)])),
        One("flag", "Flag", () => [Line("M22,12 L22,90", "#6B6F78", 6), Fill("M25,14 Q42,5 57,14 Q72,23 89,15 L89,53 Q72,61 57,52 Q42,43 25,52 Z", "#E5484D")]),
        One("bulb", "Light bulb", () => [Fill("M50,8 C30,8 18,22 18,39 C18,52 29,58 34,70 L66,70 C71,58 82,52 82,39 C82,22 70,8 50,8 Z", "#FFD84D"), Line("M39,43 L45,51 L55,51 L61,43 M45,51 L45,68 M55,51 L55,68", "#C98A00", 3), Fill("M35,72 L65,72 L64,84 Q62,92 50,92 Q38,92 36,84 Z", "#8A8F98"), Line("M37,79 L63,79", "#C9CCD2", 2.5)]),
        One("clock", "Clock", () => [new(Round(50, 50, 38, 38), Brushes.White, Brush("#3B82E6"), 8), Line("M50,50 L50,28 M50,50 L64,59", "#33343A", 5.5), Oval(50, 50, 4.5, 4.5, "#33343A")]),
        One("sun", "Sun", () => [Line(string.Join(" ", Enumerable.Range(0, 8).Select(n => (Math.Cos(n * Math.PI / 4), Math.Sin(n * Math.PI / 4))).Select(p => string.Create(CultureInfo.InvariantCulture, $"M{50 + 33 * p.Item1:0.##},{50 + 33 * p.Item2:0.##} L{50 + 40 * p.Item1:0.##},{50 + 40 * p.Item2:0.##}"))), "#FFB020", 8), Oval(50, 50, 25, 25, "#FFCE3A")]),
        One("cloud", "Cloud", () => [new(Way("M28,76 C15,76 9,67 9,58 C9,47 17,41 26,41 C28,27 40,19 53,21 C64,22 72,30 74,40 C85,40 91,48 91,58 C91,68 84,76 72,76 Z"), Brush("#D3E8FB"), Brush("#8FBDE4"), 3)]),
        One("rainbow", "Rainbow", () => [.. new[] { "#E5484D", "#F2902B", "#FFD43B", "#4CB860", "#3B82E6" }.Select((color, n) => Line(string.Create(CultureInfo.InvariantCulture, $"M{14 + 7 * n},70 A{36 - 7 * n},{36 - 7 * n} 0 0 1 {86 - 7 * n},70"), color, 7.4)), .. Cloud(27), .. Cloud(73)]),
        One("flower", "Flower", () => [.. Enumerable.Range(0, 6).Select(n => Oval(50 + 24 * Math.Sin(n * Math.PI / 3), 50 - 24 * Math.Cos(n * Math.PI / 3), 15, 15, "#F47DB0")), Oval(50, 50, 14, 14, "#FFCE3A")]),
        One("leaf", "Leaf", () => [Fill("M15,85 C8,42 38,10 89,11 C92,60 60,92 15,85 Z", "#4CAF5A"), Line("M13,87 C32,62 52,44 72,28 M39,58 L38,40 M39,58 L58,60", "#2B7A3A", 3.5)]),
        One("paw", "Paw", () => [Fill("M50,48 C36,48 23,64 23,76 C23,87 36,88 50,84 C64,88 77,87 77,76 C77,64 64,48 50,48 Z", "#8A5A3C"), Oval(20, 47, 9, 12, "#8A5A3C"), Oval(39, 26, 9.5, 13, "#8A5A3C"), Oval(61, 26, 9.5, 13, "#8A5A3C"), Oval(80, 47, 9, 12, "#8A5A3C")]),
        One("balloon", "Balloon", () => [Line("M50,74 Q42,82 50,92", "#77777F", 2.5), Fill("M50,64 L43,75 L57,75 Z", "#C7343A"), Oval(50, 38, 27, 30, "#E5484D"), Line("M33,34 Q34,22 43,17", "#F9B4B6", 5)]),
        One("gift", "Gift", () => [Fill("M16,46 L84,46 L84,90 L16,90 Z", "#D93A40"), Fill("M10,32 L90,32 L90,49 L10,49 Z", "#F0646A"), Fill("M43,32 L57,32 L57,90 L43,90 Z", "#FFD43B"), new(Way("M50,32 C28,32 20,10 35,10 C46,10 50,24 50,32 C50,24 54,10 65,10 C80,10 72,32 50,32 Z"), Brush("#FFD43B"), Brush("#E0A800"), 3)]),
        One("crown", "Crown", () => [new(Way("M13,32 L33,51 L50,21 L67,51 L87,32 L80,82 L20,82 Z"), Brush("#FFC928"), Brush("#EBA900"), 3), Oval(13, 30, 5, 5, "#E5484D"), Oval(50, 18, 5.5, 5.5, "#E5484D"), Oval(87, 30, 5, 5, "#E5484D"), Line("M22,73 L78,73", "#EBA900", 3), Oval(50, 62, 5, 5, "#3B82E6")]),
        One("trophy", "Trophy", () => [Line("M29,19 L15,19 Q15,42 34,44 M71,19 L85,19 Q85,42 66,44", "#EBA900", 5), Fill("M45,56 L55,56 L56,76 L44,76 Z", "#EBA900"), Fill("M27,11 L73,11 L71,38 Q66,60 50,61 Q34,60 29,38 Z", "#FFC928"), Fill("M31,75 L69,75 L73,90 L27,90 Z", "#8A5A3C"), Line("M37,19 L38.5,36", "#FFE69A", 5)]),
        One("coffee", "Coffee", () => [Line("M69,49 Q89,46 85,61 Q81,73 66,71", "#B4622C", 6), Fill("M15,41 L71,41 L67,79 Q66,90 55,90 L31,90 Q20,90 19,79 Z", "#CF7A3F"), Line("M31,31 Q25,24 31,18 M44,31 Q38,22 45,13 M57,31 Q51,24 57,18", "#A0A4AC", 4)]),
        One("fire", "Fire", () => [Fill("M52,8 C56,27 82,37 82,63 C82,82 68,93 50,93 C32,93 18,82 18,63 C18,49 26,41 32,31 C34,41 38,45 42,45 C46,35 44,21 52,8 Z", "#F2702B"), Fill("M50,51 C54,61 66,65 66,76 C66,86 59,91 50,91 C41,91 34,86 34,76 C34,67 46,63 50,51 Z", "#FFD43B")]),
        Word("great", "Great!", "#35A853"), Word("thanks", "Thanks", "#DB4A92"), Word("wow", "Wow!", "#F2702B"), Word("nice", "Nice work", "#0F9C8C"), Word("idea", "Idea", "#FFD43B", "#43330A"),
        Word("todo", "To do", "#3B82E6"), Word("done", "Done", "#1F7A4D"), Word("important", "Important", "#E5484D"), Word("urgent", "Urgent", "#A81F2D"), Word("new", "New", "#9A5FD0"),
    ];

    // ---- The library --------------------------------------------------------------------------------------------------

    private sealed record Library(Dictionary<string, Sticker> ByName, List<(string Name, List<Sticker> Stickers)> Topics, Dictionary<string, string> TopicsOf);

    private static readonly Lazy<Library> All = new(Read);
    private static readonly Lazy<IReadOnlyList<(string Name, IReadOnlyList<Sticker> Stickers)>> Offered = new(() =>
        // An older Windows doesn't have all symbols
        [.. All.Value.Topics.Select(t => (t.Name, (IReadOnlyList<Sticker>)[.. t.Stickers.Where(s => SymbolOf(s.Name) is not { } symbol || ColorFont.Here?.Has(symbol) == true)])).Where(t => t.Item2.Count > 0)]);

    /// <summary>By topic, as they are offered. Some are in several topics.</summary>
    public static IReadOnlyList<(string Name, IReadOnlyList<Sticker> Stickers)> Topics => Offered.Value;

    /// <summary>The one with this name; null when a note has one that isn't known here.</summary>
    public static Sticker? Of(string name) => All.Value.ByName.TryGetValue(name, out var sticker) ? sticker : null;

    private static Library Read()
    {
        using var file = typeof(Stickers).Assembly.GetManifestResourceStream("Stickers.txt")!;
        using var reader = new StreamReader(file);
        var byName = First().Concat(Drawn()).Concat(Sets()).ToDictionary(s => s.Name);
        var topics = new List<(string Name, List<string> Names)>();
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith("//") || line.Length == 0) continue;
            if (line.StartsWith("# ")) { topics.Add((line[2..], [])); continue; }
            foreach (var entry in line.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                var names = topics[^1].Names;
                if (entry is ['=', .. var set, '*']) { names.AddRange(byName.Keys.Where(k => k.StartsWith(set, StringComparison.Ordinal))); continue; }
                if (entry is ['=', .. var drawn]) { names.Add(drawn); continue; }
                int space = entry.IndexOf(' ');
                var symbol = space < 0 ? entry : entry[..space];
                var name = NameOf(symbol);
                names.Add(name);
                if (space < 0) continue;
                var (says, finds) = Split(entry[(space + 1)..]);
                byName.Add(name, new(name, says, null, false, () => Symbol(symbol, says), finds));
            }
        }
        var topicsOf = new Dictionary<string, string>();
        foreach (var (topic, names) in topics) foreach (var name in names) topicsOf[name] = topicsOf.TryGetValue(name, out var others) ? $"{others} {topic}" : topic;
        return new(byName, [.. topics.Select(t => (t.Name, t.Names.ConvertAll(n => byName[n])))], topicsOf);
    }

    private static (string Says, string Finds) Split(string words) => words.Split(';', 2, StringSplitOptions.TrimEntries) is [var says, var finds] ? (says, finds) : (words.Trim(), "");

    // A symbol is known by the numbers of its letters: u1f52c is the microscope
    private static string NameOf(string symbol) => "u" + string.Join('-', symbol.EnumerateRunes().Where(r => r.Value != 0xFE0F).Select(r => r.Value.ToString("x", CultureInfo.InvariantCulture)));

    private static string? SymbolOf(string name)
    {
        if (name is not ['u', >= '0' and <= '9' or >= 'a' and <= 'f', ..]) return null;
        var made = new StringBuilder();
        foreach (var letter in name[1..].Split('-'))
        {
            if (!int.TryParse(letter, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int number) || !Rune.IsValid(number)) return null;
            made.Append(new Rune(number));
        }
        return made.ToString();
    }

    // Where Windows doesn't have it, a card says what it is
    internal static List<Sticker.Part> Symbol(string symbol, string says) =>
        ColorFont.Here?.Layers(symbol) is { } layers ? layers.ConvertAll(l => new Sticker.Part(l.Way, l.Fill, null, 0)) : [Box(8, 25, 84, 50, 8, "#E8EBF2"), Words(says, new Rect(14, 38, 72, 24), "#4A4F5C")];

    // ---- Finding them -------------------------------------------------------------------------------------------------

    /// <summary>Those with all of these words, or words that begin like them: first where they are in what it shows, then where another word or its topic has them.</summary>
    public static IReadOnlyList<Sticker> Find(string words)
    {
        var wanted = WordsOf(words);
        if (wanted.Length == 0) return [];
        var found = new Dictionary<string, (int Rank, int At, Sticker Sticker)>();
        foreach (var sticker in Topics.SelectMany(t => t.Stickers))
        {
            if (found.ContainsKey(sticker.Name)) continue;
            if (!Known.TryGetValue(sticker.Name, out var known)) Known[sticker.Name] = known = (WordsOf(sticker.Says), WordsOf(sticker.Finds), WordsOf(All.Value.TopicsOf[sticker.Name]));
            var (says, more, topics) = known;
            int rank = 0;
            foreach (var word in wanted)
            {
                int best = Rank(word);
                // "cars" finds the car as well
                if (best >= Never && word.Length > 3 && word.EndsWith('s')) best = Rank(word[..^1]);
                rank = Math.Max(rank, best);
            }
            if (rank < Never) found[sticker.Name] = (rank, found.Count, sticker);

            // The whole word before words that begin like it
            int Rank(string word) => new[] { Among(says, word), Among(more, word) + 1, Among(topics, word) + 4 }.Min();
        }
        return [.. found.Values.OrderBy(f => f.Rank).ThenBy(f => f.At).Select(f => f.Sticker)];

        static int Among(string[] those, string word) => those.Contains(word) ? 0 : those.Any(t => t.StartsWith(word, StringComparison.Ordinal)) ? 2 : Never;
    }

    private const int Never = 1000;
    [ThreadStatic] private static Dictionary<string, (string[] Says, string[] More, string[] Topics)>? _known;
    private static Dictionary<string, (string[] Says, string[] More, string[] Topics)> Known => _known ??= [];
    private static string[] WordsOf(string text) => text.ToLowerInvariant().Split([' ', ',', '-', ':', '!', '?', '(', ')', '/', '.'], StringSplitOptions.RemoveEmptyEntries);

    // ---- What they are drawn with -------------------------------------------------------------------------------------

    private const string Dark = "#5B3A00", White = "#FFFFFF";

    private static Sticker One(string name, string says, Func<IEnumerable<Sticker.Part>> parts) => new(name, says, new Size(100, 100), false, parts);

    // A label with a fine line in it
    private static Sticker Word(string name, string says, string color, string ink = White) => new(name, says, new Size(150, 58), true, () =>
        [new(new RectangleGeometry(new Rect(6, 6, 138, 46), 12, 12), Brush(color), null, 0), new(new RectangleGeometry(new Rect(10.5, 10.5, 129, 37), 8.5, 8.5), null, Brush(ink == White ? "#80FFFFFF" : "#6643330A"), 1.4), Words(says, new Rect(17, 18.5, 116, 21), ink)]);

    private static Brush Brush(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }

    private static Geometry Way(string way) => Geometry.Parse(way);
    private static Geometry Round(double x, double y, double wide, double high) => new EllipseGeometry(new Point(x, y), wide, high);
    private static Sticker.Part Fill(string way, string color) => new(Way(way), Brush(color), null, 0);
    private static Sticker.Part Line(string way, string color, double thick) => new(Way(way), null, Brush(color), thick);
    private static Sticker.Part Oval(double x, double y, double wide, double high, string color) => new(Round(x, y, wide, high), Brush(color), null, 0);
    private static Sticker.Part[] Face(string color = "#FFD43B", string line = "#E3A600") => [new(Round(50, 50, 41, 41), Brush(color), Brush(line), 3)];
    private static Sticker.Part[] Eyes() => [Oval(35, 42, 5, 7.5, Dark), Oval(65, 42, 5, 7.5, Dark)];
    private static Sticker.Part[] Cloud(double x) => [.. new[] { (-9d, 74d, 8d), (0, 69, 10), (9, 74, 8), (0, 76, 8) }.Select(c => Oval(x + c.Item1, c.Item2, c.Item3, c.Item3, "#DCECFB"))];

    private static Sticker.Part Heart(string color, double size, double x, double y)
    {
        var way = Way("M50,89 C20,65 8,49 8,33 C8,19 18,11 30,11 C40,11 47,17 50,25 C53,17 60,11 70,11 C82,11 92,19 92,33 C92,49 80,65 50,89 Z").Clone();
        way.Transform = new MatrixTransform(size, 0, 0, size, x, y);
        return new(way, Brush(color), null, 0);
    }

    private static IEnumerable<Sticker.Part> Turned(double angle, Sticker.Part[] parts) => parts.Select(p =>
    {
        var way = p.Way.Clone();
        way.Transform = new RotateTransform(angle, 50, 50);
        return p with { Way = way };
    });

    // As large as fits in the box, in the middle of it. A capital letter is as high as the box; a g can reach below it
    private static Sticker.Part Words(string words, Rect box, string color)
    {
        static Geometry Drawn(string text) => new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal), 40, Brushes.Black, 1).BuildGeometry(default);
        var text = Drawn(words);
        var capital = Drawn("H").Bounds;
        double by = Math.Min(box.Width / text.Bounds.Width, box.Height / capital.Height);
        var way = new GeometryGroup { FillRule = FillRule.Nonzero, Children = { text } };
        way.Transform = new MatrixTransform(by, 0, 0, by, box.X + (box.Width - text.Bounds.Width * by) / 2 - text.Bounds.X * by, box.Y + (box.Height - capital.Height * by) / 2 - capital.Y * by);
        return new(way, Brush(color), null, 0);
    }
}
