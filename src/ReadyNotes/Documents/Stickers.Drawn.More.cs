using System.Globalization;
using System.Windows.Media;

namespace ReadyNotes.Documents;

// The rest of what is drawn here: cars, maps and signs, scenery, the sea, animals, money, the office and free time.
public static partial class Stickers
{
    private const string Dash = "#2F3440";

    // ---- Automobiles and other ways to travel -------------------------------------------------------------------------

    private static IEnumerable<Sticker> Cars() =>
    [
        Art("electriccar", "Electric car; ev auto vehicle", () => [Fill("M3,66 Q3,52 17,50 L30,32 Q34,26 42,26 L62,26 Q70,26 75,32 L86,49 Q97,51 97,62 L97,72 Q97,76 93,76 L7,76 Q3,76 3,72 Z", "#35B37E"), Fill("M27,49 L37,36 Q39,33 43,33 L49,33 L49,49 Z", Sky), Fill("M54,33 L62,33 Q67,33 70,37 L78,49 L54,49 Z", Sky), Fill("M53,52 L43,65 L50,65 L46,75 L58,61 L51,61 Z", "#FFE45C"), .. Wheel(24, 76, 11), .. Wheel(76, 76, 11), Box(92, 56, 6, 6, 2, "#FFE08A")]),
        Art("steering", "Steering wheel; car drive", () => [Line("M12,48 L88,48 M50,50 L50,86", Slate, 11), Dot(50, 53, 15, Slate), Ring(50, 50, 40, "#33343A", 10), Dot(50, 53, 6, Steel), Arc(50, 50, 40, -70, -20, Slate, 4)]),
        Art("speedometer", "Speedometer; speed car dashboard", () => [new(Round(50, 50, 44, 44), Brush(Dash), Brush(Iron), 5), Arc(50, 50, 34, -130, 50, Steel, 4), Arc(50, 50, 34, 62, 130, Red, 4), .. Enumerable.Range(0, 9).Select(i => Line($"M{At(50, 50, 28, -130 + i * 32.5)} L{At(50, 50, 24, -130 + i * 32.5)}", White, 2.2)), Line("M50,50 L70,31", Red, 4.4), Dot(50, 50, 6.4, Steel), Text("km/h", 37, 70, 26, 8, White)]),
        Art("checkengine", "Check engine; warning light car motor", () => [Box(4, 4, 92, 92, 16, Dash), Line("M32,42 L40,42 L46,34 L66,34 L71,42 L78,42 L78,50 L86,50 L86,66 L78,66 L78,74 L46,74 L38,66 L32,66 Z M22,43 L22,65 M22,54 L32,54 M55,34 L55,25 M43,25 L67,25", Amber, 5.4)]),
        Art("sparkplug", "Spark plug; engine ignition", () => [Box(44, 0, 12, 12, 3, Iron), Fill("M41,11 L59,11 L61,42 L39,42 Z", "#DCE2EC"), Line("M42,20 L58,20 M42,27 L58,27 M41,34 L59,34", Iron, 2.6), Box(32, 41, 36, 15, 2, Slate), Box(39, 56, 22, 24, 1, Steel), Line("M39,62 L61,62 M39,68 L61,68 M39,74 L61,74", Iron, 2.4), Line("M50,80 L50,85 M59,80 L59,94 L49,94", Slate, 4), Shape(StarWay(40, 90, 11, 8, 0.45), Gold)]),
        Art("piston", "Piston; engine cylinder", () => [Fill("M44,36 L56,36 L60,72 L40,72 Z", Iron), Ring(50, 82, 12, Iron, 8), Box(22, 4, 56, 40, 5, Steel), Line("M23,14 L77,14 M23,21 L77,21 M23,28 L77,28", Slate, 3), Dot(50, 36, 5.4, Slate)]),
        Art("carbattery", "Car battery; volt power", () => [Box(18, 16, 17, 15, 2, Red), Box(65, 16, 17, 15, 2, Slate), Box(4, 28, 92, 62, 6, Dash), Box(4, 28, 92, 14, 5, Slate), CrossAt(24, 62, 8, Red), Box(68, 59.5, 17, 5, 1, White), Fill("M54,46 L40,66 L49,66 L45,84 L61,61 L51,61 Z", Gold)]),
        Art("carkey", "Car key; remote lock", () => [.. Turned(40, [Fill("M43,46 L57,46 L57,92 L50,98 L43,92 L43,86 L47,82 L43,78 L43,70 L47,66 L43,62 Z", Steel), Line("M52,54 L52,88", Iron, 3), Box(26, -4, 48, 56, 16, "#33343A"), Dot(50, 12, 6.4, Green), Dot(50, 30, 6.4, Red)])]),
        Art("jerrycan", "Fuel can; gas petrol jerrycan", () => [Line("M74,30 L90,12", Dash, 8), Line("M26,24 L26,10 L56,10 L56,24", DeepRed, 7), Fill("M16,30 Q16,22 24,22 L62,22 L84,40 L84,88 Q84,96 76,96 L24,96 Q16,96 16,88 Z", Red), Line("M32,46 L68,82 M68,46 L32,82", DeepRed, 6)]),
        Art("charger", "Charging station; electric car ev", () => [Line("M64,42 Q84,42 84,58 L84,70", Dash, 4.4), Box(77, 68, 14, 18, 3, Slate), Line("M81,86 L81,92 M87,86 L87,92", Iron, 2.6), Box(14, 4, 50, 88, 8, "#35B37E"), Box(23, 13, 32, 22, 3, "#EAFBF0"), Fill("M43,42 L28,64 L38,64 L33,82 L51,58 L41,58 Z", Gold), Box(6, 90, 66, 7, 3, Slate)]),
        Art("fuelgauge", "Fuel gauge; gas tank full empty", () => [Edged("M4,74 A46,46 0 0 1 96,74 L96,80 L4,80 Z", Dash, Iron, 4), Arc(50, 74, 35, -72, -44, Red, 5), Arc(50, 74, 35, -32, 72, Steel, 5), Line("M50,72 L70,50", Red, 4.4), Dot(50, 73, 6.4, Steel), Text("E", 20, 62, 8, 9, White), Text("F", 73, 62, 8, 9, White)]),
        Art("cone", "Traffic cone; construction road", () =>
        {
            var cone = Way("M43,6 L57,6 L77,84 L23,84 Z");
            return [Shape(cone, Orange), Stripes(cone, "M10,34 L90,34 M10,60 L90,60", "#FFFFFF", 11), Box(8, 82, 84, 13, 5, "#D9621A")];
        }),
        Art("license", "License plate; car number", () => [Card(2, 26, 96, 48, 7, White, "#2B6CC4", 4), Box(4, 28, 92, 11, 3, "#2B6CC4"), Text("ABC 123", 11, 48, 78, 17, "#2B4C86"), Dot(14, 33.5, 2.4, White), Dot(86, 33.5, 2.4, White)]),
        Art("hotairballoon", "Hot-air balloon; fly sky", () =>
        {
            var balloon = Way("M50,0 Q94,3 92,40 Q88,60 62,74 L38,74 Q12,60 8,40 Q6,3 50,0 Z");
            return [Line("M39,73 L43,86 M61,73 L57,86", Bark, 2.6), Shape(balloon, Red), Within(balloon, "M50,-2 Q74,8 74,40 Q72,62 58,76 L42,76 Q28,62 26,40 Q26,8 50,-2 Z", "#FFD34F"), Within(balloon, "M50,-2 Q60,10 60,40 Q58,62 54,76 L46,76 Q42,62 40,40 Q40,10 50,-2 Z", Blue), Box(40, 84, 20, 14, 3, Bark), Line("M41,89 L59,89", Wood, 2.4)];
        }),
        Art("submarine", "Submarine; underwater sea", () => [Line("M48,28 L48,12 L60,12", Slate, 5.4), Fill("M34,46 L37,28 Q38,25 41,25 L57,25 Q60,25 61,28 L64,46 Z", Amber), Fill("M82,50 L97,40 L97,82 L82,72 Z", Amber), Box(4, 42, 84, 38, 19, Gold), .. new[] { 26d, 46, 66 }.SelectMany(x => new[] { Dot(x, 60, 8.4, Slate), Dot(x, 60, 5.6, Sky) })]),
        Art("container", "Container ship; cargo freight", () => [Box(76, 26, 14, 36, 1, Paper), Box(78, 31, 10, 5, 0, Blue), Box(14, 44, 18, 18, 0, Red), Box(33, 44, 18, 18, 0, Green), Box(52, 44, 18, 18, 0, Gold), Box(14, 25, 18, 18, 0, Blue), Box(33, 25, 18, 18, 0, Orange), Line("M20,46 L20,60 M26,46 L26,60 M39,46 L39,60 M45,46 L45,60 M58,46 L58,60 M64,46 L64,60 M20,27 L20,41 M26,27 L26,41 M39,27 L39,41 M45,27 L45,41", "#40FFFFFF", 2), Fill("M2,62 L98,62 L88,88 L14,88 Z", "#2F5E9E"), Fill("M6,72 L94,72 L88,88 L14,88 Z", DeepRed)]),
        Art("passport", "Passport; travel document", () => [Box(16, 4, 68, 92, 7, "#2B4C86"), Ring(50, 42, 18, Gold, 2.8), Line("M32,42 L68,42 M50,24 L50,60", Gold, 2.4), new(Round(50, 42, 8, 18), null, Brush(Gold), 2.4), Text("PASSPORT", 26, 72, 48, 7.4, Gold), Line("M38,87 L62,87", Gold, 2.4)]),
        Art("boardingpass", "Boarding pass; flight ticket plane", () => [Card(2, 26, 96, 48, 6), Fill("M4,27 L70,27 L70,38 L4,38 Z", Blue), Fill("M75,27 L96,27 L96,38 L75,38 Z", Blue), Text("BOARDING PASS", 9, 30, 42, 5, White), Text("NYC", 9, 45, 18, 9, Dash), Text("ROM", 45, 45, 20, 9, Dash), Line("M31,50 L40,50 M37,47 L40,50 L37,53", Blue, 2), Line("M9,62 L30,62 M9,67.5 L24,67.5 M36,62 L52,62", Steel, 2.6), Line("M72.5,30 L72.5,71", Steel, 1.6), Line("M79,44 L79,68 M83,44 L83,68 M88,44 L88,68 M91,44 L91,68", Dash, 1.8)]),
    ];

    // ---- Maps, signs and navigation -----------------------------------------------------------------------------------

    private static Sticker.Part[] Pin(string color, params Sticker.Part[] inside) => [Fill("M50,98 Q14,58 14,38 A36,36 0 0 1 86,38 Q86,58 50,98 Z", color), Dot(50, 38, 20, White), .. inside];
    private static Sticker.Part[] BlueSign(params Sticker.Part[] inside) => [Box(4, 4, 92, 92, 14, "#2B6CC4"), new(Rounded(9, 9, 82, 82, 10), null, Brush(White), 2.6), .. inside];
    private static Sticker.Part[] Diamond(params Sticker.Part[] inside) => [Edged("M50,5 L95,50 L50,95 L5,50 Z", Gold, Gold, 6), Edged("M50,10 L90,50 L50,90 L10,50 Z", Gold, Dash, 3.4), .. inside];

    private static IEnumerable<Sticker> Ways() =>
    [
        Art("foldedmap", "Folded map; route travel", () => [Fill("M4,20 L35,8 L35,82 L4,94 Z", "#CDEBB4"), Fill("M35,8 L65,20 L65,94 L35,82 Z", "#ABD88F"), Fill("M65,20 L96,8 L96,82 L65,94 Z", "#CDEBB4"), Line("M7,66 Q24,46 35,54 T65,62 T93,44", Water, 6), Line("M16,20 L24,48 L46,72 L58,88 M24,48 L62,34 L92,64", White, 4), .. Placed(0.36, 58, 0, Pin(Red))]),
        Art("mappin", "Map pin; location place marker red", () => Pin(Red)),
        Art("mappinblue", "Blue map pin; location place marker", () => Pin(Blue)),
        Art("mappingreen", "Green map pin; location place marker", () => Pin(Green)),
        Art("mapcheck", "Visited; map pin check been there", () => Pin("#1F7A4D", Line("M40,39 L48,47 L61,30", "#1F7A4D", 6))),
        Art("youarehere", "You are here; map location", () => [.. Placed(0.6, 20, 0, Pin(Red)), Box(-4, 62, 108, 24, 6, "#33343A"), Text("You are here", 3, 69, 94, 11, White)]),
        Art("compassrose", "Compass rose; north direction map", Compass),
        Art("northarrow", "North arrow; map direction", () => [Text("N", 38, 0, 24, 20, Red), Fill("M50,26 L50,80 L24,98 Z", Iron), Fill("M50,26 L50,80 L76,98 Z", "#33343A")]),
        Art("route", "Route; path way map destination", () => [Line("M18,84 Q50,96 48,72 Q44,50 66,56 L73,54", Steel, 7), Line("M18,84 Q50,96 48,72 Q44,50 66,56 L73,54", Blue, 3), new(Round(18, 84, 9, 9), Brushes.White, Brush(Blue), 5.4), .. Placed(0.58, 44, 0, Pin(Red))]),
        Art("treasuremap", "Treasure map; pirate x", () => [Fill("M6,16 Q20,8 34,14 T66,12 T94,16 L90,34 L95,50 L90,68 L94,86 Q72,94 50,87 T6,88 L10,70 L5,52 L10,34 Z", "#EBCF96"), Line("M22,72 L25,66 M29,60 L34,57 M40,56 L46,58 M52,59 L57,55 M61,49 L63,43", DeepRed, 3.6), Line("M62,24 L76,38 M76,24 L62,38", Red, 6), Fill("M16,44 L28,24 L40,44 Z", "#A98755"), Fill("M28,24 L32,31 L24,31 Z", White), Line("M70,78 Q72,68 70,62 M70,62 Q62,58 58,63 M70,62 Q78,58 82,63 M70,62 Q72,55 79,54 M70,62 Q67,55 60,55", "#5E7A1F", 2.8)]),
        Art("scalebar", "Map scale; distance km", () => [Card(3, 52, 94, 12, 0, White, Dash, 2.4), Box(3, 52, 23.5, 12, 0, Dash), Box(50, 52, 23.5, 12, 0, Dash), Text("0", 0, 36, 9, 9, Dash), Text("5", 45.5, 36, 9, 9, Dash), Text("10 km", 71, 36, 29, 9, Dash)]),
        Art("contour", "Contour lines; topographic map height mountain", () => [Box(4, 8, 92, 84, 8, "#E4F0CF"), Line("M12,56 Q10,22 46,18 Q86,16 88,48 Q88,82 50,82 Q16,82 12,56 Z", "#B98F58", 2.6), Line("M22,54 Q22,30 46,27 Q76,26 78,48 Q78,72 50,73 Q26,73 22,54 Z", "#B98F58", 2.6), Line("M33,52 Q34,37 48,36 Q66,35 67,48 Q67,62 50,63 Q36,63 33,52 Z", "#A8763C", 2.6), Fill("M50,42 L58,55 L42,55 Z", "#6B4026")]),
        Art("citymap", "City map; streets town", () =>
        {
            var map = Rounded(4, 4, 92, 92, 9);
            return [Shape(map, "#EFE8D8"), Within(map, "M4,4 L36,4 L36,30 L4,30 Z M64,62 L96,62 L96,96 L64,96 Z", "#B5DDA0"), Stripes(map, "M0,74 Q24,58 40,74 T100,44", "#8CC9F2", 11), Stripes(map, "M0,34 L100,34 M40,0 L40,100 M70,0 L70,100 M0,56 L40,56 M40,16 L100,16", White, 5), Stripes(map, "M0,96 L100,8", "#FFD34F", 6), .. Placed(0.36, 38, 14, Pin(Red))];
        }),
        Art("globe", "Globe; earth school geography", () =>
        {
            var ball = Round(48, 40, 31, 31);
            return [Line("M50,78 L50,90", Bark, 6), Box(26, 88, 48, 8, 4, Bark), Arc(48, 40, 39, 10, 190, Amber, 5), Shape(ball, Water), Within(ball, "M20,24 Q34,14 44,22 Q50,30 40,36 Q36,46 30,42 Q22,38 18,34 Z M52,40 Q66,34 72,46 Q68,62 58,66 Q52,58 54,50 Z M56,10 Q70,14 74,26 Q64,30 58,22 Z M30,56 Q40,54 42,62 Q38,70 32,66 Z", "#4FB56B")];
        }),
        Art("signpost", "Signpost; direction way crossroads", () => [Box(45, 2, 10, 94, 2, Bark), Fill("M18,12 L78,12 L94,24 L78,36 L18,36 Z", Green), Fill("M82,44 L24,44 L8,56 L24,68 L82,68 Z", Blue), Line("M28,24 L70,24 M32,56 L72,56", White, 4), Box(32, 93, 36, 6, 3, "#6B4026")]),
        Art("gps", "GPS; phone map navigation", () =>
        {
            var screen = Rounded(27, 11, 46, 76, 3);
            return [Box(21, 2, 58, 96, 10, Dash), Shape(screen, "#E4F0CF"), Stripes(screen, "M20,34 L80,34 M20,62 L80,62 M40,0 L40,100 M62,0 L62,100", White, 6), Stripes(screen, "M40,90 L40,62 L62,62 L62,36", Blue, 5), .. Placed(0.27, 48.5, 11, Pin(Red)), Fill("M40,70 L47,85 L40,81 L33,85 Z", "#1D4F9E"), Box(43, 91, 14, 3, 1.5, Slate)];
        }),
        Art("gpsarrow", "Navigation arrow; gps position", () => [new(Round(50, 50, 43, 43), Brush(Blue), Brush("#BFD7F9"), 6), Fill("M50,16 L73,76 L50,64 L27,76 Z", White)]),
        Art("turnleft", "Turn left; arrow road sign", () => BlueSign(Line("M66,76 L66,48 Q66,40 58,40 L42,40", White, 10), Fill("M44,20 L44,60 L20,40 Z", White))),
        Art("turnright", "Turn right; arrow road sign", () => BlueSign(Line("M34,76 L34,48 Q34,40 42,40 L58,40", White, 10), Fill("M56,20 L56,60 L80,40 Z", White))),
        Art("straight", "Straight ahead; arrow road sign", () => BlueSign(Line("M50,78 L50,44", White, 10), Fill("M30,46 L70,46 L50,20 Z", White))),
        Art("uturn", "U-turn; turn around back road sign", () => BlueSign(Line("M67,78 L67,42 A16,16 0 0 0 35,42 L35,54", White, 10), Fill("M16,52 L54,52 L35,78 Z", White))),
        Art("roundabout", "Roundabout; traffic circle road sign", () => [new(Round(50, 50, 43, 43), Brush("#2B6CC4"), Brush("#2B6CC4"), 6), Ring(50, 50, 40, White, 2.6), .. Spun(3, 50, 50, 0, Arc(50, 50, 23, 10, 78, White, 8), Fill($"M{At(50, 50, 10, 84)} L{At(50, 50, 36, 84)} L{At(50, 50, 24, 118)} Z", White))]),
        Art("merge", "Merge; lanes road sign", () => Diamond(Line("M56,76 L56,38 M34,74 Q36,58 56,54", Dash, 8), Fill("M42,42 L70,42 L56,20 Z", Dash))),
        Art("crossroads", "Crossroads; intersection road sign", () => Diamond(Line("M50,26 L50,74 M26,50 L74,50", Dash, 9))),
        Art("curve", "Curve ahead; bend road sign", () => Diamond(Line("M40,76 L40,58 Q40,50 50,48 Q58,46 58,40", Dash, 8), Fill("M44,42 L72,42 L58,20 Z", Dash))),
        Art("yield", "Yield; give way road sign", () => [Edged("M8,14 L92,14 L50,88 Z", Red, Red, 9), Edged("M26,25 L74,25 L50,67 Z", White, White, 3)]),
        Art("oneway", "One way; arrow road sign", () => [Box(0, 28, 100, 44, 5, "#2B6CC4"), Fill("M8,42 L68,42 L68,33 L94,50 L68,67 L68,58 L8,58 Z", White), Text("ONE WAY", 14, 46.4, 52, 7.4, "#2B6CC4")]),
        Art("noentry", "No entry sign; stop road", () => [Dot(50, 50, 46, Red), Box(18, 41, 64, 18, 3, White)]),
        Art("speedlimit", "Speed limit; 50 road sign", () => [new(Round(50, 50, 40, 40), Brushes.White, Brush(Red), 11), Text("50", 27, 35, 46, 30, Dash)]),
        Art("detour", "Detour; arrow road sign construction", () => [Box(0, 28, 100, 44, 5, Orange), new(Rounded(4, 32, 92, 36, 3), null, Brush(Dash), 2.4), Text("DETOUR", 11, 43, 54, 13, Dash), Line("M71,50 L82,50", Dash, 6), Fill("M80,38 L93,50 L80,62 Z", Dash)]),
        Art("wheel", "Ship's wheel; helm sailing captain", () => [.. Spun(8, 50, 50, 0, Line("M50,50 L50,6", Bark, 5), Line("M50,14 L50,5", Wood, 8)), Ring(50, 50, 27, Bark, 11), Ring(50, 50, 27, Wood, 5), Dot(50, 50, 10, Bark), Dot(50, 50, 5, Gold)]),
        Art("buoy", "Buoy; sea harbor marker", () =>
        {
            var body = Way("M40,24 L60,24 L74,72 L26,72 Z");
            return [Line("M50,24 L50,12", Slate, 4), Dot(50, 9, 7, Gold), Shape(body, Red), Stripes(body, "M10,48 L90,48", White, 13), Box(14, 69, 72, 14, 7, DeepRed), Fill("M2,84 Q14,76 26,84 T50,84 T74,84 T98,84 L98,96 L2,96 Z", Water)];
        }),
    ];

    // ---- Scenery, nature, weather and space ---------------------------------------------------------------------------

    // A small picture with round corners, one shape before the other
    private static Sticker Scene(string name, string says, string sky, params (string Way, string Color)[] what) => Art(name, says, () =>
    {
        var frame = Rounded(4, 12, 92, 76, 11);
        return [Shape(frame, sky), .. what.Select(w => Within(frame, w.Way, w.Color))];
    });

    private static string Circle(double x, double y, double size) => string.Create(CultureInfo.InvariantCulture, $"M{x - size},{y} A{size},{size} 0 1 1 {x + size},{y} A{size},{size} 0 1 1 {x - size},{y} Z ");
    private static string Fir(double x, double y, double size) => string.Create(CultureInfo.InvariantCulture, $"M{x},{y - size} L{x + size * 0.26},{y - size * 0.55} L{x + size * 0.16},{y - size * 0.55} L{x + size * 0.36},{y - size * 0.16} L{x + size * 0.07},{y - size * 0.16} L{x + size * 0.07},{y} L{x - size * 0.07},{y} L{x - size * 0.07},{y - size * 0.16} L{x - size * 0.36},{y - size * 0.16} L{x - size * 0.16},{y - size * 0.55} L{x - size * 0.26},{y - size * 0.55} Z ");

    private static IEnumerable<Sticker> Outside() =>
    [
        Scene("waterfall", "Waterfall; river rocks nature", "#BFE3FB", ("M0,30 L36,30 L40,72 L0,72 Z M100,30 L62,30 L58,72 L100,72 Z", "#7D8799"), ("M0,30 L36,30 L37,38 L0,38 Z M100,30 L62,30 L61.4,38 L100,38 Z", "#4FB56B"), ("M36,30 L62,30 L59,76 L39,76 Z", Water), ("M42,30 L45,30 L45,74 L43,74 Z M51,30 L54,30 L53,74 L50.6,74 Z", White), ("M0,70 L100,70 L100,90 L0,90 Z", "#3B8FD9"), (Circle(38, 73, 6) + Circle(60, 73, 6), "#E4F4FE"), (Circle(49, 75, 7), White)),
        Scene("forest", "Forest; woods fir trees", "#CDEBF7", (Fir(20, 74, 44) + Fir(50, 72, 50) + Fir(80, 74, 44), "#5FA87B"), ("M0,72 L100,72 L100,90 L0,90 Z", "#8CC46E"), (Fir(34, 82, 52) + Fir(66, 82, 50), "#2F7D52"), (Fir(10, 84, 36) + Fir(90, 84, 38), "#24653F")),
        Scene("lake", "Lake; mountains water", "#CDEBFA", ("M0,54 L26,24 L46,50 L64,30 L100,56 Z", "#7F90AE"), ("M26,24 L34,34.4 L28,38 L22,34 L18.6,32.5 Z M64,30 L73,36.5 L66,40 L60,38 L57.6,37 Z", White), ("M0,54 L100,54 L100,90 L0,90 Z", "#4FA3DC"), (Fir(12, 60, 26) + Fir(24, 58, 20) + Fir(90, 60, 28), "#2F7D52"), ("M30,68 L58,68 L58,70 L30,70 Z M50,77 L80,77 L80,79 L50,79 Z M12,80 L32,80 L32,82 L12,82 Z", "#BFE3FB")),
        Scene("hills", "Green hills; meadow landscape", "#BFE3FB", (Circle(76, 30, 9), Gold), ("M0,56 Q26,34 54,54 T100,48 L100,90 L0,90 Z", "#8CCB6B"), ("M0,70 Q34,50 62,66 T100,64 L100,90 L0,90 Z", "#5FB357"), ("M44,90 Q52,76 46,70 Q42,64 50,60 L54,61 Q48,66 54,71 Q62,78 60,90 Z", "#F3E3B8")),
        Scene("aurora", "Northern lights; aurora night sky", "#182347", ("M0,40 Q20,14 40,30 T80,22 L100,16 L100,34 Q84,40 70,42 T36,52 T0,60 Z", "#3CCB9A"), ("M0,54 Q22,34 44,44 T100,34 L100,44 Q70,54 48,56 T0,68 Z", "#7B6BE0"), (Circle(16, 22, 1.4) + Circle(52, 18, 1.2) + Circle(86, 50, 1.3) + Circle(62, 60, 1.1), White), ("M0,74 L22,60 L40,74 L62,58 L100,76 L100,90 L0,90 Z", "#E3EBF7"), (Fir(14, 84, 26) + Fir(84, 86, 30) + Fir(70, 86, 20), "#0F1730")),
        Scene("meadow", "Flower meadow; spring summer", "#CDEBFA", (Circle(22, 28, 8), Gold), ("M0,52 Q50,42 100,54 L100,90 L0,90 Z", "#7CC75F"), (Circle(18, 66, 4) + Circle(48, 60, 4) + Circle(82, 72, 4.4), Red), (Circle(32, 78, 4) + Circle(66, 66, 4) + Circle(88, 60, 3.4), Violet), (Circle(12, 80, 3.6) + Circle(52, 76, 4) + Circle(70, 81, 3.6) + Circle(34, 62, 3.4), White), (Circle(18, 66, 1.4) + Circle(48, 60, 1.4) + Circle(82, 72, 1.5) + Circle(32, 78, 1.4) + Circle(66, 66, 1.4) + Circle(52, 76, 1.5) + Circle(12, 80, 1.3) + Circle(70, 81, 1.3), Gold)),
        Scene("beachsunset", "Sunset at the beach; sea palm vacation", "#FF9E6B", ("M0,0 L100,0 L100,30 L0,30 Z", "#F2708A"), (Circle(46, 56, 17), "#FFE08A"), ("M0,56 L100,56 L100,78 L0,78 Z", "#6C5BB5"), ("M36,60 L58,60 L58,62 L36,62 Z M40,66 L55,66 L55,68 L40,68 Z", "#FFE08A"), ("M0,76 Q50,68 100,78 L100,90 L0,90 Z", "#F3D08E"), ("M80,82 Q78,56 72,40 L76,39 Q83,56 85,82 Z M74,40 Q60,32 52,44 Q62,40 74,42 Z M74,40 Q88,30 97,42 Q86,39 74,42 Z M74,40 Q70,24 58,24 Q66,30 73,41 Z M74,40 Q82,22 93,26 Q82,30 76,41 Z", "#33284F")),
        Scene("snowscape", "Snowy landscape; winter mountains", "#CFE4F7", ("M0,62 L28,26 L52,58 L72,34 L100,62 Z", "#8FA6C9"), ("M28,26 L38,39 L31,44 L25,39 L18.4,38.5 Z M72,34 L82,44 L74,49 L68,45 L63.4,44 Z", White), ("M0,60 Q40,50 100,62 L100,90 L0,90 Z", "#F3F7FD"), (Fir(16, 78, 30) + Fir(82, 76, 32) + Fir(68, 72, 20), "#3F7D6B"), (Circle(20, 24, 1.8) + Circle(50, 28, 1.8) + Circle(88, 26, 1.8) + Circle(56, 44, 1.6) + Circle(40, 20, 1.5), White)),
        Scene("river", "River; valley stream water", "#CDEBFA", ("M0,48 L24,30 L48,48 Z M44,48 L72,24 L100,48 Z", "#9BB0C9"), ("M0,46 L100,46 L100,90 L0,90 Z", "#7CC75F"), ("M52,46 Q36,54 54,60 Q80,68 40,78 Q28,84 30,90 L74,90 Q72,82 84,74 Q96,62 68,56 Q54,52 58,46 Z", "#4FA3DC"), (Fir(14, 66, 24) + Fir(26, 72, 24) + Fir(90, 60, 18), "#2F7D52")),
        Scene("desertdunes", "Sand dunes; desert sahara", "#FFD9A0", (Circle(74, 32, 10), "#FF9E4F"), ("M0,58 Q26,40 50,54 T100,46 L100,90 L0,90 Z", "#EDB865"), ("M0,72 Q30,54 52,66 Q76,80 100,62 L100,90 L0,90 Z", "#D99A45"), ("M0,72 Q30,54 52,66 Q34,68 24,90 L0,90 Z", "#F3CB82")),
        Art("acorn", "Acorn; oak autumn", () => [Line("M50,20 Q50,10 57,4", Bark, 7), Fill("M18,42 Q18,84 50,98 Q82,84 82,42 Z", "#D9994F"), Line("M32,54 Q34,70 42,80", "#F0C48A", 5), Fill("M8,46 Q8,16 50,16 Q92,16 92,46 Q92,50 88,50 L12,50 Q8,50 8,46 Z", Bark), Line("M22,28 L36,44 M38,20 L60,44 M62,20 L40,44 M78,28 L64,44", "#6B4026", 2.6)]),
        Art("daisy", "Daisy; flower white marguerite", () => [.. Spun(12, 50, 50, 0, new Sticker.Part(Round(50, 22, 8.4, 20), Brush("#FBFCFF"), Brush("#BCC5DA"), 2)), Dot(50, 50, 15, Gold), Dot(46, 46, 3, Amber), Dot(55, 48, 3, Amber), Dot(49, 56, 3, Amber)]),
        Art("wateringcan", "Watering can; garden flowers", () => [Line("M70,44 Q98,44 96,64 Q92,84 72,86", "#2F8A82", 7), Line("M34,40 Q34,20 50,20 Q66,20 66,40", "#2F8A82", 6), Line("M32,78 L10,34", "#3FA39B", 8), Fill("M-2,34 L18,22 L22,28 L2,42 Z", "#2F8A82"), Fill("M26,38 L74,38 L78,94 L22,94 Z", "#3FA39B"), Line("M36,50 L34,82", "#8CD6CF", 5), .. new[] { (0d, 52d), (-7, 60), (4, 66) }.Select(d => Dot(d.Item1, d.Item2, 3, Water))]),
        Art("windsock", "Windsock; wind airport", () =>
        {
            var sock = Way("M18,8 L94,28 L94,46 L18,50 Z");
            return [Line("M14,6 L14,97", Slate, 6), Shape(sock, Orange), Within(sock, "M34,0 L50,0 L50,60 L34,60 Z M66,0 L80,0 L80,60 L66,60 Z", White)];
        }),
        Art("solarsystem", "Solar system; planets orbit sun space", () =>
        {
            var sky = Rounded(4, 12, 92, 76, 11);
            return [Shape(sky, "#182347"), .. new[] { 30d, 46, 62, 80 }.Select(r => Shape(Geometry.Combine(sky, new EllipseGeometry(new System.Windows.Point(6, 50), r, r).GetWidenedPathGeometry(new Pen(Brushes.Black, 1)), GeometryCombineMode.Intersect, null), "#5A6A9E")), Within(sky, Circle(6, 50, 17), Gold), Dot(33, 37, 3.4, Orange), Dot(50, 63, 4.6, Water), Dot(64, 28, 4, Red), Dot(83, 66, 7.4, "#E0B27A"), Stripes(Round(83, 66, 7.4, 7.4), "M70,64 L95,64 M70,69 L95,69", "#B9834A", 1.8), Dot(84, 24, 1, White), Dot(40, 20, 1, White), Dot(60, 80, 1, White)];
        }),
        Art("mars", "Mars; red planet space", () => [Dot(50, 50, 45, "#D9623B"), Within(Round(50, 50, 45, 45), "M0,64 Q30,54 54,66 T100,60 L100,100 L0,100 Z", "#BF4E2C"), Dot(34, 34, 9, "#BF4E2C"), Dot(64, 28, 5, "#BF4E2C"), Dot(68, 48, 7, "#BF4E2C"), Oval(50, 8, 14, 3.4, "#F9E3DA")]),
        Art("jupiter", "Jupiter; planet space", () => [Dot(50, 50, 45, "#EBCBA1"), Stripes(Round(50, 50, 45, 45), "M0,26 L100,26 M0,50 L100,50 M0,76 L100,76", "#C08A57", 9), Stripes(Round(50, 50, 45, 45), "M0,38 L100,38 M0,64 L100,64", "#F6E3C8", 4), Oval(66, 63, 11, 7, "#C8503A")]),
        Art("blackhole", "Black hole; space gravity", () => [new(Round(50, 50, 31, 31), null, Brush(Orange), 9), Dot(50, 50, 28, "#0E1020"), Ring(50, 50, 29, "#FFE08A", 3), Edged("M3,56 Q50,38 97,48 Q50,54 3,56 Z", "#FFC45C", Orange, 3)]),
        Art("constellation", "Constellation; stars big dipper night", () => [Box(4, 12, 92, 76, 11, "#182347"), Line("M14,30 L30,36 L42,46 L56,52 L58,70 L82,72 L86,52 L56,52", "#6F82BF", 1.8), .. new[] { (14d, 30d), (30, 36), (42, 46), (56, 52), (58, 70), (82, 72), (86, 52) }.Select(s => Shape(StarWay(s.Item1, s.Item2, 6), "#FFE98A")), Dot(24, 66, 1.2, White), Dot(70, 26, 1.2, White), Dot(38, 80, 1.2, White), Dot(52, 24, 1, White)]),
    ];

    // ---- The sea ------------------------------------------------------------------------------------------------------

    private static IEnumerable<Sticker> Sea() =>
    [
        Art("messagebottle", "Message in a bottle; sea letter", () => [.. Turned(-58, [Box(43, -8, 14, 14, 3, Bark), Fill("M41,4 L59,4 L59,22 Q74,30 74,44 L74,84 Q74,94 64,94 L36,94 Q26,94 26,84 L26,44 Q26,30 41,22 Z", "#A9DCC4"), Box(38, 34, 24, 52, 3, "#F3DDA8"), Box(38, 56, 24, 7, 0, Red), Line("M33,46 L33,80", "#E4F7EE", 3.4)]), Fill("M-4,84 Q8,76 22,84 T48,84 T74,84 T102,84 L102,97 L-4,97 Z", Water)]),
        Art("sandcastle", "Sandcastle; beach summer", () => [Line("M50,24 L50,4", Bark, 3), Fill("M50,4 L70,10 L50,17 Z", Red), Fill("M36,24 L42,24 L42,30 L47,30 L47,24 L53,24 L53,30 L58,30 L58,24 L64,24 L64,60 L36,60 Z", Sand), Fill("M8,46 L15,46 L15,52 L20,52 L20,46 L27,46 L27,52 L32,52 L32,46 L38,46 L38,90 L8,90 Z", "#F0CE82"), Fill("M62,46 L68,46 L68,52 L73,52 L73,46 L80,46 L80,52 L85,52 L85,46 L92,46 L92,90 L62,90 Z", "#F0CE82"), Box(36, 56, 28, 34, 0, "#DDB55C"), Fill("M43,90 L43,76 A7,7 0 0 1 57,76 L57,90 Z", Bark), Box(20, 62, 6, 10, 3, Bark), Box(74, 62, 6, 10, 3, Bark), Fill("M0,96 Q4,86 50,87 Q96,86 100,96 Z", "#DDB55C")]),
        Art("beachball", "Beach ball; summer play", () =>
        {
            var ball = Round(50, 50, 45, 45);
            string[] colors = [Red, "#FFFFFF", Blue, "#FFFFFF", Gold, "#FFFFFF"];
            return [Shape(ball, Paper), .. colors.Select((c, i) => Within(ball, $"M44,40 Q{At(44, 40, 34, i * 60 + 24)} {At(44, 40, 80, i * 60)} L{At(44, 40, 90, i * 60 + 30)} L{At(44, 40, 80, i * 60 + 60)} Q{At(44, 40, 34, i * 60 + 84)} 44,40 Z", c)), Dot(44, 40, 7, Orange), Ring(50, 50, 44, "#AEB7C6", 1.6)];
        }),
        Art("surfboard", "Surfboard; surf wave beach", () =>
        {
            var board = Way("M50,-2 Q72,22 72,56 Q72,88 50,102 Q28,88 28,56 Q28,22 50,-2 Z");
            return Turned(28, [Shape(board, "#2FB5B0"), Stripes(board, "M20,34 L80,26 M20,46 L80,38", White, 6), Stripes(board, "M20,66 L80,74", Orange, 9), Line("M50,8 L50,94", "#1F8A86", 2.4)]);
        }),
        Art("seaweed", "Seaweed; kelp underwater plant", () => [Line("M30,96 Q14,80 30,64 T30,34 Q22,24 28,14", "#2F9E6B", 9), Line("M52,96 Q68,76 52,58 T54,24 Q58,12 52,4", "#1F7A4D", 9), Line("M74,96 Q62,82 74,68 T74,40", "#5CC48A", 9), Fill("M10,98 Q50,88 90,98 Z", Sand)]),
        Art("shell", "Scallop shell; seashell beach", () => [Fill("M34,78 L22,94 L78,94 L66,78 Z", "#E88AA6"), Edged("M50,88 L34,84 Q2,62 7,36 Q14,28 20,30 Q22,16 34,18 Q42,8 50,10 Q58,8 66,18 Q78,16 80,30 Q86,28 93,36 Q98,62 66,84 Z", "#F9B8C9", "#E88AA6", 3), Line("M48,84 L20,38 M49,82 L35,26 M50,82 L50,20 M51,82 L65,26 M52,84 L80,38", "#E88AA6", 3.4)]),
        Art("starfish", "Starfish; sea star beach", () => [new(StarWay(50, 52, 40, 5, 0.42), Brush(Orange), Brush(Orange), 14), .. Spun(5, 50, 52, 0, Dot(50, 22, 3.4, "#FFD0A3"), Dot(50, 33, 3.4, "#FFD0A3"), Dot(50, 43, 3, "#FFD0A3")), Dot(50, 52, 3.4, "#FFD0A3")]),
        Art("seaurchin", "Sea urchin; spikes", () => [.. Spun(22, 50, 50, 0, Fill("M46,50 L50,2 L54,50 Z", "#5B3B8C")), Dot(50, 50, 27, Violet), .. Spun(8, 50, 50, 10, Dot(50, 32, 2.6, "#D7BDF2")), .. Spun(5, 50, 50, 0, Dot(50, 41, 2.4, "#D7BDF2"))]),
    ];

    // ---- Pets, birds and insects --------------------------------------------------------------------------------------

    private static IEnumerable<Sticker> Living() =>
    [
        Art("fishbowl", "Fish bowl; goldfish aquarium pet", () =>
        {
            var bowl = Way("M26,12 L74,12 Q98,30 96,56 Q92,92 60,94 L40,94 Q8,92 4,56 Q2,30 26,12 Z");
            return [Shape(bowl, "#E0F2FC"), Within(bowl, "M0,34 Q25,28 50,34 T100,34 L100,100 L0,100 Z", "#8CCDF5"), Within(bowl, "M0,84 Q50,76 100,84 L100,100 L0,100 Z", Sand), Line("M80,84 Q74,72 80,62 T78,48", Green, 5), Fill("M28,58 Q42,40 60,56 L74,46 Q72,58 74,70 L60,62 Q42,76 28,58 Z", Orange), Dot(38, 56, 3, Dash), Fill("M44,49 Q50,40 56,51 Z", "#D9621A"), Dot(24, 46, 2.6, White), Dot(20, 38, 2, White), Box(20, 6, 60, 9, 4.5, "#8FC3DC")];
        }),
        Art("petbowl", "Food bowl; dog cat pet feed", () => [.. new[] { (28d, 40d, 9d), (42, 34, 10), (57, 33, 10), (71, 40, 9), (50, 42, 12) }.Select((k, i) => Dot(k.Item1, k.Item2, k.Item3, i % 2 == 0 ? Bark : "#A86F38")), Fill("M16,42 L84,42 L97,82 Q97,88 91,88 L9,88 Q3,88 3,82 Z", Red), Oval(50, 43, 35, 4, DeepRed), .. Placed(0.42, 29, 45, Bone(White))]),
        Art("doghouse", "Dog house; kennel pet", () => [Box(12, 44, 76, 52, 2, "#D9A066"), Line("M13,58 L87,58 M13,72 L87,72 M13,86 L87,86", "#B98045", 2.4), Fill("M50,2 L100,44 L92,54 L50,20 L8,54 L0,44 Z", Red), Fill("M14,49 L50,20 L86,49 Z", "#D9A066"), Fill("M32,96 L32,72 A18,18 0 0 1 68,72 L68,96 Z", "#4A2E1E"), .. Placed(0.26, 37, 26, Bone(White))]),
        Art("collar", "Collar; dog cat tag pet", () => [new(Round(50, 38, 42, 26), null, Brush(Red), 13), .. Spun(1, 50, 50, 0, Dot(24, 57, 3, Gold), Dot(38, 63, 3, Gold), Dot(62, 63, 3, Gold), Dot(76, 57, 3, Gold)), Ring(50, 70, 5, Iron, 3), Dot(50, 84, 13, Gold), .. Placed(0.16, 42, 76, [Heart(DeepRed, 1, 0, 0)])]),
        Art("birdcage", "Bird cage; budgie pet", () => [Ring(50, 5, 5, Amber, 3.4), Fill("M30,64 Q28,46 42,42 Q50,34 60,42 L68,46 L60,50 Q60,66 46,70 L28,82 Z", "#6CC24A"), Fill("M42,43 Q50,34 60,42 Q56,52 46,50 Z", Gold), Dot(55, 43, 2, Dash), Line("M20,72 L80,72", Bark, 4), Line("M14,88 L14,44 Q14,12 50,12 Q86,12 86,44 L86,88 M32,88 L32,42 Q34,18 50,12 M68,88 L68,42 Q66,18 50,12 M50,12 L50,34 M50,74 L50,88 M14,50 L30,50 M70,50 L86,50", Amber, 3.2), Box(8, 86, 84, 9, 4, "#C98A1E")]),
        Art("dogtag", "Dog tag; bone name pet", () => [Ring(50, 38, 9, Iron, 4), .. Placed(1, 0, 4, Bone(Gold)), Text("REX", 32, 47, 36, 14, "#7A5200")]),
        Art("dragonfly", "Dragonfly; insect", () => [.. Both([.. Turned(0, [new(Way("M52,34 Q76,10 98,18 Q96,34 54,40 Z"), Brush("#BFE8F5"), Brush("#5FB3CC"), 2.4), new(Way("M52,42 Q80,40 94,56 Q84,64 54,48 Z"), Brush("#BFE8F5"), Brush("#5FB3CC"), 2.4)])]), Line("M50,36 L50,95", "#2F8AA8", 6), Line("M48,58 L52,58 M48,68 L52,68 M48,78 L52,78", "#8CD6E8", 2.4), Oval(50, 36, 7, 12, "#2F8AA8"), Dot(44, 21, 6, "#3CCB7F"), Dot(56, 21, 6, "#3CCB7F")]),
        Art("beehive", "Beehive; honey bees", () => [Line("M50,8 L50,-2", Bark, 5), Oval(50, 16, 17, 10, Gold), Oval(50, 30, 29, 11, Amber), Oval(50, 46, 38, 12, Gold), Oval(50, 62, 40, 12, Amber), Oval(50, 78, 33, 11, Gold), Dot(50, 64, 10, "#5B3420"), Oval(84, 24, 8, 5.6, Gold), Line("M82,19 L82,29 M87,20 L87,28", Dash, 2.4), Oval(82, 16, 4, 5, "#D6EEF9"), Oval(89, 17, 4, 5, "#D6EEF9")]),
    ];

    private static Sticker.Part[] Bone(string color) => [Shape(new GeometryGroup { FillRule = FillRule.Nonzero, Children = { Rounded(18, 38, 64, 24, 4), Round(16, 38, 14, 14), Round(16, 62, 14, 14), Round(84, 38, 14, 14), Round(84, 62, 14, 14) } }, color)];

    // ---- Money and the stock market -----------------------------------------------------------------------------------

    private static Sticker.Part[] Coins(double x, double y, int many) => [.. Enumerable.Range(0, many).SelectMany(i => new[] { Box(x, y - i * 9, 30, 10, 4.5, "#C98A00"), Box(x, y - i * 9 - 1.6, 30, 8, 4, Gold), Box(x + 5, y - i * 9 + 1, 20, 2, 1, "#FFF0B0") })];
    private static Sticker.Part[] GoldBar(double x, double y) => [.. Placed(1, x, y, [Fill("M8,8 L16,0 L44,0 L52,8 Z", "#FFE38A"), Fill("M8,8 L52,8 L60,28 L0,28 Z", Gold), Line("M16,16 L44,16", Amber, 3)])];
    private static Sticker.Part[] Candle(double x, double high, double low, double top, double bottom, bool up) => [Line(string.Create(CultureInfo.InvariantCulture, $"M{x},{high} L{x},{low}"), up ? "#26B06B" : Red, 2.4), Box(x - 5, top, 10, bottom - top, 1, up ? "#26B06B" : Red)];
    private static Sticker.Part[] Screen(params Sticker.Part[] inside) => [Box(2, 10, 96, 80, 7, "#17212E"), Line("M8,30 L92,30 M8,50 L92,50 M8,70 L92,70", "#2B3A4D", 1.4), .. inside];
    private static Sticker.Part[] Bull() => [Line("M30,34 Q12,32 10,12 M70,34 Q88,32 90,12", "#EBDCC0", 9), Fill("M20,40 L4,46 Q8,58 24,54 Z M80,40 L96,46 Q92,58 76,54 Z", "#6B4026"), Fill("M24,36 Q50,18 76,36 L72,66 Q70,94 50,94 Q30,94 28,66 Z", Bark), Fill("M32,72 Q50,62 68,72 Q70,94 50,94 Q30,94 32,72 Z", "#D9A98A"), Dot(37, 50, 4.4, Dash), Dot(63, 50, 4.4, Dash), Dot(43, 80, 3, "#5B3420"), Dot(57, 80, 3, "#5B3420"), Line("M42,87 Q50,96 58,87", Gold, 3.4)];
    private static Sticker.Part[] BearHead() => [Dot(22, 24, 14, "#7A4A2E"), Dot(78, 24, 14, "#7A4A2E"), Dot(22, 24, 7, "#C99162"), Dot(78, 24, 7, "#C99162"), Oval(50, 54, 40, 38, "#7A4A2E"), Oval(50, 68, 20, 16, "#D9A98A"), Oval(50, 60, 7, 5, Dash), Line("M50,64 L50,72 M42,76 Q50,68 58,76", Dash, 3), Dot(34, 46, 4.4, Dash), Dot(66, 46, 4.4, Dash), Line("M26,35 L40,39 M74,35 L60,39", Dash, 3.4)];
    private static Sticker.Part[] ArrowUp(string color) => [Fill("M50,4 L88,46 L64,46 L64,96 L36,96 L36,46 L12,46 Z", color)];
    private static IEnumerable<Sticker.Part> ArrowDown(string color) => Turned(180, ArrowUp(color));

    private static Sticker Coin(string name, string says, string sign) => Art(name, says, () => [Dot(50, 50, 46, Amber), Dot(50, 50, 38, Gold), Arc(50, 50, 38, -80, -10, "#FFF0B0", 3), Text(sign, 26, 27, 48, 46, "#9A6B00")]);

    private static IEnumerable<Sticker> Money() =>
    [
        Coin("dollarcoin", "Dollar coin; money", "$"), Coin("eurocoin", "Euro coin; money", "€"), Coin("poundcoin", "Pound coin; money", "£"), Coin("yencoin", "Yen coin; money yuan", "¥"),
        Art("bitcoin", "Bitcoin; crypto coin money", () => [Dot(50, 50, 46, Orange), Ring(50, 50, 38, "#FFD0A3", 2.6), .. Turned(12, [Shape(Thick("M40,30 L40,70 M40,30 L54,30 A9.5,9.5 0 0 1 54,49 L40,49 M54,49 L56,49 A10.5,10.5 0 0 1 56,70 L40,70 M33,30 L40,30 M33,70 L40,70 M46,22 L46,30 M55,22 L55,30 M46,70 L46,78 M55,70 L55,78", 6), White)])]),
        Art("coins", "Stacks of coins; money savings", () => [.. Coins(2, 84, 3), .. Coins(35, 84, 6), .. Coins(68, 84, 9)]),
        Art("goldbars", "Gold bars; bullion money", () => [.. GoldBar(0, 58), .. GoldBar(62, 58), .. GoldBar(31, 28)]),
        Art("piggybank", "Piggy bank; save money savings", () => [Line("M8,50 Q0,46 4,38 Q10,36 8,44", "#E0708F", 4), Box(24, 76, 12, 18, 4, "#E0708F"), Box(58, 76, 12, 18, 4, "#E0708F"), Oval(46, 58, 39, 29, Pink), Fill("M58,34 L78,24 L76,46 Z", "#E0708F"), Fill("M72,48 L92,50 Q97,51 97,57 L97,67 Q97,73 91,73 L74,76 Z", Pink), Oval(94, 62, 5, 10, "#E0708F"), Dot(74, 50, 3.4, Dash), Line("M34,34 L54,34", "#A84863", 5), Dot(44, 14, 12, Amber), Dot(44, 14, 8.6, Gold), Text("$", 40, 9, 8, 10, "#9A6B00")]),
        Art("safe", "Safe; vault money secure", () => [Box(12, 86, 16, 9, 2, Dash), Box(72, 86, 16, 9, 2, Dash), Box(4, 6, 92, 82, 7, Slate), Box(13, 15, 74, 64, 4, Iron), Ring(46, 47, 17, Dash, 5), Dot(46, 47, 7, Dash), Line("M46,47 L46,32 M46,47 L59,55 M46,47 L33,55", Dash, 4), Box(74, 38, 6, 18, 2, Dash), Box(83, 22, 6, 12, 2, Dash), Box(83, 60, 6, 12, 2, Dash)]),
        Art("wallet", "Wallet; money cash", () => [Box(14, 8, 66, 30, 3, "#4FB56B"), Ring(47, 24, 8, "#BFE8CB", 3), Box(4, 22, 88, 68, 10, Bark), Box(4, 22, 88, 14, 7, "#A86F38"), Line("M12,82 L84,82", "#C99162", 2), Box(66, 47, 32, 20, 7, "#6B4026"), Dot(77, 57, 4.6, Gold)]),
        Art("cheque", "Cheque; check pay bank", () => [Card(0, 24, 100, 52, 4, "#E6F3EA", "#7FB592", 2.4), Text("BANK", 7, 32, 20, 6, "#2F7D52"), Line("M8,48 L60,48 M8,56 L44,56", "#9CC9AB", 2.4), Card(66, 40, 27, 12, 1, White, "#7FB592", 1.6), Text("$100", 69, 43, 21, 6, Dash), Line("M62,67 Q66,58 69,66 T76,64 T84,66 L92,63", "#2B4C86", 2.4), Text("0123 456", 8, 65, 30, 5, Slate)]),
        Art("percent", "Percent; discount interest rate", () => [Shape(StarWay(50, 50, 48, 14, 0.86), Red), Line("M66,30 L34,70", White, 7), Ring(35, 36, 8, White, 6), Ring(65, 64, 8, White, 6)]),
        Art("calculator", "Calculator; math count", () => [Box(16, 2, 68, 96, 9, Slate), Box(24, 10, 52, 21, 3, "#CFE3C4"), Text("1250", 38, 15.5, 34, 10, Dash), Grid(24, 38, 3, 4, 13.6, 13.6, 10.6, 10, White, 2), Grid(64.8, 38, 1, 3, 13.6, 13.6, 11.4, 10, Orange, 2), Box(64.8, 78.8, 11.4, 10, 2, Green)]),
        Art("invoice", "Invoice; bill pay amount", () => [.. Sheet(), Text("INVOICE", 28, 17, 34, 7, Blue), Line("M29,36 L56,36 M29,45 L52,45 M29,54 L56,54", Steel, 3.4), Line("M66,36 L74,36 M66,45 L74,45 M66,54 L74,54", Iron, 3.4), Line("M28,63 L74,63", Slate, 2), Box(48, 70, 27, 14, 3, Green), Text("$", 57, 73, 9, 8, White)]),
        Art("contract", "Contract; agreement sign document", () => [.. Sheet(), Text("CONTRACT", 28, 17, 36, 6, Dash), Line("M29,33 L73,33 M29,41 L73,41 M29,49 L73,49 M29,57 L60,57", Steel, 3.4), Line("M29,82 L56,82", Iron, 1.8), Line("M31,78 Q35,66 39,76 T47,73 L54,76", "#2B4C86", 2.8), Shape(StarWay(68, 76, 11, 10, 0.8), Red), Dot(68, 76, 5, "#F58A8E")]),
        Art("budgetpie", "Budget; pie chart money", () => [Pie(50, 52, 44, 0, 130, Blue), Pie(50, 52, 44, 130, 220, Gold), Pie(50, 52, 44, 220, 300, Green), .. Placed(1, -5, -6, [Pie(50, 52, 44, 300, 360, Red)]), Dot(50, 52, 19, White), Text("$", 41, 41, 18, 22, Dash)]),
        Art("moneygrowth", "Growing money; invest plant savings", () => [Line("M50,58 L50,26", Green, 5), Fill("M50,40 Q26,40 22,16 Q48,14 50,40 Z", "#4FB56B"), Fill("M50,30 Q52,6 80,4 Q80,30 50,30 Z", "#6CC24A"), .. Coins(18, 85, 3), .. Coins(52, 85, 3), .. Coins(35, 67, 2)]),
        Art("loanhouse", "Mortgage; house loan property real estate", () => [Box(16, 42, 60, 50, 2, "#F6E3C8"), Fill("M46,4 L92,44 L84,52 L46,19 L8,52 L0,44 Z", Red), Fill("M22,43 L46,21 L70,43 Z", "#F6E3C8"), Box(28, 60, 17, 32, 1, Bark), Dot(76, 74, 23, Amber), Dot(76, 74, 18.6, Gold), Line("M83,65 L69,83", "#9A6B00", 3.4), Ring(70, 68, 3.4, "#9A6B00", 3), Ring(82, 80, 3.4, "#9A6B00", 3)]),
        Art("taxform", "Tax form; taxes income", () => [.. Sheet(), Text("TAX", 28, 15, 28, 12, Red), .. from i in Enumerable.Range(0, 4) let y = 38 + i * 13d select Card(28, y, 8, 8, 1, White, Iron, 1.8), Line("M42,42 L72,42 M42,55 L66,55 M42,68 L72,68 M42,81 L60,81", Steel, 3.4), Line("M29,41 L32,45 L38,36 M29,67 L32,71 L38,62", Green, 3)]),
        Art("creditscore", "Credit score; rating gauge", () => [Arc(50, 60, 38, -90, -48, Red, 13), Arc(50, 60, 38, -42, -6, Orange, 13), Arc(50, 60, 38, 6, 42, Gold, 13), Arc(50, 60, 38, 48, 90, Green, 13), Line("M50,60 L70,38", Dash, 5), Dot(50, 60, 7, Dash), Text("750", 34, 74, 32, 14, Dash)]),
        Art("insurance", "Insurance; umbrella protection cover", () => [Fill("M28,96 L28,72 L46,58 L64,72 L64,96 Z", Water), Box(40, 80, 12, 16, 1, "#2B6CC4"), Line("M22,75 L46,56 L70,75", "#2B4C86", 5), Line("M82,42 L82,88 Q82,96 75,96", Bark, 4.4), Fill("M4,46 A46,42 0 0 1 96,46 Q89,38 81,46 Q73,38 65.5,46 Q58,38 50,46 Q42,38 34.5,46 Q27,38 19,46 Q11,38 4,46 Z", Red), Fill("M50,4 Q32,18 34.5,46 Q42,38 50,46 Q58,38 65.5,46 Q68,18 50,4 Z", "#F58A8E"), Line("M50,4 L50,-1", Bark, 4)]),

        Art("candles", "Candlestick chart; stocks trading market", () => Screen([.. Candle(14, 58, 82, 64, 78, true), .. Candle(27, 46, 74, 52, 68, true), .. Candle(40, 48, 76, 52, 70, false), .. Candle(53, 38, 72, 44, 66, true), .. Candle(66, 34, 60, 38, 54, false), .. Candle(79, 20, 58, 26, 50, true), .. Candle(90, 16, 40, 20, 34, true)])),
        Art("candleup", "Green candle; stock up bullish", () => [Line("M50,2 L50,98", "#1F8A55", 5), Box(30, 22, 40, 56, 3, "#26B06B"), Fill("M50,32 L62,48 L54,48 L54,66 L46,66 L46,48 L38,48 Z", White)]),
        Art("candledown", "Red candle; stock down bearish", () => [Line("M50,2 L50,98", DeepRed, 5), Box(30, 22, 40, 56, 3, Red), Fill("M50,68 L62,52 L54,52 L54,34 L46,34 L46,52 L38,52 Z", White)]),
        Art("bullmarket", "Bull market; stocks up rise", () => [.. Placed(0.42, 66, 0, ArrowUp("#26B06B")), .. Placed(0.8, -6, 22, Bull())]),
        Art("bearmarket", "Bear market; stocks down fall", () => [.. Placed(0.42, 66, 0, ArrowDown(Red)), .. Placed(0.8, -6, 22, BearHead())]),
        Art("ticker", "Stock ticker; price quote", () => [Box(-20, 32, 140, 36, 5, "#17212E"), Text("ABC", -13, 43, 32, 14, White), Fill("M34,43 L43,57 L25,57 Z", "#2FD180"), Text("+2.4%", 48, 43, 64, 14, "#2FD180")]),
        Art("stockup", "Stock up; gain rise green", () => [Box(2, 24, 96, 52, 9, "#1F9E60"), Fill("M24,36 L39,63 L9,63 Z", White), Text("+5%", 45, 40, 46, 20, White)]),
        Art("stockdown", "Stock down; loss fall red", () => [Box(2, 24, 96, 52, 9, "#D13B40"), Fill("M24,64 L39,37 L9,37 Z", White), Text("-5%", 47, 40, 42, 20, White)]),
        Art("linechart", "Line chart; graph statistics trend", () => Plot(Line("M12,74 L30,54 L46,62 L64,34 L88,18", Blue, 5), Dot(30, 54, 4.6, Blue), Dot(46, 62, 4.6, Blue), Dot(64, 34, 4.6, Blue), Dot(88, 18, 4.6, Blue))),
        Art("areachart", "Area chart; graph statistics", () => Plot(Fill("M8,92 L8,66 L28,50 L48,58 L68,32 L92,20 L92,92 Z", "#A9CDF8"), Line("M8,66 L28,50 L48,58 L68,32 L92,20", Blue, 4), Fill("M8,92 L8,80 L28,72 L48,76 L68,62 L92,56 L92,92 Z", Blue))),
        Art("piechart", "Pie chart; share statistics", () => [Pie(48, 54, 44, 80, 200, Blue), Pie(48, 54, 44, 200, 290, Orange), Pie(48, 54, 44, 290, 360, Violet), Pie(54, 48, 44, 0, 80, Green)]),
        Art("barsup", "Rising bars; growth chart profit", () => [Box(6, 66, 18, 28, 2, "#9CD8B4"), Box(29, 52, 18, 42, 2, "#6CC68F"), Box(52, 38, 18, 56, 2, "#3FAE6E"), Box(75, 22, 18, 72, 2, "#1F8A4D"), Line("M8,48 L34,34 L52,22 L76,4", Orange, 5), Fill("M64,-2 L86,-4 L80,16 Z", Orange)]),
        Art("barsdown", "Falling bars; chart loss decline", () => [Box(6, 22, 18, 72, 2, DeepRed), Box(29, 38, 18, 56, 2, Red), Box(52, 52, 18, 42, 2, "#F07C80"), Box(75, 66, 18, 28, 2, "#F9B3B5"), Line("M12,4 L42,16 L62,34 L82,48", Slate, 5), Fill("M74,54 L92,55 L88,37 Z", Slate)]),
        Art("portfolio", "Portfolio; briefcase stocks investment", () => [Line("M34,24 L34,12 L66,12 L66,24", "#6B4026", 7), Box(2, 22, 96, 70, 8, Bark), Box(14, 34, 72, 46, 3, Paper), Line("M20,70 L36,58 L48,64 L64,46 L80,40", "#1F9E60", 5), Box(44, 16, 12, 9, 2, Gold)]),
        Art("openingbell", "Opening bell; stock exchange market open", () => [Box(38, 0, 24, 12, 3, Bark), Fill("M50,10 Q80,14 80,50 L88,70 L12,70 L20,50 Q20,14 50,10 Z", Gold), Box(8, 68, 84, 9, 4.5, Amber), Dot(50, 81, 8, Bark), Line("M32,50 Q32,30 44,24", "#FFF0B0", 5), Text("OPEN", 32, 50, 36, 11, "#8A5C00")]),
        Art("tradescreen", "Trading screen; monitor stocks", () => [Box(41, 74, 18, 14, 0, Iron), Box(26, 85, 48, 9, 4, Slate), Box(0, 8, 100, 68, 6, Dash), Box(6, 14, 88, 56, 2, "#17212E"), .. Candle(16, 42, 62, 46, 58, true), .. Candle(29, 36, 60, 40, 54, false), .. Candle(42, 28, 54, 34, 50, true), .. Candle(55, 22, 44, 26, 40, true), Text("+12", 64, 20, 24, 9, "#2FD180"), Line("M66,42 L88,42 M66,50 L82,50 M66,58 L88,58", "#5A6A80", 2.6)]),
        Art("certificate", "Share certificate; stock bond paper", () => [Card(0, 16, 100, 68, 3, "#FBF6E3", "#B98F3A", 3), new(Rounded(5, 21, 90, 58, 2), null, Brush("#D9B96A"), 1.6), Text("STOCK", 26, 29, 48, 11, "#7A5200"), Line("M20,48 L80,48 M26,55 L74,55", "#D9B96A", 2.4), Line("M16,71 L40,71", "#B98F3A", 1.6), Fill("M70,70 L66,86 L72,82 L76,88 L78,70 Z", DeepRed), Shape(StarWay(74, 67, 10, 12, 0.82), Red), Dot(74, 67, 4.6, Gold)]),
        Art("dividend", "Dividend; share payout coin", () => [Pie(48, 52, 45, 70, 360, Amber), Pie(48, 52, 37, 70, 360, Gold), Pie(56, 46, 45, 0, 70, "#26B06B"), Text("$", 22, 38, 26, 32, "#9A6B00")]),
        Art("volume", "Trading volume; bars stocks", () => Screen(new[] { (12d, 24d, true), (23, 36, true), (34, 20, false), (45, 44, true), (56, 30, false), (67, 52, true), (78, 38, false), (89, 60, true) }.Select(v => Box(v.Item1 - 4, 84 - v.Item2, 8, v.Item2, 1, v.Item3 ? "#26B06B" : Red)).ToArray())),
        Art("globalmarket", "World market; global stocks economy", () =>
        {
            var ball = Round(50, 50, 44, 44);
            return [Shape(ball, "#2B6CC4"), Within(ball, "M10,28 Q30,10 44,20 Q52,32 38,38 Q34,52 26,48 Q14,40 10,36 Z M56,44 Q78,34 86,54 Q80,78 66,82 Q56,70 60,58 Z M60,8 Q82,14 88,28 Q74,34 64,24 Z M26,64 Q38,60 42,72 Q36,86 30,82 Z", "#5FA8E8"), Line("M-2,76 L20,58 L38,68 L62,38 L78,46 L100,14", White, 9), Line("M-2,76 L20,58 L38,68 L62,38 L78,46 L98,16", "#1F9E60", 5), Fill("M88,10 L106,4 L104,24 Z", "#1F9E60")];
        }),
    ];

    // ---- Office, school and computers ---------------------------------------------------------------------------------

    private static IEnumerable<Sticker> Desk() =>
    [
        Art("stickynote", "Sticky note; memo yellow post", () => [Fill("M6,8 L94,8 L94,70 L70,94 L6,94 Z", "#FFE45C"), Fill("M94,70 L70,70 L70,94 Z", "#E8BE2C"), Line("M20,28 L80,28 M20,42 L80,42 M20,56 L60,56", "#C99A12", 4)]),
        Art("checklist", "Checklist; to-do tasks done", () => [Card(12, 4, 76, 92, 6), .. from i in Enumerable.Range(0, 4) let y = 16 + i * 19d select Box(21, y, 12, 12, 3, i < 3 ? Green : Steel), Line("M24,22 L26.5,25 L30.5,19 M24,41 L26.5,44 L30.5,38 M24,60 L26.5,63 L30.5,57", White, 2.6), Line("M42,22 L78,22 M42,41 L70,41 M42,60 L76,60 M42,79 L66,79", Iron, 4)]),
        Art("folderdone", "Finished folder; file done", () => [Fill("M4,20 Q4,14 10,14 L36,14 L44,24 L88,24 Q94,24 94,30 L94,40 L4,40 Z", Amber), Box(4, 32, 90, 54, 6, Gold), Dot(76, 74, 21, Green), Line("M66,75 L73,82 L87,66", White, 6)]),
        Art("chalkboard", "Chalkboard; school blackboard class", () => [Box(2, 8, 96, 74, 4, Wood), Box(9, 15, 82, 60, 1, "#2F6B50"), Text("A B C", 18, 25, 48, 13, White), Line("M20,52 L44,52 M20,62 L36,62", "#CFE8DB", 2.6), Text("2+2=4", 54, 52, 30, 9, "#FFE98A"), Box(30, 81, 40, 7, 2, Bark), Box(36, 77, 12, 4, 1, White)]),
        Art("eraser", "Eraser; rubber correct", () => [.. Turned(-28, [Box(4, 32, 92, 36, 7, Pink), Box(40, 32, 56, 36, 7, Blue), Box(40, 32, 12, 36, 0, Blue), Line("M50,42 L86,42", "#7FB0F2", 4)])]),
        Art("diploma", "Diploma; certificate degree graduate", () => [Box(6, 20, 88, 50, 3, "#FBF3DA"), Box(0, 15, 100, 10, 5, "#EAD9A8"), Box(0, 65, 100, 10, 5, "#EAD9A8"), Text("DIPLOMA", 24, 32, 52, 9, Bark), Line("M20,48 L80,48 M28,55 L60,55", "#D9C48A", 2.6), Fill("M70,66 L64,96 L72,89 L78,97 L83,66 Z", DeepRed), Shape(StarWay(76, 62, 13, 12, 0.84), Red), Dot(76, 62, 6, Gold)]),
        Art("abcblocks", "ABC blocks; letters toy learn", () => [Box(2, 52, 45, 45, 5, Red), Box(53, 52, 45, 45, 5, Blue), Box(27, 3, 45, 45, 5, Green), Text("A", 38, 13, 23, 25, White), Text("B", 13, 62, 23, 25, White), Text("C", 64, 62, 23, 25, White)]),
        Art("server", "Server; computer network data", () => [Box(10, 4, 80, 28, 5, Slate), Box(10, 36, 80, 28, 5, Slate), Box(10, 68, 80, 28, 5, Slate), .. new[] { 18d, 50, 82 }.SelectMany(y => new[] { Dot(21, y, 3.6, "#2FD180"), Dot(32, y, 3.6, Gold), Line(string.Create(CultureInfo.InvariantCulture, $"M52,{y - 5} L80,{y - 5} M52,{y + 5} L80,{y + 5}"), Steel, 3.4) })]),
        Art("cloudsave", "Cloud backup; upload save", () => [Fill("M26,80 Q4,80 4,60 Q4,44 20,41 Q22,16 48,16 Q70,16 76,38 Q96,40 96,60 Q96,80 76,80 Z", Water), Line("M50,70 L50,46", White, 8), Fill("M32,50 L68,50 L50,30 Z", White)]),
        Art("code", "Code; programming html", () => [Box(2, 12, 96, 76, 7, Dash), Box(2, 12, 96, 16, 7, Slate), Dot(12, 20, 3, Red), Dot(21, 20, 3, Gold), Dot(30, 20, 3, "#2FD180"), Line("M34,42 L18,57 L34,72 M66,42 L82,57 L66,72", "#6BF0A8", 6), Line("M56,38 L44,76", White, 5)]),
        Art("terminal", "Terminal; command line console", () => [Box(2, 12, 96, 76, 7, "#17212E"), Box(2, 12, 96, 16, 7, Slate), Dot(12, 20, 3, Red), Dot(21, 20, 3, Gold), Dot(30, 20, 3, "#2FD180"), Line("M16,42 L30,53 L16,64", "#2FD180", 6), Line("M38,66 L62,66", White, 6)]),
        Art("database", "Database; data storage", () => [Fill("M10,18 L90,18 L90,82 Q90,96 50,96 Q10,96 10,82 Z", "#4F7FB0"), Line("M10,40 Q10,53 50,53 Q90,53 90,40 M10,62 Q10,75 50,75 Q90,75 90,62", White, 4), Oval(50, 18, 40, 13, "#8FB5DC"), Dot(78, 46, 2.6, "#6BF0A8"), Dot(78, 68, 2.6, "#6BF0A8")]),
        Art("usbstick", "USB stick; flash drive memory", () => [.. Turned(40, [Box(34, -4, 32, 26, 2, Steel), Box(40, 4, 7, 8, 1, Slate), Box(53, 4, 7, 8, 1, Slate), Box(26, 20, 48, 80, 9, Blue), Line("M36,32 L36,72", "#7FB0F2", 5), Dot(50, 88, 5, "#BFD7F9")])]),
        Art("window", "Program window; app computer", () => [Card(2, 10, 96, 80, 7), Fill("M3,27 L3,17 Q3,11 9,11 L91,11 Q97,11 97,17 L97,27 Z", Blue), Line("M83,15.6 L90,22.6 M90,15.6 L83,22.6 M70,19 L76,19", White, 2.6), Box(12, 36, 26, 44, 2, "#DCE6F2"), Line("M46,40 L88,40 M46,50 L80,50 M46,60 L88,60 M46,70 L70,70", Steel, 4)]),
        Art("smartwatch", "Smartwatch; time fitness", () => [Fill("M32,24 L36,0 L64,0 L68,24 Z M32,76 L36,100 L64,100 L68,76 Z", Slate), Box(18, 18, 64, 64, 15, Dash), Box(25, 25, 50, 50, 9, "#17212E"), Text("10:08", 30, 34, 40, 12, White), .. Placed(0.17, 30, 53, [Heart(Red, 1, 0, 0)]), Text("72", 51, 57, 15, 9, White), Box(81, 40, 6, 14, 2, Iron)]),
        Art("tablet", "Tablet; computer touch screen", () => [Box(12, 2, 76, 96, 9, Dash), Box(19, 11, 62, 76, 2, "#BFE3FB"), Grid(27, 19, 3, 4, 17, 16, 12, 11, Blue, 3), Grid(44, 35, 1, 2, 17, 32, 12, 11, Orange, 3), Grid(61, 19, 1, 2, 17, 32, 12, 11, Green, 3), Dot(50, 92.5, 3, Slate)]),
    ];

    // ---- Home and free time -------------------------------------------------------------------------------------------

    private static IEnumerable<Sticker> Fun() =>
    [
        Art("washer", "Washing machine; laundry clothes", () => [Box(8, 2, 84, 96, 7, "#DCE2EC"), Box(8, 2, 84, 19, 7, Iron), Dot(20, 11.5, 4.4, White), Dot(32, 11.5, 4.4, White), Box(56, 7, 28, 9, 2, "#12342A"), Dot(50, 58, 30, Slate), Dot(50, 58, 23, Sky), Fill("M27.4,54 Q38,46 50,56 T72.8,54 A23,23 0 0 1 27.4,54 Z", Water), Dot(42, 68, 3.4, White), Dot(56, 72, 4, White), Dot(60, 62, 2.6, White)]),
        Art("fridge", "Refrigerator; fridge kitchen cold", () => [Box(24, 94, 10, 5, 1, Dash), Box(66, 94, 10, 5, 1, Dash), Box(16, 2, 68, 94, 7, Steel), Line("M17,36 L83,36", Slate, 3), Line("M26,16 L26,28 M26,46 L26,66", Slate, 5), Box(54, 46, 16, 14, 1, "#FFE45C"), Dot(62, 46, 2.6, Red)]),
        Art("lamp", "Lamp; light living room", () => [Fill("M34,56 L66,56 L82,96 L18,96 Z", "#FFF3C4"), Box(46, 50, 8, 40, 0, Bark), Box(28, 88, 44, 9, 4, Bark), Fill("M30,6 L70,6 L90,54 L10,54 Z", Orange), Line("M38,14 L26,46", "#FFD0A3", 5)]),
        Art("dumbbell", "Dumbbell; gym fitness weights", () => [.. Turned(-32, [Line("M20,50 L80,50", Iron, 9), Box(4, 26, 15, 48, 5, Dash), Box(81, 26, 15, 48, 5, Dash), Box(-7, 35, 12, 30, 4, Slate), Box(95, 35, 12, 30, 4, Slate)])]),
        Art("whistle", "Whistle; referee sport", () => [Line("M20,34 Q6,20 14,6", Blue, 4), Fill("M34,24 L96,24 L96,46 L70,46 A29,29 0 1 1 34,28 Z", Red), Dot(42, 57, 11, DeepRed), Box(62, 24, 12, 12, 0, DeepRed), Ring(20, 38, 5, Iron, 3.4)]),
        Art("scoreboard", "Scoreboard; game result points", () => [Line("M22,76 L22,96 M78,76 L78,96", Slate, 6), Box(0, 10, 100, 68, 6, "#1F5C49"), Text("HOME", 11, 19, 28, 7, White), Text("GUEST", 60, 19, 30, 7, White), Box(10, 33, 32, 36, 3, Dash), Box(58, 33, 32, 36, 3, Dash), Text("3", 17, 40, 18, 22, Gold), Text("2", 65, 40, 18, 22, Gold), Dot(50, 45, 3, White), Dot(50, 57, 3, White)]),
        Art("kettlebell", "Kettlebell; gym fitness weight", () => [Line("M34,42 Q22,8 50,8 Q78,8 66,42", Dash, 11), Fill("M30,36 L70,36 Q92,50 90,72 Q86,94 70,94 L30,94 Q14,94 10,72 Q8,50 30,36 Z", Dash), Dot(50, 66, 17, Red), Text("16", 40, 60, 20, 12, White)]),
        Art("podium", "Podium; winner first second third", () => [Box(2, 58, 32, 38, 2, Steel), Box(66, 68, 32, 28, 2, "#D9955C"), Box(34, 40, 32, 56, 2, Gold), Text("1", 44, 54, 12, 20, "#8A5C00"), Text("2", 12, 68, 13, 16, Slate), Text("3", 76, 74, 13, 14, "#6B3F1E"), Shape(StarWay(50, 20, 17), Amber)]),
        Art("vinyl", "Record; vinyl music", () => [Dot(50, 50, 46, "#22242C"), Ring(50, 50, 38, "#454956", 1.6), Ring(50, 50, 31, "#454956", 1.6), Ring(50, 50, 24, "#454956", 1.6), Arc(50, 50, 35, 20, 60, "#7A8194", 5), Arc(50, 50, 35, 200, 240, "#7A8194", 5), Dot(50, 50, 16, Red), Dot(50, 50, 3.4, White)]),
        Art("easel", "Easel; painting canvas art", () => [Line("M50,2 L50,20 M34,70 L20,98 M66,70 L80,98 M50,74 L50,92", Bark, 5.4), Card(12, 14, 76, 56, 2, "#CDEBFA", Bark, 4), Dot(68, 30, 7, Gold), Fill("M14,68 L14,56 L34,34 L50,54 L62,44 L86,62 L86,68 Z", "#5FB357"), Box(10, 69, 80, 7, 2, Wood)]),
        Art("metronome", "Metronome; beat tempo music", () => [Fill("M38,4 L62,4 L84,94 L16,94 Z", Bark), Fill("M40,14 L60,14 L72,68 L28,68 Z", "#F3DDA8"), Line("M44,26 L56,26 M42,36 L58,36 M40,46 L60,46 M38,56 L62,56", "#C99162", 2), Line("M50,72 L72,8", Dash, 3.4), Fill("M60,24 L74,28 L70,40 L57,36 Z", Red), Box(10, 90, 80, 8, 3, "#6B4026")]),
        Art("blocks", "Building blocks; bricks toy", () => [Box(12, 44, 14, 8, 2, "#2A62B5"), Box(32, 44, 14, 8, 2, "#2A62B5"), Box(54, 44, 14, 8, 2, "#D9A400"), Box(74, 44, 14, 8, 2, "#D9A400"), Box(6, 50, 44, 42, 3, Blue), Box(50, 50, 44, 42, 3, Gold), Box(33, 4, 14, 8, 2, DeepRed), Box(53, 4, 14, 8, 2, DeepRed), Box(28, 10, 44, 36, 3, Red)]),
        Art("paperplane", "Paper plane; send message", () => [Fill("M2,46 L98,6 L44,58 Z", "#BFD7F9"), Fill("M98,6 L44,58 L42,92 L58,68 Z", Blue), Fill("M98,6 L58,68 L80,82 Z", "#8FB9F5"), Fill("M44,58 L42,92 L58,68 Z", "#2A62B5")]),
        Art("ornament", "Christmas ornament; ball tree", () =>
        {
            var ball = Round(50, 60, 38, 38);
            return [Ring(50, 7, 6, Amber, 3.4), Box(41, 12, 18, 13, 2, Amber), Shape(ball, Red), Stripes(ball, "M5,60 L15,50 L25,60 L35,50 L45,60 L55,50 L65,60 L75,50 L85,60 L95,50", White, 5), Stripes(ball, "M0,72 L100,72", Gold, 4), Arc(50, 60, 29, -60, -20, "#F9B3B5", 5)];
        }),
        Art("wreath", "Christmas wreath; door", () => [.. Spun(16, 50, 48, 0, Dot(50, 16, 11, "#2F8A55")), .. Spun(16, 50, 48, 11, Dot(50, 14, 5, "#4FB56B")), .. Spun(7, 50, 48, 26, Dot(50, 18, 4, Red)), Fill("M50,80 L26,66 L26,94 Z M50,80 L74,66 L74,94 Z", Red), Fill("M46,82 L36,104 L46,100 L50,88 L54,100 L64,104 L54,82 Z", DeepRed), Dot(50, 80, 7, DeepRed)]),
        Art("easteregg", "Easter egg; painted spring", () =>
        {
            var egg = Way("M50,2 Q84,14 86,60 Q84,98 50,98 Q16,98 14,60 Q16,14 50,2 Z");
            return [Shape(egg, "#8CC9F2"), Within(egg, "M0,0 L100,0 L100,30 L0,30 Z", Pink), Within(egg, "M0,68 L100,68 L100,100 L0,100 Z", "#FFE45C"), Stripes(egg, "M4,40 L16,30 L28,40 L40,30 L52,40 L64,30 L76,40 L88,30 L100,40", White, 5), Stripes(egg, "M0,68 L100,68", Violet, 5), Dot(30, 55, 4, White), Dot(50, 55, 4, White), Dot(70, 55, 4, White), Dot(36, 82, 4, Orange), Dot(50, 86, 4, Orange), Dot(64, 82, 4, Orange)];
        }),
        Art("partyhat", "Party hat; birthday", () =>
        {
            var hat = Way("M50,12 L86,94 L14,94 Z");
            return [Shape(hat, Violet), Stripes(hat, "M0,52 L100,28 M0,80 L100,56 M0,108 L100,84", Gold, 8), .. Spun(8, 50, 11, 0, Line("M50,11 L50,0", Red, 4)), Dot(50, 11, 5, Orange), Line("M14,94 Q50,102 86,94", Pink, 6)];
        }),
        Art("bunting", "Bunting; pennants party garland", () => [Fill("M4,30 L24,37 L10,60 Z", Red), Fill("M28,38 L48,41 L37,64 Z", Gold), Fill("M52,41 L72,38 L63,64 Z", Blue), Fill("M76,37 L96,30 L90,60 Z", Green), Line("M0,28 Q50,54 100,28", Bark, 3.4)]),
        Art("hanger", "Clothes hanger; wardrobe", () => [Line("M50,42 L50,34 Q62,30 60,20 Q56,10 46,14 Q40,17 41,23", Iron, 5), Line("M50,42 L6,74 Q4,82 12,82 L88,82 Q96,82 94,74 Z", Wood, 8)]),
        Art("beanie", "Beanie; winter hat knit", () => [Dot(50, 12, 12, White), Dot(50, 12, 10, "#DCE6F2"), Fill("M12,66 Q10,20 50,20 Q90,20 88,66 Z", Red), Line("M30,30 Q26,46 27,64 M50,24 L50,64 M70,30 Q74,46 73,64", DeepRed, 4), Box(6, 62, 88, 26, 9, "#F0646A"), Line("M20,67 L20,83 M32,67 L32,83 M44,67 L44,83 M56,67 L56,83 M68,67 L68,83 M80,67 L80,83", DeepRed, 3)]),
        Art("button", "Button; sew clothes", () => [Dot(50, 50, 44, Blue), Ring(50, 50, 34, "#2A62B5", 4), Dot(40, 40, 5.4, "#1F3F78"), Dot(60, 40, 5.4, "#1F3F78"), Dot(40, 60, 5.4, "#1F3F78"), Dot(60, 60, 5.4, "#1F3F78"), Line("M40,40 L60,60 M60,40 L40,60", White, 3)]),
    ];
}
