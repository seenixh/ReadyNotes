using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace ReadyNotes.Documents;

// Stickers that are many of a kind: words, letters, calendar pages, math signs and the chemical elements.
public static partial class Stickers
{
    private static IEnumerable<Sticker> Sets() => [.. MoreWords(), .. Letters(), .. Pages(), .. MathSigns(), .. Elements()];

    // ---- Words --------------------------------------------------------------------------------------------------------

    private enum Kind { Label, Stamp, Burst, Bubble, Ribbon, Arrow }

    private const double Capital = 21;
    private static double WidthOf(string words) => Words(words, new Rect(0, 0, 10000, Capital), "#000000").Way.Bounds.Width;

    // As wide as its words, which are always equally high
    private static Sticker Say(string name, string words, string color, Kind kind = Kind.Label, string finds = "", string ink = White)
    {
        double wide = Math.Max(34, Math.Ceiling(WidthOf(words)));
        string N(double number) => number.ToString("0.##", CultureInfo.InvariantCulture);
        Sticker Made(double width, double height, Func<IEnumerable<Sticker.Part>> parts) => new("w-" + name, words, new Size(width, height), true, parts, finds);
        double w;
        switch (kind)
        {
            case Kind.Stamp: // Turned a little, like one of rubber
                w = wide + 44;
                double turn = 6 * Math.PI / 180, high = 58 + w * Math.Sin(turn);
                return Made(w + 8, Math.Ceiling(high), () =>
                {
                    var by = Matrix.Identity;
                    by.Translate(4, (high - 58) / 2);
                    by.RotateAt(-6, w / 2 + 4, high / 2);
                    return new Sticker.Part[] { new(Rounded(8, 8, w - 16, 42, 7), Brushes.White, Brush(color), 3.6), new(Rounded(13, 13, w - 26, 32, 4), null, Brush(color), 1.4), Words(words, new Rect(20, 19.5, w - 40, Capital - 2), color) }.Select(p => p.Moved(by));
                });
            case Kind.Burst:
                w = wide + 62;
                return Made(w, 92, () =>
                {
                    var star = new GeometryGroup { FillRule = FillRule.Nonzero, Children = { StarWay(0, 0, 40, 18, 0.84) } };
                    star.Transform = new ScaleTransform((w - 12) / 80, 1);
                    star.Transform = new MatrixTransform((w - 12) / 80, 0, 0, 1, w / 2, 46);
                    return [new(star, Brush(color), null, 0), Words(words, new Rect(31, 46 - Capital / 2, w - 62, Capital), ink)];
                });
            case Kind.Bubble:
                w = wide + 40;
                return Made(w, 74, () => [Shape(new GeometryGroup { FillRule = FillRule.Nonzero, Children = { Rounded(6, 6, w - 12, 48, 17), Way($"M{N(w * 0.24)},48 L{N(w * 0.24 + 22)},48 L{N(w * 0.2)},68 Z") } }, color), Words(words, new Rect(20, 19.5, w - 40, Capital), ink)]);
            case Kind.Ribbon:
                w = wide + 74;
                return Made(w, 64, () => [Fill($"M6,18 L34,18 L34,58 L6,58 L17,38 Z M{N(w - 6)},18 L{N(w - 34)},18 L{N(w - 34)},58 L{N(w - 6)},58 L{N(w - 17)},38 Z", Darker(color)), Box(22, 6, w - 44, 44, 3, color), Words(words, new Rect(37, 17.5, w - 74, Capital), ink)]);
            case Kind.Arrow:
                w = wide + 56;
                return Made(w, 58, () => [Edged($"M10,10 L{N(w - 32)},10 L{N(w - 9)},29 L{N(w - 32)},48 L10,48 Z", color, color, 6), Words(words, new Rect(20, 18.5, w - 56, Capital), ink)]);
            default:
                w = wide + 36;
                return Made(w, 58, () => [Box(6, 6, w - 12, 46, 12, color), new(Rounded(10.5, 10.5, w - 21, 37, 8.5), null, Brush(ink == White ? "#80FFFFFF" : "#6643330A"), 1.4), Words(words, new Rect(18, 18.5, w - 36, Capital), ink)]);
        }
    }

    private static string Darker(string color)
    {
        var c = (Color)ColorConverter.ConvertFromString(color);
        return Color.FromRgb((byte)(c.R * 0.72), (byte)(c.G * 0.72), (byte)(c.B * 0.72)).ToString(CultureInfo.InvariantCulture);
    }

    private static IEnumerable<Sticker> MoreWords()
    {
        const string ink = "#43330A", yellow = "#FFD43B";
        return
        [
            Say("yes", "Yes", Green, Kind.Bubble, "agree"), Say("no", "No", Red, Kind.Bubble, "disagree"), Say("ok", "OK", Blue, Kind.Bubble, "okay"), Say("maybe", "Maybe", Violet, Kind.Bubble), Say("hello", "Hello!", "#F2702B", Kind.Bubble, "hi greeting"), Say("welcome", "Welcome", "#0F9C8C", Kind.Ribbon), Say("please", "Please", "#DB4A92", Kind.Bubble), Say("sorry", "Sorry", "#5E6FC2", Kind.Bubble, "apology"),
            Say("congrats", "Congratulations", "#DB4A92", Kind.Ribbon, "congrats party"), Say("birthday", "Happy birthday", Violet, Kind.Ribbon, "party"), Say("luck", "Good luck", Green, Kind.Ribbon), Say("getwell", "Get well soon", "#0F9C8C", Kind.Ribbon, "sick health"), Say("loveit", "Love it", Red, Kind.Bubble, "heart"), Say("favorite", "Favorite", yellow, Kind.Label, "best", ink), Say("perfect", "Perfect!", Green, Kind.Burst), Say("welldone", "Well done", Blue, Kind.Ribbon, "good job"), Say("super", "Super!", "#F2702B", Kind.Burst), Say("fun", "Fun!", "#DB4A92", Kind.Burst), Say("yum", "Yum!", yellow, Kind.Burst, "food delicious", ink), Say("tasty", "Tasty", "#C8503A", Kind.Bubble, "food delicious"),
            Say("start", "Start", Green, Kind.Arrow, "begin"), Say("stop", "Stop", Red), Say("go", "Go!", Green, Kind.Burst), Say("next", "Next", Blue, Kind.Arrow), Say("end", "The end", "#33343A", Kind.Label, "finish"), Say("now", "Now", Red, Kind.Label), Say("later", "Later", Violet), Say("today", "Today", Blue), Say("tomorrow", "Tomorrow", "#5E6FC2"), Say("thisweek", "This week", "#0F9C8C"), Say("weekend", "Weekend", "#DB4A92"), Say("always", "Always", "#1F7A4D"), Say("never", "Never", "#A81F2D"),
            Say("progress", "In progress", Blue, Kind.Arrow, "working"), Say("waiting", "Waiting", "#EBA900", Kind.Label, "pending", ink), Say("hold", "On hold", "#7A8194", Kind.Label, "paused"), Say("review", "Review", Violet, Kind.Label, "check"), Say("approved", "APPROVED", "#1F8A4D", Kind.Stamp, "accepted ok"), Say("rejected", "REJECTED", "#C22F36", Kind.Stamp, "denied"), Say("canceled", "CANCELED", "#8A3A3F", Kind.Stamp, "cancelled off"), Say("finished", "FINISHED", "#1F8A4D", Kind.Stamp, "done complete"), Say("draft", "DRAFT", "#5E6675", Kind.Stamp), Say("final", "FINAL", "#2B4C86", Kind.Stamp), Say("copy", "COPY", "#2B6CC4", Kind.Stamp), Say("sample", "SAMPLE", "#B5522F", Kind.Stamp, "example"),
            Say("passed", "PASSED", "#1F8A4D", Kind.Stamp, "exam test"), Say("failed", "FAILED", "#C22F36", Kind.Stamp, "exam test"), Say("fixed", "Fixed", Green, Kind.Label, "repaired solved"), Say("broken", "Broken", "#A81F2D", Kind.Label, "defect"), Say("bug", "Bug", Red, Kind.Label, "error"), Say("test", "Test", "#0F9C8C"), Say("danger", "Danger", Red, Kind.Label, "warning"), Say("caution", "Caution", yellow, Kind.Label, "warning", ink), Say("fragile", "FRAGILE", "#C22F36", Kind.Stamp, "glass careful"), Say("private", "Private", "#33343A", Kind.Label, "personal"), Say("secret", "TOP SECRET", "#C22F36", Kind.Stamp), Say("confidential", "CONFIDENTIAL", "#2B4C86", Kind.Stamp, "private secret"),
            Say("paid", "PAID", "#1F8A4D", Kind.Stamp, "money invoice bill"), Say("due", "Due", "#F2702B", Kind.Label, "money pay date"), Say("overdue", "OVERDUE", "#C22F36", Kind.Stamp, "late money invoice"), Say("pay", "Pay", Blue, Kind.Arrow, "money"), Say("sale", "Sale", Red, Kind.Burst, "discount shop"), Say("sold", "SOLD", "#C22F36", Kind.Stamp), Say("free", "Free", Green, Kind.Burst), Say("buy", "BUY", "#1F9E60", Kind.Arrow, "stocks trade"), Say("sell", "SELL", "#D13B40", Kind.Arrow, "stocks trade"), Say("holdit", "HOLD", "#EBA900", Kind.Label, "stocks keep", ink), Say("profit", "Profit", "#1F9E60", Kind.Label, "gain money stocks"), Say("loss", "Loss", "#D13B40", Kind.Label, "money stocks"), Say("bullish", "Bullish", "#1F9E60", Kind.Label, "stocks up bull"), Say("bearish", "Bearish", "#D13B40", Kind.Label, "stocks down bear"), Say("budget", "Budget", "#0F9C8C", Kind.Label, "money plan"), Say("tax", "Tax", "#5E6675", Kind.Label, "money taxes"),
            Say("call", "Call", Green, Kind.Label, "phone"), Say("email", "E-mail", Blue, Kind.Label, "mail write"), Say("meeting", "Meeting", "#5E6FC2", Kind.Label, "appointment"), Say("readme", "Read me", "#F2702B", Kind.Arrow), Say("remember", "Remember", yellow, Kind.Label, "don't forget", ink), Say("homework", "Homework", Violet, Kind.Label, "school"), Say("exam", "Exam", "#A81F2D", Kind.Label, "school test"), Say("recipe", "Recipe", "#C8503A", Kind.Ribbon, "cooking food"), Say("shopping", "Shopping", "#DB4A92", Kind.Label, "list store"), Say("vacation", "Vacation", "#1FA3C2", Kind.Ribbon, "holiday travel"), Say("doctor", "Doctor", "#1E8C7A", Kind.Label, "appointment health"), Say("medicine", "Medicine", "#1E8C7A", Kind.Label, "pills health"),
            Say("here", "Here", Red, Kind.Arrow, "place"), Say("exit", "EXIT", "#1F8A4D", Kind.Arrow, "way out sign"), Say("entrance", "ENTRANCE", "#2B6CC4", Kind.Arrow, "way in sign"), Say("north", "North", Red, Kind.Label, "direction compass"), Say("south", "South", "#2B4C86", Kind.Label, "direction compass"), Say("east", "East", "#EBA900", Kind.Label, "direction compass", ink), Say("west", "West", "#0F9C8C", Kind.Label, "direction compass"),
        ];
    }

    // ---- Letters and calendar pages -----------------------------------------------------------------------------------

    private static readonly string[] Colors = [Red, "#F2702B", "#EBA900", Green, "#0F9C8C", Blue, "#5E6FC2", Violet, "#DB4A92"];

    private static IEnumerable<Sticker> Letters() => Enumerable.Range(0, 26).Select(i =>
    {
        char letter = (char)('A' + i);
        return Art($"letter-{char.ToLowerInvariant(letter)}", $"Letter {letter}; alphabet abc", () => [Text(letter.ToString(), 0, 0, 100, 74, Colors[i % Colors.Length])]);
    });

    private static Sticker.Part[] Page(string color, params Sticker.Part[] on) => [Card(4, 10, 92, 86, 9), Fill("M4,34 L4,19 Q4,10 13,10 L87,10 Q96,10 96,19 L96,34 Z", color), Line("M27,4 L27,17 M73,4 L73,17", Slate, 6), .. on];

    private static IEnumerable<Sticker> Pages()
    {
        string[] days = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"], months = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
        foreach (var (day, i) in days.Select((d, i) => (d, i)))
        {
            var color = i > 4 ? Red : Colors[i + 3];
            yield return Art(day.ToLowerInvariant(), $"{day}; calendar day week", () => Page(color, Text(day[..3].ToUpperInvariant(), 14, 52, 72, 26, color)));
        }
        foreach (var (month, i) in months.Select((m, i) => (m, i)))
        {
            var color = Colors[i % Colors.Length];
            yield return Art($"month-{i + 1}", $"{month}; calendar month", () => Page(color, Text(month[..3].ToUpperInvariant(), 15, 44, 70, 22, color), Grid(16, 76, 7, 2, 10, 8, 7, 5, Steel, 1)));
        }
        for (int d = 1; d <= 31; d++)
        {
            int day = d;
            yield return Art($"day-{day}", $"Day {day}; calendar date number", () => Page(Red, Text(day.ToString(CultureInfo.InvariantCulture), 20, 45, 60, 38, Dash)));
        }
    }

    // ---- Math ---------------------------------------------------------------------------------------------------------

    private static IEnumerable<Sticker> MathSigns()
    {
        (string Name, string Says, string Sign)[] signs =
        [
            ("pi", "Pi; circle 3.14", "π"), ("sum", "Sum; sigma total", "Σ"), ("root", "Square root", "√"), ("integral", "Integral; calculus", "∫"), ("delta", "Delta; change difference", "Δ"), ("omega", "Omega; ohm", "Ω"), ("alpha", "Alpha; angle", "α"), ("beta", "Beta; angle", "β"), ("gamma", "Gamma; angle", "γ"), ("theta", "Theta; angle", "θ"), ("lambda", "Lambda; wavelength", "λ"), ("mu", "Mu; micro", "μ"), ("sigma", "Small sigma; deviation", "σ"), ("phi", "Phi; golden ratio", "φ"),
            ("approx", "About equal; approximately", "≈"), ("notequal", "Not equal", "≠"), ("atmost", "Less or equal; at most", "≤"), ("atleast", "Greater or equal; at least", "≥"), ("less", "Less than", "<"), ("more", "Greater than", ">"), ("plusminus", "Plus or minus; tolerance", "±"), ("partial", "Partial derivative; calculus", "∂"), ("degree", "Degrees Celsius; temperature", "°C"), ("squared", "x squared; power", "x²"), ("cubed", "x cubed; power", "x³"), ("half", "One half; fraction", "½"), ("quarter", "One quarter; fraction", "¼"), ("threequarters", "Three quarters; fraction", "¾"),
        ];
        (string Name, string Says, string Formula)[] formulas =
        [
            ("pythagoras", "Pythagoras; triangle theorem formula", "a²+b²=c²"), ("line", "Line equation; slope formula", "y=mx+b"), ("circle", "Area of a circle; formula", "A=πr²"), ("force", "Force; newton physics formula", "F=ma"), ("ohm", "Ohm's law; voltage electricity formula", "V=IR"), ("power", "Electric power; watt formula", "P=VI"), ("gas", "Ideal gas law; chemistry formula", "PV=nRT"),
        ];
        foreach (var (s, i) in signs.Select((s, i) => (s, i))) yield return Art("math-" + s.Name, s.Says + " math sign", () => [Text(s.Sign, 0, 0, 100, 74, Colors[(i + 5) % Colors.Length])]);
        foreach (var (f, i) in formulas.Select((f, i) => (f, i))) yield return Art("math-" + f.Name, f.Says + " math", () => [Text(f.Formula, 0, 0, 100, 40, Colors[(i * 2 + 5) % Colors.Length])]);
    }

    // ---- The chemical elements ----------------------------------------------------------------------------------------

    private const string ElementNames =
        "H Hydrogen,He Helium,Li Lithium,Be Beryllium,B Boron,C Carbon,N Nitrogen,O Oxygen,F Fluorine,Ne Neon,Na Sodium,Mg Magnesium,Al Aluminum,Si Silicon,P Phosphorus,S Sulfur,Cl Chlorine,Ar Argon,K Potassium,Ca Calcium,Sc Scandium,Ti Titanium,V Vanadium,Cr Chromium,Mn Manganese,Fe Iron,Co Cobalt,Ni Nickel,Cu Copper,Zn Zinc," +
        "Ga Gallium,Ge Germanium,As Arsenic,Se Selenium,Br Bromine,Kr Krypton,Rb Rubidium,Sr Strontium,Y Yttrium,Zr Zirconium,Nb Niobium,Mo Molybdenum,Tc Technetium,Ru Ruthenium,Rh Rhodium,Pd Palladium,Ag Silver,Cd Cadmium,In Indium,Sn Tin,Sb Antimony,Te Tellurium,I Iodine,Xe Xenon,Cs Cesium,Ba Barium,La Lanthanum,Ce Cerium,Pr Praseodymium,Nd Neodymium," +
        "Pm Promethium,Sm Samarium,Eu Europium,Gd Gadolinium,Tb Terbium,Dy Dysprosium,Ho Holmium,Er Erbium,Tm Thulium,Yb Ytterbium,Lu Lutetium,Hf Hafnium,Ta Tantalum,W Tungsten,Re Rhenium,Os Osmium,Ir Iridium,Pt Platinum,Au Gold,Hg Mercury,Tl Thallium,Pb Lead,Bi Bismuth,Po Polonium,At Astatine,Rn Radon,Fr Francium,Ra Radium,Ac Actinium,Th Thorium," +
        "Pa Protactinium,U Uranium,Np Neptunium,Pu Plutonium,Am Americium,Cm Curium,Bk Berkelium,Cf Californium,Es Einsteinium,Fm Fermium,Md Mendelevium,No Nobelium,Lr Lawrencium,Rf Rutherfordium,Db Dubnium,Sg Seaborgium,Bh Bohrium,Hs Hassium,Mt Meitnerium,Ds Darmstadtium,Rg Roentgenium,Cn Copernicium,Nh Nihonium,Fl Flerovium,Mc Moscovium,Lv Livermorium,Ts Tennessine,Og Oganesson";

    private static IEnumerable<Sticker> Elements() => ElementNames.Split(',').Select((element, i) =>
    {
        var (sign, name, number) = (element[..element.IndexOf(' ')], element[(element.IndexOf(' ') + 1)..], i + 1);
        // One color for each kind of element
        var color = number switch
        {
            1 or 6 or 7 or 8 or 15 or 16 or 34 => Green,
            9 or 17 or 35 or 53 or 85 or 117 => "#0F9C8C",
            2 or 10 or 18 or 36 or 54 or 86 or 118 => Violet,
            3 or 11 or 19 or 37 or 55 or 87 => Red,
            4 or 12 or 20 or 38 or 56 or 88 => "#F2702B",
            5 or 14 or 32 or 33 or 51 or 52 => "#8A7A3C",
            13 or 31 or 49 or 50 or 81 or 82 or 83 or 84 or >= 113 and <= 116 => "#5E6FC2",
            >= 57 and <= 71 => "#DB4A92",
            >= 89 and <= 103 => "#A8518F",
            _ => Blue,
        };
        return Art($"el-{sign.ToLowerInvariant()}", $"{name}; {sign} chemical element {number}", () => [Box(4, 4, 92, 92, 9, color), Text(sign, 18, 30, 64, 34, White), Text(number.ToString(CultureInfo.InvariantCulture), 10, 11, 24, 10, White), Text(name, 12, 76, 76, 9, White)]);
    });
}
