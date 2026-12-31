using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace ReadyNotes.Documents;

// What Windows has no symbol for, drawn here: tools, science, medicine, the kitchen and buildings. More are in Stickers.Drawn.More.cs.
public static partial class Stickers
{
    private const string Steel = "#C3CAD6", Iron = "#8D97A8", Slate = "#566072", Wood = "#C88A4E", Bark = "#8A5A3C", Red = "#E5484D", DeepRed = "#B5282D", Blue = "#3B82E6", Green = "#35A853",
        Gold = "#FFC928", Amber = "#EBA900", Orange = "#F2802B", Paper = "#F4F6FA", Glass = "#CFEAF7", Water = "#5AB0F0", Sky = "#A9D9F8", Pink = "#F48FB1", Violet = "#9A5FD0", Sand = "#E8C26A", Stone = "#E3DCCB";

    private static IEnumerable<Sticker> Drawn() => [.. Tools(), .. Lab(), .. Health(), .. Kitchen(), .. Sweets(), .. Built(), .. Cars(), .. Ways(), .. Outside(), .. Sea(), .. Living(), .. Money(), .. Desk(), .. Fun()];

    private static Sticker Art(string name, string says, Func<IEnumerable<Sticker.Part>> parts)
    {
        var (shows, finds) = Split(says);
        return new(name, shows, null, false, parts, finds);
    }

    // ---- What they are made of ----------------------------------------------------------------------------------------

    private static Geometry Rounded(double x, double y, double wide, double high, double round) => new RectangleGeometry(new Rect(x, y, wide, high), round, round);
    private static Sticker.Part Box(double x, double y, double wide, double high, double round, string color) => new(Rounded(x, y, wide, high, round), Brush(color), null, 0);
    // White things need a line around them, or they would be lost in the rim
    private static Sticker.Part Card(double x, double y, double wide, double high, double round, string color = White, string line = "#AEB7C6", double thick = 2.4) => new(Rounded(x, y, wide, high, round), Brush(color), Brush(line), thick);
    private static Sticker.Part Edged(string way, string color, string line, double thick) => new(Way(way), Brush(color), Brush(line), thick);
    private static Sticker.Part Dot(double x, double y, double size, string color) => Oval(x, y, size, size, color);
    private static Sticker.Part Ring(double x, double y, double size, string color, double thick) => new(Round(x, y, size, size), null, Brush(color), thick);
    private static Sticker.Part Text(string words, double x, double y, double wide, double high, string color) => Words(words, new Rect(x, y, wide, high), color);

    private static string At(double x, double y, double far, double angle) => string.Create(CultureInfo.InvariantCulture, $"{x + far * Math.Sin(angle * Math.PI / 180):0.###},{y - far * Math.Cos(angle * Math.PI / 180):0.###}");
    // Angles go clockwise, 0 is up
    private static Sticker.Part Arc(double x, double y, double far, double from, double to, string color, double thick) =>
        Line(string.Create(CultureInfo.InvariantCulture, $"M{At(x, y, far, from)} A{far},{far} 0 {(to - from > 180 ? 1 : 0)} 1 {At(x, y, far, to)}"), color, thick);
    private static Sticker.Part Pie(double x, double y, double far, double from, double to, string color) =>
        Fill(string.Create(CultureInfo.InvariantCulture, $"M{x},{y} L{At(x, y, far, from)} A{far},{far} 0 {(to - from > 180 ? 1 : 0)} 1 {At(x, y, far, to)} Z"), color);

    private static Sticker.Part Moved(this Sticker.Part part, Matrix by)
    {
        var way = part.Way.Clone();
        way.Transform = new MatrixTransform(way.Transform.Value * by);
        return part with { Way = way, Thick = part.Thick * Math.Sqrt(Math.Abs(by.Determinant)) };
    }

    private static IEnumerable<Sticker.Part> Spun(int many, double x, double y, double first, params Sticker.Part[] parts) => Enumerable.Range(0, many).SelectMany(i =>
    {
        var turn = Matrix.Identity;
        turn.RotateAt(first + i * 360.0 / many, x, y);
        return parts.Select(p => p.Moved(turn));
    });

    private static IEnumerable<Sticker.Part> Placed(double size, double x, double y, IEnumerable<Sticker.Part> parts) => parts.Select(p => p.Moved(new(size, 0, 0, size, x, y)));
    private static IEnumerable<Sticker.Part> Mirrored(params Sticker.Part[] parts) => parts.Select(p => p.Moved(new(-1, 0, 0, 1, 100, 0)));
    private static IEnumerable<Sticker.Part> Both(params Sticker.Part[] parts) => [.. parts, .. Mirrored(parts)];

    // Only what is inside of a shape
    private static Sticker.Part Within(Geometry shape, string way, string color) => new(Geometry.Combine(shape, Way(way), GeometryCombineMode.Intersect, null), Brush(color), null, 0);
    private static Sticker.Part Stripes(Geometry shape, string way, string color, double thick) => new(Geometry.Combine(shape, Way(way).GetWidenedPathGeometry(new Pen(Brushes.Black, thick)), GeometryCombineMode.Intersect, null), Brush(color), null, 0);
    private static Geometry Thick(string way, double thick) => Way(way).GetWidenedPathGeometry(new Pen(Brushes.Black, thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }).GetOutlinedPathGeometry();
    private static Sticker.Part Shape(Geometry shape, string color) => new(shape, Brush(color), null, 0);

    private static Sticker.Part Cog(double x, double y, double size, int teeth, string color, double hole = 0.36)
    {
        var way = new StringBuilder();
        for (int i = 0; i < teeth; i++)
            foreach (var (at, far) in new[] { (-0.29, 0.77), (-0.17, 1d), (0.17, 1d), (0.29, 0.77) }) way.Append(way.Length == 0 ? 'M' : 'L').Append(At(x, y, size * far, (i + at) * 360 / teeth)).Append(' ');
        return Shape(new GeometryGroup { Children = { Way(way + "Z"), Round(x, y, size * hole, size * hole) } }, color);
    }

    private static Geometry StarWay(double x, double y, double size, int points = 5, double inner = 0.45) => Way("M" + string.Join(" L", Enumerable.Range(0, points * 2).Select(i => At(x, y, i % 2 == 0 ? size : size * inner, i * 180.0 / points))) + " Z");

    // Rows of windows, keys or lights
    private static Sticker.Part Grid(double x, double y, int columns, int rows, double stepX, double stepY, double wide, double high, string color, double round = 0)
    {
        var all = new GeometryGroup();
        for (int i = 0; i < columns * rows; i++) all.Children.Add(Rounded(x + i % columns * stepX, y + i / columns * stepY, wide, high, round));
        return Shape(all, color);
    }

    private static Sticker.Part CrossAt(double x, double y, double size, string color)
    {
        double a = size * 0.32;
        return Fill(string.Create(CultureInfo.InvariantCulture, $"M{x - a},{y - size} L{x + a},{y - size} L{x + a},{y - a} L{x + size},{y - a} L{x + size},{y + a} L{x + a},{y + a} L{x + a},{y + size} L{x - a},{y + size} L{x - a},{y + a} L{x - size},{y + a} L{x - size},{y - a} L{x - a},{y - a} Z"), color);
    }

    private static Sticker.Part[] Sheet() => [Edged("M20,6 L66,6 L82,22 L82,94 L20,94 Z", White, "#AEB7C6", 2.4), Fill("M66,6 L82,22 L66,22 Z", Steel)];
    private static Sticker.Part[] Wheel(double x, double y, double size) => [Dot(x, y, size, "#33343A"), Dot(x, y, size * 0.45, Steel)];

    // ---- Tools and engineering ----------------------------------------------------------------------------------------

    private static IEnumerable<Sticker> Tools() =>
    [
        Art("gears", "Two gears; cogs machine mechanical", () => [Cog(37, 38, 33, 10, Iron), Cog(75, 73, 22, 8, Orange)]),
        Art("blueprint", "Blueprint; plan drawing house construction", () => [Box(6, 16, 84, 66, 2, "#2F6DB5"), Line("M8,32 L84,32 M8,49 L84,49 M8,66 L84,66 M22,18 L22,80 M39,18 L39,80 M56,18 L56,80 M73,18 L73,80", "#5189CC", 1.2), Line("M26,70 L26,44 L47,27 L68,44 L68,70 Z M42,70 L42,55 L52,55 L52,70 M56,50 L62,50", White, 3), Box(84, 12, 11, 74, 5.5, "#1F528F"), Box(86.5, 15, 3, 68, 1.5, "#4C83C4")]),
        Art("dividers", "Drafting compass; circle drawing geometry", () => [Line("M36,62 Q50,70 64,62", Slate, 3.5), Line("M48,24 L28,82", Iron, 7.5), Line("M28,82 L25,94", Slate, 2.6), Line("M52,24 L70,74", Iron, 7.5), Line("M71,76 L74,86", Gold, 8), Line("M75,90 L76,94", "#33343A", 3), Box(45, 3, 10, 14, 3, Slate), Dot(50, 22, 10, Slate), Dot(50, 22, 4, Steel)]),
        Art("caliper", "Caliper; measure thickness vernier", () => [Box(8, 30, 88, 13, 1, Steel), Fill("M8,30 L28,30 L28,43 L22,78 L14,78 L8,50 Z", Iron), Fill("M12,30 L22,30 L22,14 Z", Iron), Fill("M40,30 L50,30 L40,14 Z", Slate), Box(40, 25, 32, 23, 2, Slate), Fill("M40,46 L56,46 L46,78 L40,78 Z", Slate), Box(45, 29, 22, 11, 1, "#CFE3C4"), Text("4.20", 47.5, 31.5, 17, 6, "#33343A"), Line("M77,31 L77,37 M82,31 L82,35 M87,31 L87,37 M92,31 L92,35", Slate, 1.6)]),
        Art("tape", "Tape measure; length meter", () => [Fill("M46,68 L92,68 L92,79 L46,79 Z", Paper), Line("M66,69 L66,74 M72,69 L72,72 M78,69 L78,74 M84,69 L84,72", "#33343A", 1.8), Box(89, 65, 6, 22, 1, Slate), Box(8, 18, 58, 62, 15, Gold), Dot(37, 48, 19, "#33343A"), Dot(37, 48, 9, Gold), Box(50, 24, 12, 8, 3, Amber)]),
        Art("level", "Spirit level; bubble straight horizontal", () => [Box(2, 36, 96, 28, 4, Gold), Box(2, 58, 96, 6, 3, Amber), Box(32, 40, 36, 15, 7.5, "#A6DE6A"), Oval(50, 46.5, 7, 4.6, "#EFFBD9"), Line("M42,41 L42,54 M58,41 L58,54", "#33343A", 2), Dot(16, 47, 6, "#33343A"), Dot(84, 47, 6, "#33343A"), Dot(16, 47, 3, "#A6DE6A"), Dot(84, 47, 3, "#A6DE6A")]),
        Art("drill", "Power drill; cordless screw hole", () => [Line("M84,34 L98,34", Iron, 4.4), Fill("M73,24 L86,29 L86,39 L73,44 Z", Slate), Fill("M18,20 L68,20 Q75,20 75,27 L75,41 Q75,48 68,48 L50,48 L54,76 L30,76 L28,48 L20,48 Q11,48 11,39 L11,28 Q11,20 18,20 Z", Orange), Fill("M50,48 L60,48 Q57,58 52,60 Z", "#33343A"), Line("M22,28 L22,40 M30,28 L30,40 M38,28 L38,40", "#B85A14", 3.4), Box(22, 76, 40, 15, 3, "#33343A"), Box(30, 81, 24, 4, 2, Slate)]),
        Art("multimeter", "Multimeter; volt ampere ohm electric measure", () => [Line("M38,76 Q36,97 16,93 Q4,89 10,62", Red, 3.2), Line("M62,76 Q64,97 84,93 Q96,89 90,62", "#33343A", 3.2), Line("M10,62 L10,46", DeepRed, 6), Line("M90,62 L90,46", Slate, 6), Line("M10,46 L10,36 M90,46 L90,36", Iron, 2.4), Box(26, 5, 48, 76, 7, Gold), Box(31, 11, 38, 19, 3, "#CFE3C4"), Text("12.6", 36, 15.5, 28, 10, "#33343A"), Dot(50, 49, 13, "#33343A"), Line("M50,49 L57,41", White, 3), Dot(38, 73, 3.8, Red), Dot(50, 73, 3.8, Slate), Dot(62, 73, 3.8, "#33343A")]),
        Art("chip", "Microchip; processor cpu computer electronics", () => [Line("M34,12 L34,88 M45,12 L45,88 M55,12 L55,88 M66,12 L66,88 M12,34 L88,34 M12,45 L88,45 M12,55 L88,55 M12,66 L88,66", Iron, 4.4), Box(22, 22, 56, 56, 5, "#2F3440"), Box(32, 32, 36, 36, 3, "#4A5264"), Text("CPU", 37, 45, 26, 11, Steel), Dot(28, 28, 2.4, Steel)]),
        Art("circuit", "Circuit board; electronics pcb", () => [Box(6, 14, 88, 72, 6, "#1F8A5B"), Line("M18,28 L34,28 L44,40 M18,72 L36,72 L46,60 M82,28 L68,28 L56,40 M82,72 L70,72 L56,60 M18,50 L40,50 M60,50 L82,50", "#8BE0B0", 3), Box(36, 36, 28, 28, 2, "#2F3440"), Text("IC", 43, 45, 14, 10, Steel), .. new[] { (18d, 28d), (18, 72), (82, 28), (82, 72), (18, 50), (82, 50) }.Select(p => Dot(p.Item1, p.Item2, 4.6, Gold))]),
        Art("resistor", "Resistor; ohm electronics", () => [Line("M2,50 L98,50", Iron, 4), Fill("M20,39 Q20,33 29,33 Q36,33 38,38 L62,38 Q64,33 71,33 Q80,33 80,39 L80,61 Q80,67 71,67 Q64,67 62,62 L38,62 Q36,67 29,67 Q20,67 20,61 Z", "#E8C58F"), Box(26, 33.5, 6, 33, 0, Bark), Box(42, 38, 5, 24, 0, "#33343A"), Box(53, 38, 5, 24, 0, Red), Box(69, 33.3, 5, 33.4, 0, Amber)]),
        Art("oscilloscope", "Oscilloscope; signal wave electronics", () => [Box(14, 80, 12, 6, 2, Slate), Box(74, 80, 12, 6, 2, Slate), Box(4, 14, 92, 68, 6, Steel), Box(10, 20, 56, 43, 3, "#10342A"), Line("M24,21 L24,62 M38,21 L38,62 M52,21 L52,62 M11,31 L65,31 M11,41.5 L65,41.5 M11,52 L65,52", "#1F5C49", 1), Line("M13,41.5 Q19.5,14 26,41.5 Q32.5,69 39,41.5 Q45.5,14 52,41.5 Q57,64 63,44", "#6BF0A8", 3), Dot(75, 28, 5, Slate), Dot(88, 28, 5, Slate), Dot(75, 43, 5, Slate), Dot(88, 43, 5, Slate), Box(70, 56, 23, 6, 2, Blue), Dot(20, 73, 4, "#33343A"), Dot(34, 73, 4, "#33343A"), Dot(48, 73, 4, "#33343A"), Dot(75, 73, 3.4, Red)]),
        Art("crane", "Tower crane; construction building lift", () => [Line("M80,26 L80,56", "#33343A", 1.8), Box(69, 56, 22, 13, 1, Red), Line("M34,92 L34,24 M46,92 L46,24 M6,25 L94,25", Amber, 4.4), Line("M34,90 L46,78 L34,66 L46,54 L34,42 L46,28 M40,7 L8,24 M40,7 L92,24 M40,7 L40,24", Amber, 2.6), Box(47, 27, 13, 13, 1.5, Blue), Box(6, 27, 15, 13, 1.5, Slate), Box(22, 89, 36, 7, 1.5, Slate)]),
        Art("excavator", "Excavator; digger construction machine", () => [Line("M54,56 L70,20 L89,40", Amber, 8), Line("M89,40 L85,62", Amber, 6), Fill("M73,59 L95,59 L92,76 Q78,82 70,70 Z", Slate), Fill("M12,50 L58,50 L60,71 L12,71 Z", Gold), Fill("M32,24 L52,24 Q56,24 57,28 L60,52 L32,52 Z", Gold), Fill("M37,29 L51,29 L54,47 L37,47 Z", Sky), Box(8, 72, 58, 18, 9, "#33343A"), Dot(18, 81, 5, Iron), Dot(37, 81, 5, Iron), Dot(56, 81, 5, Iron)]),
        Art("beam", "Steel beam; girder profile construction", () => [Fill("M34,40 L90,16 L90,50 L34,74 Z", "#8F2A23"), Fill("M36,74 L84,53 L94,53 L50,74 Z", "#F08A80"), Fill("M8,28 L52,8 L94,8 L50,28 Z", "#F08A80"), Fill("M50,28 L94,8 L94,18 L50,39 Z", "#B5382F"), Fill("M50,74 L94,53 L94,64 L50,85 Z", "#B5382F"), Fill("M8,28 L50,28 L50,39 L35,39 L35,74 L50,74 L50,85 L8,85 L8,74 L23,74 L23,39 L8,39 Z", "#D9544D")]),
        Art("truss", "Truss; roof bridge construction statics", () => [Fill("M6,68 L-2,84 L14,84 Z", Slate), Fill("M94,68 L86,84 L102,84 Z", Slate), Line("M6,68 L94,68 M6,68 L28,32 L72,32 L94,68 M28,32 L28,68 M50,32 L50,68 M72,32 L72,68 M28,32 L50,68 L72,32", "#4F79B0", 5), .. new[] { (6d, 68d), (28, 68), (50, 68), (72, 68), (94, 68), (28, 32), (50, 32), (72, 32) }.Select(p => Dot(p.Item1, p.Item2, 4.4, "#2C4F7E"))]),
        Art("pipe", "Pipe; plumbing tube water", () => [Fill("M12,22 L54,22 Q80,22 80,48 L80,84 L56,84 L56,52 Q56,46 50,46 L12,46 Z", "#7FB2DE"), Line("M20,29 L54,29 Q71,30 73,47", "#C5E0F5", 4.4), Box(5, 17, 11, 34, 2, "#4F7FB0"), Box(51, 80, 34, 11, 2, "#4F7FB0")]),
        Art("valve", "Valve; pipe tap wheel water gas", () => [Box(3, 54, 94, 24, 2, "#7FB2DE"), Box(12, 48, 10, 36, 2, "#4F7FB0"), Box(78, 48, 10, 36, 2, "#4F7FB0"), Line("M27,60 L73,60", "#C5E0F5", 4), Fill("M34,56 L41,36 L59,36 L66,56 Z", "#4F7FB0"), Box(46, 18, 8, 20, 1, Iron), Box(20, 11, 60, 11, 5.5, Red), Dot(50, 16.5, 4, DeepRed)]),
        Art("gauge", "Pressure gauge; manometer measure", () => [Box(41, 84, 18, 14, 2, Amber), new(Round(50, 46, 41, 41), Brushes.White, Brush(Slate), 7), Arc(50, 46, 29, -130, -20, Green, 6), Arc(50, 46, 29, -10, 60, Gold, 6), Arc(50, 46, 29, 70, 130, Red, 6), Line("M50,46 L65,28", "#33343A", 4.4), Dot(50, 46, 5.4, "#33343A"), Text("bar", 42, 62, 16, 7, Slate)]),
        Art("motor", "Electric motor; machine drive", () => [Box(76, 45, 21, 10, 2, Iron), Box(22, 73, 16, 9, 1, Slate), Box(54, 73, 16, 9, 1, Slate), Box(34, 14, 26, 15, 2, "#33343A"), Box(16, 26, 58, 48, 8, Blue), Line("M31,30 L31,70 M39,30 L39,70 M47,30 L47,70 M55,30 L55,70 M63,30 L63,70", "#2A62B5", 3.4), Box(6, 31, 16, 38, 5, Slate), Box(70, 33, 10, 34, 3, Slate)]),
        Art("robotarm", "Robot arm; automation machine factory", () => [Box(72, 58, 14, 13, 1, Gold), Line("M79,40 L69,46 L69,62 M79,40 L89,46 L89,62", Slate, 4.4), Line("M69,20 L79,40", Slate, 7), Fill("M20,84 L50,84 L45,64 L25,64 Z", Amber), Line("M35,64 L27,30", Orange, 12), Line("M27,30 L69,20", Orange, 10), Dot(35, 64, 9, "#33343A"), Dot(27, 30, 9, "#33343A"), Dot(69, 20, 7, "#33343A"), Dot(35, 64, 3.4, Steel), Dot(27, 30, 3.4, Steel), Box(10, 83, 50, 12, 3, Slate)]),
        Art("printer3d", "3D printer; print model", () => [Line("M14,86 L14,12 L86,12 L86,86", Slate, 7), Box(5, 83, 90, 12, 3, "#33343A"), Box(22, 76, 56, 6, 1, Iron), Box(37, 58, 27, 18, 1, Blue), Line("M38,64 L63,64 M38,70 L63,70", "#2A62B5", 1.6), Box(13, 32, 74, 6, 1, Iron), Box(40, 24, 21, 22, 2, Orange), Fill("M45,46 L56,46 L52,55 L49,55 Z", "#33343A"), Dot(82, 89, 2.4, "#6BF0A8")]),
        Art("windturbine", "Wind turbine; energy electricity power", () => [Fill("M47,44 L53,44 L57,97 L43,97 Z", Iron), .. Spun(3, 50, 40, 12, Fill("M47,40 Q44,18 50,0 Q58,20 53,40 Z", "#AFC6DE")), Dot(50, 40, 6, Slate)]),
        Art("solarpanel", "Solar panel; energy sun electricity", () => [Box(46, 62, 8, 24, 1, Slate), Box(30, 84, 40, 7, 3, Slate), Edged("M23,18 L77,18 L95,64 L5,64 Z", "#2458A6", Steel, 4.4), Line("M14.5,41 L85.5,41 M41,18 L35,64 M59,18 L65,64", "#9CC3F0", 2.4)]),
        Art("pylon", "Power pylon; high voltage electricity line", () => [Line("M44,8 L30,95 M56,8 L70,95 M44,8 L56,8 M16,28 L84,28 M22,46 L78,46 M16,28 L44,16 M84,28 L56,16 M22,46 L41,34 M78,46 L59,34", Slate, 3.6), Line("M41,28 L60,46 L35,66 L70,92 M59,28 L40,46 L65,66 L30,92", Iron, 2.6), Line("M17,30 L17,37 M83,30 L83,37 M23,48 L23,55 M77,48 L77,55", "#7FB2DE", 4)]),
        Art("watertower", "Water tower; tank", () => [Line("M28,60 L20,95 M72,60 L80,95 M50,62 L50,95 M24,78 L76,78 M28,62 L50,78 L72,62 M22,93 L50,78 L78,93", Slate, 3.6), Fill("M18,34 L82,34 L82,48 Q80,63 50,64 Q20,63 18,48 Z", "#7FB2DE"), Line("M18,45 L82,45", "#4F7FB0", 3.4), Fill("M10,35 L50,8 L90,35 Z", Red)]),
        Art("hardhat", "Hard hat; helmet safety construction engineer", () => [Fill("M12,66 Q12,24 50,24 Q88,24 88,66 Z", Gold), Fill("M39,66 L41,22 Q50,14 59,22 L61,66 Z", Amber), Line("M25,58 Q26,44 33,38 M75,58 Q74,44 67,38", "#FFE69A", 4), Box(2, 63, 96, 13, 6.5, Amber)]),
    ];

    // ---- Science ------------------------------------------------------------------------------------------------------

    private static Sticker.Part[] Plot(params Sticker.Part[] lines) => [Card(4, 4, 92, 92, 5), Line("M10,28 L90,28 M10,50 L90,50 M10,72 L90,72 M28,10 L28,90 M50,10 L50,90 M72,10 L72,90", "#DCE6F2", 1.6), .. lines];

    private static IEnumerable<Sticker> Lab() =>
    [
        Art("flask", "Flask; erlenmeyer chemistry lab", () => [Fill("M39,10 L61,10 L61,36 L87,82 Q91,93 80,93 L20,93 Q9,93 13,82 L39,36 Z", Glass), Fill("M28,56 L72,56 L87,82 Q91,93 80,93 L20,93 Q9,93 13,82 Z", "#3CCB7F"), Box(34, 5, 32, 8, 4, "#8FC3DC"), Dot(40, 76, 5, "#B5F5D0"), Dot(57, 67, 3.6, "#B5F5D0"), Dot(65, 82, 5.6, "#B5F5D0"), Line("M46,20 L46,37 L42,45", White, 3.4)]),
        Art("beaker", "Beaker; chemistry lab glass", () => [Fill("M12,10 L84,10 L79,20 L79,84 Q79,93 70,93 L30,93 Q21,93 21,84 L21,20 Z", Glass), Fill("M21,46 L79,46 L79,84 Q79,93 70,93 L30,93 Q21,93 21,84 Z", Water), Line("M62,32 L72,32 M66,44 L72,44 M62,56 L72,56 M66,68 L72,68 M62,80 L72,80", White, 3.2), Dot(36, 64, 4, "#BFE3FB"), Dot(46, 78, 5, "#BFE3FB")]),
        Art("roundflask", "Round flask; chemistry lab boiling", () => [Box(41, 8, 18, 36, 1, Glass), Dot(50, 63, 31, Glass), Fill("M19.5,58 A31,31 0 1 0 80.5,58 Z", "#B36BE8"), Box(36, 4, 28, 8, 4, "#8FC3DC"), Dot(40, 74, 5, "#E2C4FA"), Dot(57, 68, 3.6, "#E2C4FA"), Dot(62, 80, 4.4, "#E2C4FA"), Line("M29,52 Q32,43 39,39", White, 3.4)]),
        Art("burner", "Bunsen burner; flame lab gas", () => [Line("M56,78 L92,78", Orange, 5.4), Box(42, 44, 16, 44, 2, Iron), Box(38, 64, 24, 9, 2, Amber), Box(22, 85, 56, 10, 5, Slate), Fill("M50,2 Q71,24 64,39 Q59,47 50,47 Q41,47 36,39 Q29,24 50,2 Z", Blue), Fill("M50,20 Q60,31 57,39 Q55,45 50,45 Q45,45 43,39 Q40,31 50,20 Z", "#BFE3FB")]),
        Art("molecule", "Molecule; atoms chemistry", () => [Line("M48,52 L22,24 M48,52 L78,28 M48,52 L38,86 M78,28 L93,52", Iron, 6), Dot(48, 52, 17, "#4A5264"), Dot(22, 24, 13, Red), Dot(78, 28, 13, Blue), Dot(38, 86, 10, Gold), Dot(93, 52, 8, "#3CCB7F"), Dot(42, 46, 4.6, Iron), Dot(18, 20, 3.6, "#F9B3B5"), Dot(74, 24, 3.6, "#B5D3FA")]),
        Art("water", "Water molecule; h2o chemistry", () => [Dot(20, 68, 18, Steel), Dot(80, 68, 18, Steel), Dot(50, 40, 29, Red), Text("O", 38, 30, 24, 20, White), Text("H", 13, 61, 14, 14, Slate), Text("H", 73, 61, 14, 14, Slate)]),
        Art("benzene", "Benzene ring; chemistry organic hexagon", () => [Edged("M50,6 L88,28 L88,72 L50,94 L12,72 L12,28 Z", Paper, "#4A5264", 6.4), Ring(50, 50, 23, "#4A5264", 5)]),
        Art("graph", "Graph of a function; parabola curve axes", () => Plot(Line("M14,72 L90,72 M50,90 L50,12", Slate, 3.4), Fill("M88,66 L95,72 L88,78 Z", Slate), Fill("M44,14 L50,7 L56,14 Z", Slate), Line("M22,16 Q50,128 78,16", Red, 4.4))),
        Art("sine", "Sine wave; curve signal frequency", () => Plot(Line("M10,50 L88,50 M14,14 L14,88", Slate, 3.4), Fill("M86,44 L94,50 L86,56 Z", Slate), Line("M14,50 Q23.5,0 33,50 Q42.5,100 52,50 Q61.5,0 71,50 Q78,86 85,60", Blue, 4.4))),
        Art("prism", "Prism; light rainbow physics optics", () => [Line("M0,64 L35,50", Iron, 4), .. new[] { Red, Orange, Gold, Green, Blue, Violet }.Select((c, i) => Fill(string.Create(CultureInfo.InvariantCulture, $"M62,{42 + i * 1.6} L102,{44 + i * 6} L102,{50 + i * 6} L62,{44 + i * 1.6} Z"), c)), Edged("M50,14 L86,80 L14,80 Z", Glass, "#7FB8D6", 4), Line("M35,50 L62,46", White, 3)]),
        Art("pendulum", "Pendulum; swing physics", () => [Line("M50,14 L22,68", Steel, 2.6), Dot(20, 72, 12, Steel), Line("M50,14 L78,68", Slate, 2.6), Dot(80, 72, 13, Amber), Dot(76, 68, 4, "#FFE69A"), Line("M36,84 Q50,89 64,84", Iron, 3), Box(16, 6, 68, 9, 3, Bark)]),
        Art("emc2", "E = mc²; energy einstein physics formula", () => [Text("E=mc²", 0, 30, 100, 40, Blue)]),
        Art("cell", "Cell; biology nucleus", () => [new(Round(50, 50, 45, 38), Brush("#F9C5D3"), Brush("#E0708F"), 5), Dot(56, 47, 15, Violet), Dot(60, 44, 6, "#6E3BA3"), Oval(26, 40, 8, 4.4, Orange), Oval(34, 68, 9, 4.6, Orange), Oval(74, 70, 8, 4.4, "#3CCB7F"), Dot(24, 56, 3.4, Blue), Dot(52, 74, 3.4, Blue), Dot(80, 48, 3, Blue), Dot(42, 28, 3.4, Blue)]),
        Art("virus", "Virus; germ disease", () => [.. Spun(10, 50, 50, 0, Line("M50,50 L50,10", "#4C9A32", 5), Dot(50, 9, 6, "#4C9A32")), Dot(50, 50, 29, "#6CC24A"), Dot(40, 42, 7, "#4C9A32"), Dot(61, 40, 4.6, "#4C9A32"), Dot(56, 62, 8, "#4C9A32"), Dot(36, 61, 4, "#4C9A32")]),
    ];

    // ---- Medicine -----------------------------------------------------------------------------------------------------

    private static IEnumerable<Sticker> Health() =>
    [
        Art("medbottle", "Medicine bottle; pills prescription drug", () => [Box(20, 24, 60, 70, 9, Orange), Box(20, 42, 60, 34, 0, White), CrossAt(35, 59, 9, Red), Line("M52,52 L72,52 M52,59 L72,59 M52,66 L64,66", Iron, 3), Box(24, 5, 52, 19, 4, Steel), Line("M34,9 L34,20 M42,9 L42,20 M50,9 L50,20 M58,9 L58,20 M66,9 L66,20", Iron, 2.6)]),
        Art("blister", "Blister pack; pills tablets medicine", () => [Box(12, 6, 76, 88, 7, Steel), .. from x in new[] { 32d, 68 } from y in new[] { 25d, 50, 75 } select Dot(x, y, 12, x < 50 && y > 60 ? Iron : "#EDF0F5"), .. from x in new[] { 32d, 68 } from y in new[] { 25d, 50, 75 } where x > 50 || y < 60 select Dot(x, y, 8.6, "#F07C80"), Line("M50,12 L50,88", Iron, 1.6)]),
        Art("dropper", "Dropper; pipette drops liquid", () => [.. Turned(32, [Fill("M40,8 Q40,-4 50,-4 Q60,-4 60,8 L61,24 L39,24 Z", Red), Fill("M42,31 L58,31 L57,68 L52,82 L48,82 L43,68 Z", Glass), Fill("M42.6,50 L57.4,50 L57,68 L52,82 L48,82 L43,68 Z", Water), Box(34, 23, 32, 9, 4, Slate)]), Fill("M31,88 Q39,99 31,105 Q23,99 31,88 Z", Water)]),
        Art("infusion", "Drip; infusion iv hospital", () => [Line("M74,94 L74,7 L38,7 L38,14", Iron, 4.4), Line("M56,94 L92,94", Slate, 6), Line("M38,64 L38,76 Q39,88 50,84 Q60,78 62,96", "#7FB8D6", 3), Fill("M18,14 L58,14 L58,54 Q58,65 47,65 L29,65 Q18,65 18,54 Z", Glass), Fill("M18,34 L58,34 L58,54 Q58,65 47,65 L29,65 Q18,65 18,54 Z", "#8CC9F2"), CrossAt(38, 46, 10, Red)]),
        Art("kidneys", "Kidneys; organ urology", () => [.. Both(Line("M41,50 Q49,58 47,96", "#F0C36A", 5), Fill("M34,8 Q8,8 6,44 Q6,82 28,86 Q44,87 41,68 Q35,54 41,42 Q52,12 34,8 Z", "#C8504D"), Line("M18,26 Q12,40 14,56", "#E88784", 5))]),
        Art("neuron", "Nerve cell; neuron brain synapse", () => [Line("M28,30 L8,10 M28,30 L6,34 M28,30 L30,4 M28,30 L48,12 M28,30 L12,52 M12,12 L4,16 M31,14 L38,5", Violet, 4), Line("M28,30 L78,78", "#7A45B0", 4), Line("M40,41 L47,48 M52,53 L59,60 M64,64 L71,71", Gold, 10), Line("M78,78 L95,74 M78,78 L92,92 M78,78 L74,96", "#7A45B0", 4), Dot(95, 74, 4, "#7A45B0"), Dot(92, 92, 4, "#7A45B0"), Dot(74, 96, 4, "#7A45B0"), Dot(28, 30, 14, Violet), Dot(28, 30, 6, "#5D2F8F")]),
        Art("bloodcells", "Blood cells; hematology", () => [Oval(30, 34, 27, 21, Red), Oval(30, 34, 13, 9, DeepRed), Oval(68, 70, 27, 21, Red), Oval(68, 70, 13, 9, DeepRed), Dot(76, 28, 17, "#DCD0F2"), Dot(72, 26, 6, Violet), Dot(80, 32, 6, Violet), Dot(22, 74, 6, Gold), Dot(34, 86, 4.6, Gold)]),
        Art("rx", "Prescription; rx medicine pharmacy", () => [Box(6, 6, 88, 88, 16, "#1E8C7A"), Text("Rx", 20, 30, 60, 40, White)]),
        Art("medcross", "Medical cross; health aid", () => [Box(6, 6, 88, 88, 16, Red), CrossAt(50, 50, 30, White)]),
        Art("firstaid", "First-aid kit; emergency bandage", () => [Line("M34,28 L34,15 L66,15 L66,28", Slate, 6.4), Box(4, 26, 92, 62, 9, Red), Box(14, 26, 7, 62, 0, DeepRed), Box(79, 26, 7, 62, 0, DeepRed), Dot(50, 57, 23, White), CrossAt(50, 57, 15, Red)]),
        Art("heartbeat", "Heartbeat; pulse cardio ecg", () => [Heart(Red, 1, 0, 0), Line("M9,46 L30,46 L38,30 L49,64 L57,40 L62,46 L91,46", White, 5)]),
        Art("chart", "Patient chart; clipboard medical report", () => [Box(14, 10, 72, 86, 7, Bark), Box(21, 20, 58, 69, 2, White), Box(35, 4, 30, 15, 4, Iron), CrossAt(34, 36, 8, Red), Line("M48,32 L70,32 M48,40 L64,40 M30,76 L70,76 M30,83 L56,83", Steel, 3.4), Line("M28,59 L39,59 L44,49 L51,68 L56,59 L72,59", Red, 3.4)]),
        Art("eyechart", "Eye chart; vision test optician", () => [Card(16, 3, 68, 94, 4), Text("E", 38, 11, 24, 21, "#33343A"), Text("F P", 32, 39, 36, 14, "#33343A"), Text("T O Z", 28, 59, 44, 11, "#33343A"), Line("M26,74.5 L74,74.5", Red, 2), Text("L P E D", 28, 79, 44, 8.4, "#33343A")]),
        Art("hospitalbed", "Hospital bed; patient", () => [Line("M8,28 L8,84 M93,46 L93,84", Iron, 5.4), Line("M10,72 L92,72", Iron, 5.4), Box(10, 56, 82, 13, 3, "#DCE6F2"), Box(12, 42, 25, 16, 7, Sky), Fill("M36,46 L84,46 Q91,46 91,53 L91,66 L36,66 Z", Water), Fill("M36,46 L45,46 L45,66 L36,66 Z", "#BFE3FB"), Dot(8, 88, 6, "#33343A"), Dot(93, 88, 6, "#33343A"), Line("M8,28 L20,28", Iron, 5)]),
        Art("monitor", "Heart monitor; vital signs pulse ecg", () => [Box(41, 72, 18, 14, 0, Iron), Box(26, 84, 48, 9, 4, Slate), Box(3, 10, 94, 66, 7, Slate), Box(10, 17, 80, 52, 3, "#12242E"), Line("M14,34 L28,34 L33,24 L40,46 L45,34 L62,34", "#6BF0A8", 3.2), Line("M14,56 Q20,48 26,56 T38,56 T50,56 T62,56", Water, 3), Text("72", 69, 25, 17, 12, "#6BF0A8"), Text("98", 69, 48, 17, 12, Water)]),
    ];

    // ---- The kitchen --------------------------------------------------------------------------------------------------

    private static Sticker.Part Steam(double x, double y) => Line(string.Create(CultureInfo.InvariantCulture, $"M{x},{y} q-5,-6 0,-11 q5,-5 0,-11 M{x + 13},{y} q-5,-6 0,-11 q5,-5 0,-11"), "#A9B4C4", 3.4);

    private static IEnumerable<Sticker> Kitchen() =>
    [
        Art("chefhat", "Chef's hat; cook kitchen", () => [new(Way("M25,90 L25,56 Q6,52 8,34 Q12,16 30,20 Q36,6 50,6 Q64,6 70,20 Q88,16 92,34 Q94,52 75,56 L75,90 Z"), Brush(Paper), Brush("#AEB7C6"), 3), Line("M26,76 L74,76", "#AEB7C6", 3), Line("M38,52 L39,67 M50,52 L50,67 M62,52 L61,67", Steel, 3.4)]),
        Art("pan", "Frying pan; skillet cook", () => [.. Turned(-35, [Box(62, 44, 46, 12, 6, Bark), Box(62, 45, 12, 10, 1, Iron), Dot(36, 50, 36, "#33343A"), Dot(36, 50, 28, "#4F5768"), Arc(36, 50, 21, -80, -20, Iron, 4)])]),
        Art("saucepan", "Saucepan; pot cook", () => [Steam(32, 15), Box(66, 42, 33, 9, 4.5, "#33343A"), Fill("M8,38 L70,38 L68,78 Q67,87 57,87 L21,87 Q11,87 10,78 Z", Iron), Line("M18,48 L19,74", Steel, 4), Fill("M5,40 Q8,25 39,25 Q70,25 73,40 Z", Steel), Dot(39, 22, 5, "#33343A")]),
        Art("stockpot", "Cooking pot; casserole soup stew", () => [Box(2, 46, 18, 11, 5, "#33343A"), Box(80, 46, 18, 11, 5, "#33343A"), Box(13, 34, 74, 56, 10, Red), Line("M25,48 L25,76", "#F58A8E", 5), Fill("M14,31 Q18,13 50,13 Q82,13 86,31 Z", "#F0646A"), Box(8, 28, 84, 10, 5, DeepRed), Dot(50, 10, 6, "#33343A")]),
        Art("cuttingboard", "Cutting board; vegetables chop", () => [Box(4, 18, 72, 66, 9, Wood), Box(68, 40, 28, 22, 8, Wood), Dot(86, 51, 4.6, Bark), Line("M14,28 L44,28 M50,76 L68,76", "#A86F38", 2.6), Dot(26, 46, 11, Red), Dot(26, 46, 7.6, "#F9B3B5"), Dot(26, 46, 2.6, Red), Dot(47, 40, 8.6, "#4C9A32"), Dot(47, 40, 6, "#C9EFA8"), Dot(56, 54, 8.6, "#4C9A32"), Dot(56, 54, 6, "#C9EFA8"), Fill("M16,68 L48,62 Q53,64 49,70 L18,74 Z", Orange), Line("M50,66 L60,68 M50,66 L59,62", Green, 3)]),
        Art("whisk", "Whisk; stir beat eggs baking", () => [.. Turned(38, [new(Round(50, 28, 21, 29), null, Brush(Iron), 3.6), new(Round(50, 28, 10, 29), null, Brush(Iron), 3.6), Box(45, 54, 10, 10, 2, Slate), Box(43, 60, 14, 42, 6, Red)])]),
        Art("rollingpin", "Rolling pin; dough baking", () => [.. Turned(-38, [Box(-4, 44, 22, 12, 6, Bark), Box(82, 44, 22, 12, 6, Bark), Box(15, 36, 70, 28, 7, Wood), Line("M23,44 L74,44", "#E9BC8A", 4.6)])]),
        Art("ladle", "Ladle; soup spoon", () => [Line("M66,56 Q72,26 88,8", Iron, 6.4), Fill("M12,56 L72,56 Q70,92 42,92 Q14,92 12,56 Z", Steel), Oval(42, 56, 30, 8, Orange), Dot(34, 55, 3, Green), Dot(50, 57, 3, Red), Line("M20,68 Q23,80 32,84", White, 3.4)]),
        Art("spatula", "Spatula; turner cook", () => [.. Turned(38, [Box(46, 44, 8, 22, 1, Iron), Box(44, 60, 12, 42, 6, "#33343A"), Fill("M32,-2 L68,-2 L63,40 Q62,46 57,46 L43,46 Q38,46 37,40 Z", Steel), Line("M43,8 L44,34 M50,8 L50,34 M57,8 L56,34", Slate, 3.6)])]),
        Art("mixbowl", "Mixing bowl; batter dough baking", () => [Line("M58,44 L82,8", Bark, 7), Fill("M6,44 L94,44 Q90,92 50,92 Q10,92 6,44 Z", "#4FA9DC"), Fill("M8,56 L92,56 Q91,62 88,68 L12,68 Q9,62 8,56 Z", "#BFE3FB"), Oval(50, 44, 44, 9, "#3B8FC2"), Oval(50, 45, 37, 6.4, "#FBE3A8")]),
        Art("measurecup", "Measuring cup; liter milliliter", () => [Line("M72,28 L92,28 L89,66 L70,66", "#8FC3DC", 6.4), Fill("M6,10 L78,10 L73,86 Q72,93 65,93 L25,93 Q18,93 17,86 L13,20 Z", Glass), Fill("M14.6,46 L75.6,46 L73,86 Q72,93 65,93 L25,93 Q18,93 17,86 Z", "#FBCB8E"), Line("M22,30 L38,30 M23,46 L32,46 M24,60 L40,60 M25,74 L34,74", Red, 3.4)]),
        Art("scale", "Kitchen scale; weigh grams", () => [Fill("M20,44 L80,44 L90,86 Q91,93 84,93 L16,93 Q9,93 10,86 Z", "#3FA39B"), Dot(50, 69, 19, White), Arc(50, 69, 14, -120, 120, Iron, 2.6), Line("M50,69 L59,59", Red, 3.4), Dot(50, 69, 3.4, "#33343A"), Box(44, 36, 12, 10, 0, Slate), Fill("M4,20 L96,20 Q92,37 74,38 L26,38 Q8,37 4,20 Z", Steel), Dot(38, 13, 10, Red), Dot(57, 14, 9, "#6CC24A")]),
        Art("grater", "Grater; cheese", () => [Line("M35,22 Q34,6 50,6 Q66,6 65,22", "#33343A", 7), Fill("M29,20 L71,20 L84,94 L16,94 Z", Steel), Fill("M71,20 L84,94 L74,94 L64,20 Z", Iron), Line("M36,34 L41,34 M50,34 L55,34 M34,45 L39,45 M50,45 L55,45 M32,56 L38,56 M49,56 L55,56 M30,67 L36,67 M48,67 L54,67 M28,78 L35,78 M48,78 L55,78", Slate, 4.4)]),
        Art("mixer", "Stand mixer; baking dough", () => [Box(12, 82, 78, 12, 5, DeepRed), Fill("M62,34 L86,34 L88,84 L64,84 Z", Red), Line("M37,40 L37,66", Iron, 6), Fill("M14,54 L60,54 Q60,80 46,83 L28,83 Q14,80 14,54 Z", Steel), Line("M20,62 Q22,74 28,78", White, 3.4), Fill("M12,24 Q12,10 26,10 L76,10 Q90,10 90,26 L88,42 L22,42 Q12,42 12,32 Z", "#F0646A"), Dot(76, 26, 5, White)]),
        Art("blender", "Blender; smoothie shake", () => [Line("M72,24 L88,26 L84,54 L69,54", "#8FC3DC", 5.4), Fill("M22,14 L76,14 L69,66 L29,66 Z", Glass), Fill("M24.6,32 L73.4,32 L69,66 L29,66 Z", "#EE7BA8"), Dot(40, 48, 4, "#F9C5D3"), Dot(56, 42, 3.4, "#F9C5D3"), Dot(54, 56, 4, "#F9C5D3"), Box(20, 5, 58, 11, 4, "#33343A"), Fill("M27,66 L71,66 L79,95 L19,95 Z", Slate), Dot(49, 81, 7, Red)]),
        Art("oven", "Oven; stove bake cook", () => [Box(6, 4, 88, 92, 6, Steel), Box(6, 4, 88, 20, 6, Slate), Dot(20, 14, 4.6, White), Dot(34, 14, 4.6, White), Dot(66, 14, 4.6, White), Dot(80, 14, 4.6, White), Box(43, 10, 14, 8, 1, "#6BF0A8"), Box(14, 32, 72, 54, 5, "#33343A"), Box(22, 47, 56, 32, 3, "#F2A23A"), Fill("M32,72 Q32,56 50,56 Q68,56 68,72 Z", Bark), Line("M24,73 L76,73", "#33343A", 2.4), Line("M24,40 L76,40", Steel, 4.4)]),
        Art("ovenmitt", "Oven mitt; glove hot baking", () => [Fill("M34,94 L33,66 Q8,58 8,38 Q12,24 24,32 L36,44 Q32,6 57,6 Q82,8 80,44 L76,94 Z", Red), .. Placed(0.26, 44, 28, [Heart(White, 1, 0, 0)]), Box(29, 80, 51, 16, 4, "#FBE3E4"), Line("M36,88 L73,88", Red, 2.6)]),
        Art("pepper", "Pepper mill; spice grinder", () => [Dot(50, 9, 7, Amber), Fill("M33,16 Q50,8 67,16 L63,36 L37,36 Z", Bark), Box(38, 35, 24, 6, 1, Iron), Fill("M39,41 L61,41 Q56,58 68,88 Q69,95 62,95 L38,95 Q31,95 32,88 Q44,58 39,41 Z", "#A86B3F"), Line("M44,46 Q46,60 40,82", "#C99162", 4)]),
        Art("recipecard", "Recipe card; cook ingredients", () => [Card(3, 14, 94, 72, 5), Text("Recipe", 12, 22, 46, 10, Red), Line("M10,39 L90,39", Red, 2), Line("M12,50 L56,50 M12,60 L62,60 M12,70 L50,70 M12,79 L58,79", Steel, 3), Line("M74,52 L74,78 M70,46 L70,54 Q74,58 78,54 L78,46 M74,46 L74,54", Slate, 2.6), Line("M87,78 L87,46 Q82,52 83,64 L87,64", Slate, 2.6)]),
        Art("toaster", "Toaster; bread breakfast", () => [Edged("M22,40 L22,20 Q17,8 29,8 L41,8 Q51,8 46,20 L46,40 Z", "#F3D3A0", "#C07A3E", 4), Edged("M54,40 L54,20 Q49,8 61,8 L73,8 Q83,8 78,20 L78,40 Z", "#F3D3A0", "#C07A3E", 4), Box(16, 84, 14, 7, 2, "#33343A"), Box(70, 84, 14, 7, 2, "#33343A"), Box(86, 48, 11, 9, 3, "#33343A"), Fill("M8,52 Q8,34 26,34 L74,34 Q92,34 92,52 L92,80 Q92,86 86,86 L14,86 Q8,86 8,80 Z", Steel), Line("M18,48 L18,74", White, 4), Dot(50, 64, 9, "#33343A"), Line("M50,64 L55,58", White, 2.6)]),
        Art("microwave", "Microwave; oven heat", () => [Box(2, 20, 96, 62, 6, Slate), Box(9, 27, 60, 48, 4, "#33343A"), Box(15, 33, 48, 36, 3, "#F6C65B"), Oval(39, 64, 19, 3, Iron), Fill("M24,52 L54,52 Q52,63 39,63 Q26,63 24,52 Z", Blue), Steam(33, 48), Box(75, 28, 17, 10, 1, "#6BF0A8"), Grid(75, 44, 3, 3, 6.2, 7, 4.4, 4.4, Steel, 1), Box(75, 67, 17, 7, 2, Red), Box(12, 82, 10, 4, 1, "#33343A"), Box(78, 82, 10, 4, 1, "#33343A")]),
        Art("oliveoil", "Olive oil; bottle", () => [Box(42, 0, 16, 12, 2, Bark), Fill("M41,10 L59,10 L59,28 Q74,38 74,52 L74,90 Q74,97 67,97 L33,97 Q26,97 26,90 L26,52 Q26,38 41,28 Z", "#93AC3B"), Box(26, 54, 48, 29, 0, "#F8F2D6"), Oval(46, 70, 8, 6.4, "#5E7A1F"), Fill("M53,66 Q60,56 68,60 Q64,70 53,66 Z", "#6CC24A"), Line("M34,48 Q35,40 42,36", "#D5E39A", 4)]),
        Art("waterbottle", "Water bottle; drink", () => [Box(39, 2, 22, 12, 3, Blue), Fill("M40,13 L60,13 L60,20 Q75,28 75,42 L75,90 Q75,97 68,97 L32,97 Q25,97 25,90 L25,42 Q25,28 40,20 Z", Sky), Box(25, 46, 50, 27, 0, Blue), Fill("M50,50 Q60,61 50,69 Q40,61 50,50 Z", White), Line("M33,40 Q34,33 41,29 M34,82 L66,82 M34,89 L66,89", White, 3.2)]),
        Art("lemonade", "Lemonade; lemon drink summer ice", () => [Line("M48,40 L62,-4", Red, 5.4), Fill("M18,16 L74,16 L67,96 L25,96 Z", Glass), Fill("M19.4,32 L72.6,32 L67,96 L25,96 Z", "#FFE45C"), Box(28, 38, 16, 16, 3, "#FFF6C2"), Box(46, 50, 16, 16, 3, "#FFF6C2"), Dot(74, 20, 17, Gold), Dot(74, 20, 13.4, "#FFF6C2"), .. Spun(6, 74, 20, 0, Fill("M74,18 L70,10 Q74,8 78,10 Z", "#FFDD55"))]),
        Art("espresso", "Espresso; coffee cup", () => [Steam(36, 25), Line("M68,46 Q88,44 84,58 Q80,69 63,68", "#2F8A82", 6), Oval(44, 84, 42, 8, Steel), Fill("M14,38 L72,38 Q72,80 43,80 Q14,80 14,38 Z", "#3FA39B"), Oval(43, 38, 29, 7, "#2F8A82"), Oval(43, 39, 24, 5, "#5B3420")]),
    ];

    // ---- Sweets -------------------------------------------------------------------------------------------------------

    private static IEnumerable<Sticker> Sweets() =>
    [
        Art("macaron", "Macaron; french sweet cookie", () => [Box(12, 46, 76, 14, 5, "#FFE3B8"), Fill("M8,44 Q10,14 50,14 Q90,14 92,44 Z", Pink), Box(5, 40, 90, 10, 5, "#E0708F"), Box(5, 56, 90, 10, 5, "#E0708F"), Fill("M8,62 Q10,88 50,88 Q90,88 92,62 Z", Pink), Line("M22,32 Q28,23 42,21", "#FBD0DE", 5)]),
        Art("popsicle", "Popsicle; ice lolly summer", () => [Box(43, 66, 14, 32, 6, Wood), Fill("M23,32 Q23,3 50,3 Q77,3 77,32 Z", Red), Box(23, 30, 54, 21, 0, "#FFE08A"), Fill("M23,50 L77,50 L77,68 Q77,74 71,74 L29,74 Q23,74 23,68 Z", Blue), Line("M40,18 L40,27 M40,34 L40,46 M40,54 L40,64 M60,18 L60,27 M60,34 L60,46 M60,54 L60,64", White, 3)]),
        Art("sundae", "Ice cream sundae; cherry", () => [Dot(31, 36, 17, Pink), Dot(69, 36, 17, "#FBE3A8"), Dot(50, 26, 18, Bark), Dot(50, 6, 6, Red), Fill("M36,16 Q50,6 64,16 L64,26 Q58,32 54,24 Q50,32 46,24 Q40,32 36,24 Z", "#FFF1D6"), Fill("M12,42 L88,42 Q82,72 58,78 L42,78 Q18,72 12,42 Z", Glass), Box(45, 76, 10, 14, 0, "#8FC3DC"), Box(28, 88, 44, 8, 4, "#8FC3DC"), Line("M24,50 Q27,62 36,68", White, 3.4)]),
        Art("milkshake", "Milkshake; strawberry drink straw", () => [Line("M58,30 L72,0", Blue, 6), Fill("M22,36 L78,36 L69,96 L31,96 Z", Pink), Line("M34,46 L39,86", "#FBD0DE", 5), Oval(50, 34, 31, 10, "#FFEBD2"), Oval(48, 24, 21, 11, "#FFEBD2"), Oval(47, 15, 11, 8, "#FFEBD2"), Dot(45, 6, 6, Red)]),
        Art("cinnamonroll", "Cinnamon roll; bun bakery", () => [Dot(50, 50, 44, "#DDA05C"), Line("M50,50 A6,6 0 0 1 62,50 A12,12 0 0 1 38,50 A18,18 0 0 1 74,50 A24,24 0 0 1 26,50 A29,29 0 0 1 84,50 A34,34 0 0 1 50,84", "#8A4F26", 5), Line("M22,30 Q38,20 44,32 M60,24 Q72,26 74,38 M34,68 Q46,60 54,70 M66,62 Q74,58 78,66", "#FFF6EE", 6)]),
        Art("gingerbread", "Gingerbread man; cookie christmas", () => [Line("M50,46 L50,66", "#C07A3E", 28), Line("M22,48 L78,48", "#C07A3E", 17), Line("M46,68 L33,90 M54,68 L67,90", "#C07A3E", 17), Dot(50, 21, 19, "#C07A3E"), Dot(43, 18, 2.8, White), Dot(57, 18, 2.8, White), Line("M42,26 Q50,33 58,26", White, 2.8), Dot(50, 49, 3.6, Red), Dot(50, 61, 3.6, Green), Line("M21,42 L25,48 L21,54 M79,42 L75,48 L79,54 M28,83 L33,85 L38,89 M72,83 L67,85 L62,89", White, 2.8)]),
        Art("brownie", "Brownie; chocolate cake", () => [Fill("M50,16 L96,37 L50,58 L4,37 Z", "#8A5636"), Fill("M4,37 L50,58 L50,86 L4,65 Z", "#5B3420"), Fill("M96,37 L50,58 L50,86 L96,65 Z", "#6E4128"), Oval(38, 34, 5, 3.4, Sand), Oval(60, 40, 5, 3.4, Sand), Oval(52, 26, 4.6, 3, Sand), Oval(74, 35, 4.6, 3, Sand), Oval(26, 40, 4, 2.6, Sand), Oval(50, 49, 4.6, 3, Sand)]),
        Art("jelly", "Jelly; gelatin pudding", () => [Oval(50, 84, 47, 9, Steel), Fill("M26,24 Q28,16 50,16 Q72,16 74,24 L88,76 Q89,83 82,83 L18,83 Q11,83 12,76 Z", Red), Line("M37,24 L29,74 M50,22 L50,75 M63,24 L71,74", "#F58A8E", 4.6), Dot(50, 11, 7, DeepRed), Line("M51,5 Q54,-3 61,-5", Green, 3)]),
        Art("candycane", "Candy cane; christmas sweet", () =>
        {
            var cane = Thick("M62,90 L62,34 A19,19 0 0 0 24,34 L24,40", 17);
            return [Shape(cane, Red), Stripes(cane, "M48,94 L76,80 M48,72 L76,58 M48,50 L76,36 M50,34 L72,8 M40,28 L30,2 M36,34 L8,26", "#FFFFFF", 7)];
        }),
        Art("layercake", "Layer cake; wedding party", () => [Box(4, 87, 92, 8, 4, Steel), Box(14, 58, 72, 30, 4, Pink), Box(27, 32, 46, 28, 4, "#FFE3B8"), Fill("M14,62 Q14,58 18,58 L82,58 Q86,58 86,62 L86,68 Q80,76 74,68 Q68,76 62,68 Q56,76 50,68 Q44,76 38,68 Q32,76 26,68 Q20,76 14,68 Z", "#FFF1F6"), Fill("M27,36 Q27,32 31,32 L69,32 Q73,32 73,36 L73,40 Q67,47 61.5,40 Q56,47 50,40 Q44,47 38.5,40 Q33,47 27,40 Z", Red), Dot(38, 28, 5, DeepRed), Dot(62, 28, 5, DeepRed), .. Placed(0.22, 39, 6, [Heart(Red, 1, 0, 0)])]),
    ];

    // ---- Architecture and buildings -----------------------------------------------------------------------------------

    private static Sticker.Part[] Compass() => [new(Round(50, 58, 36, 36), Brush(Paper), Brush(Slate), 3), .. Spun(4, 50, 58, 45, Fill("M50,58 L50,34 L44,52 Z", Iron), Fill("M50,58 L50,34 L56,52 Z", Steel)), .. Spun(4, 50, 58, 0, Fill("M50,58 L50,18 L42,50 Z", Slate), Fill("M50,58 L50,18 L58,50 Z", Iron)), Fill("M50,58 L50,18 L42,50 Z", DeepRed), Fill("M50,58 L50,18 L58,50 Z", Red), Dot(50, 58, 4, White), Text("N", 42, 0, 16, 13, Red)];

    private static IEnumerable<Sticker> Built() =>
    [
        Art("column", "Column; pillar greek temple", () => [Box(12, 4, 76, 10, 2, "#CFC4A8"), Dot(20, 21, 10, "#CFC4A8"), Dot(80, 21, 10, "#CFC4A8"), Dot(20, 21, 4.6, "#A8996F"), Dot(80, 21, 4.6, "#A8996F"), Fill("M28,14 L72,14 L73,82 L27,82 Z", Stone), Line("M37,24 L36.5,77 M46,24 L45.8,77 M54,24 L54.2,77 M63,24 L63.5,77", "#BFB290", 3.4), Box(20, 80, 60, 8, 3, "#CFC4A8"), Box(12, 88, 76, 9, 2, "#BFB290")]),
        Art("arch", "Arch; stone gate", () => [Fill("M4,94 L4,50 A46,46 0 0 1 96,50 L96,94 L70,94 L70,50 A20,20 0 0 0 30,50 L30,94 Z", "#DDBE8F"), Line("M5,72 L29,72 M71,72 L95,72 M5,50 L29,50 M71,50 L95,50 M11,27 L32,40 M89,27 L68,40 M28,10 L40,32 M72,10 L60,32", "#A98755", 2.8), Fill("M41,3 L59,3 L56,31 L44,31 Z", "#B98F58")]),
        Art("dome", "Dome; cathedral capitol", () => [Line("M50,12 L50,0", Amber, 3.4), Box(43, 9, 14, 16, 2, Stone), Fill("M16,56 A34,35 0 0 1 84,56 Z", "#5FA8A0"), Line("M50,23 L50,55 M36,55 Q35,34 46,23 M64,55 Q65,34 54,23", "#3F827B", 3), Box(10, 54, 80, 11, 2, Stone), Box(4, 65, 92, 31, 1, "#D3C8AE"), .. new[] { 16d, 34, 60, 78 }.Select(x => Fill(string.Create(CultureInfo.InvariantCulture, $"M{x - 5},90 L{x - 5},76 A5,5 0 0 1 {x + 5},76 L{x + 5},90 Z"), "#6E8398")), Box(42, 74, 14, 22, 2, Bark)]),
        Art("floorplan", "Floor plan; rooms apartment house drawing", () => [Box(2, 6, 96, 88, 2, Paper), Box(12, 16, 26, 16, 2, "#BFD7F2"), Box(68, 62, 20, 20, 10, "#F5D9A8"), Box(60, 15, 28, 10, 2, "#CBE8C9"), Line("M62,88 L94,88 L94,12 L6,12 L6,88 L42,88 M50,12 L50,34 M50,50 L50,60 M6,60 L28,60 M44,60 L56,60 M72,48 L94,48 M50,48 L56,48", Slate, 5.4), Line("M42,88 A20,20 0 0 1 62,68 L62,88 M28,60 A16,16 0 0 0 44,76 L44,60 M56,48 A16,16 0 0 1 72,32 L72,48", Blue, 1.8)]),
        Art("stairs", "Stairs; steps staircase", () => [Line("M12,44 L70,2 L94,2 M22,72 L22,38 M42,56 L42,24 M62,42 L62,10 M84,26 L84,4", Slate, 4), Fill("M4,95 L4,78 L26,78 L26,62 L47,62 L47,46 L68,46 L68,30 L96,30 L96,95 Z", Sand), Line("M4,77 L28,77 M26,61 L49,61 M47,45 L70,45 M68,29 L96,29", Bark, 6)]),
        Art("archwindow", "Arched window; glass", () => [Fill("M14,92 L14,40 A36,38 0 0 1 86,40 L86,92 Z", "#C2AC82"), Fill("M23,88 L23,41 A27,29 0 0 1 77,41 L77,88 Z", "#8CC9F2"), Line("M50,13 L50,88 M23,42 L77,42 M23,65 L77,65 M50,42 L31,21 M50,42 L69,21", White, 4), Box(6, 88, 88, 9, 3, "#A18A5E")]),
        Art("skyscraper", "Skyscraper; tower office city", () => [Line("M50,14 L50,0", Slate, 3.4), Box(4, 46, 28, 50, 1, "#8FAFDD"), Box(68, 32, 28, 64, 1, "#3F659E"), Fill("M30,20 L50,10 L70,20 L70,96 L30,96 Z", "#5C86C4"), Grid(36, 26, 3, 7, 10.5, 9.4, 7, 5.6, "#D9E9FB"), Grid(8, 52, 2, 5, 10, 8.6, 7, 5, White), Grid(75, 40, 2, 6, 9.5, 8.6, 6.6, 5, "#FFE08A")]),
        Art("bridge", "Stone bridge; arches river", () => [Fill("M4,34 L96,34 L96,84 L88,84 A16,28 0 0 0 56,84 L44,84 A16,28 0 0 0 12,84 L4,84 Z", "#CDAE80"), Line("M8,46 L30,46 M40,50 L60,50 M70,46 L92,46 M42,64 L58,64 M42,76 L58,76", "#A98755", 2.6), Box(0, 25, 100, 10, 2, "#A98755"), Fill("M0,84 Q12,78 25,84 T50,84 T75,84 T100,84 L100,97 L0,97 Z", Water)]),
        Art("suspension", "Suspension bridge; golden gate", () => [Line("M0,58 L29,12 Q50,88 71,12 L100,58", Red, 3.4), Line("M12,40 L12,62 M20,28 L20,62 M38,34 L38,62 M50,48 L50,62 M62,34 L62,62 M80,28 L80,62 M88,40 L88,62", "#F08A80", 2), Box(25, 6, 8, 80, 1, DeepRed), Box(67, 6, 8, 80, 1, DeepRed), Box(0, 60, 100, 8, 1, DeepRed), Fill("M0,84 Q12,78 25,84 T50,84 T75,84 T100,84 L100,96 L0,96 Z", Water)]),
        Art("pyramid", "Pyramid; egypt desert", () => [Dot(84, 18, 11, Gold), Fill("M46,12 L92,84 L0,84 Z", Sand), Fill("M46,12 L92,84 L58,84 Z", "#BD8E35"), Line("M36,30 L49,30 M27,44 L52,44 M18,58 L54,58 M9,72 L56,72", "#C99B3F", 2.6), Fill("M-4,84 Q30,76 60,84 T104,82 L104,92 L-4,92 Z", "#F3DDA8")]),
        Art("obelisk", "Obelisk; monument", () => [Fill("M50,0 L58,16 L42,16 Z", Amber), Fill("M42,16 L58,16 L63,80 L37,80 Z", Stone), Fill("M52,16 L58,16 L63,80 L54,80 Z", "#C9BD9E"), Box(30, 80, 40, 8, 1, "#CFC4A8"), Box(20, 88, 60, 9, 1, "#BFB290")]),
        Art("cabin", "Log cabin; wood house", () => [Box(68, 12, 11, 26, 1, Iron), Box(12, 44, 76, 50, 1, Wood), Line("M13,54 L87,54 M13,64 L87,64 M13,74 L87,74 M13,84 L87,84", "#9C6733", 2.6), Fill("M2,50 L50,8 L98,50 L90,56 L50,21 L10,56 Z", Bark), Fill("M18,50 L50,21 L82,50 Z", Wood), Box(24, 62, 19, 32, 1, "#6B4026"), Dot(39, 79, 2, Gold), Box(55, 60, 22, 18, 1, "#FFE08A"), Line("M66,60 L66,78 M55,69 L77,69", "#6B4026", 2.6)]),
        Art("barn", "Barn; farm stable", () => [Fill("M8,95 L8,48 L24,22 L50,8 L76,22 L92,48 L92,95 Z", "#CF3F3F"), Line("M5,50 L22,21 L50,5 L78,21 L95,50", "#6B2A2A", 6), Box(41, 26, 18, 17, 1, "#6B2A2A"), Box(30, 54, 40, 41, 0, "#6B2A2A"), Line("M33,57 L67,92 M67,57 L33,92 M33,57 L67,57 L67,93 L33,93 Z M50,57 L50,93", White, 3)]),
        Art("apartments", "Apartment building; flats house", () => [Box(8, 6, 84, 6, 2, Bark), Box(12, 10, 76, 86, 1, "#E3A877"), Grid(20, 18, 4, 4, 16.6, 16, 10, 10, "#CDE6FA"), Line("M19,29.6 L31,29.6 M35.6,29.6 L47.6,29.6 M52,29.6 L64,29.6 M69,29.6 L81,29.6 M19,45.6 L31,45.6 M35.6,45.6 L47.6,45.6 M52,45.6 L64,45.6 M69,45.6 L81,45.6 M19,61.6 L31,61.6 M35.6,61.6 L47.6,61.6 M52,61.6 L64,61.6 M69,61.6 L81,61.6 M19,77.6 L31,77.6 M69,77.6 L81,77.6", White, 2.6), Box(40, 66, 20, 30, 1, Bark), Dot(55, 82, 2, Gold)]),
        Art("lighthouse", "Lighthouse; sea coast harbor", () =>
        {
            var tower = Way("M38,34 L62,34 L70,88 L30,88 Z");
            return [Fill("M40,20 L0,8 L0,38 L40,30 Z", "#FFE98A"), Fill("M60,20 L100,8 L100,38 L60,30 Z", "#FFE98A"), Shape(tower, Paper), Stripes(tower, "M20,42 L80,42 M20,62 L80,62 M20,82 L80,82", Red, 10), Box(40, 18, 20, 15, 1, Gold), Line("M50,18 L50,33", Amber, 2.4), Fill("M35,19 L50,4 L65,19 Z", DeepRed), Box(33, 31, 34, 6, 2, Slate), Fill("M14,97 Q16,84 34,86 Q50,80 66,86 Q84,84 86,97 Z", Iron)];
        }),
        Art("windmill", "Windmill; holland mill", () => [Fill("M35,38 L65,38 L74,96 L26,96 Z", Stone), Fill("M32,40 Q50,14 68,40 Z", "#B5522F"), Fill("M43,96 L43,82 A7,7 0 0 1 57,82 L57,96 Z", Bark), Box(45, 56, 10, 10, 1, "#6E8398"), .. Spun(4, 50, 36, 28, Line("M50,36 L50,-10", Bark, 3.4), Box(51.5, -10, 11, 34, 0, "#F3DDA8"), Line("M57,-10 L57,24 M52,-2 L62,-2 M52,7 L62,7 M52,16 L62,16", Bark, 1.6)), Dot(50, 36, 5, "#5B3420")]),
        Art("greenhouse", "Greenhouse; garden plants", () => [Fill("M6,94 L6,44 L50,10 L94,44 L94,94 Z", "#D6F3E6"), Dot(24, 76, 10, "#4FB56B"), Dot(74, 74, 11, "#4FB56B"), Dot(78, 86, 9, Green), Dot(20, 86, 9, Green), Dot(24, 72, 3, Red), Dot(76, 72, 3, Gold), Line("M6,94 L6,44 L50,10 L94,44 L94,94 Z M6,44 L94,44 M28,27 L28,94 M72,27 L72,94 M50,10 L50,44", "#3F9468", 4), Box(38, 54, 24, 40, 1, "#A9DCC4"), Line("M38,94 L38,54 L62,54 L62,94", "#3F9468", 4), Dot(57, 74, 2.4, "#3F9468")]),
    ];
}
