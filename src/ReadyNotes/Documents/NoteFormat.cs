using System.Globalization;
using System.Windows;

namespace ReadyNotes.Documents;

/// <summary>What a note is like on paper: the sheet, its margins (in points) and what stands above and below the text on each page.</summary>
public sealed record PageSetup
{
    public const double LeastMargin = 0, MostMargin = 288;

    public double Left { get; init; } = 54;
    public double Top { get; init; } = 54;
    public double Right { get; init; } = 54;
    public double Bottom { get; init; } = 54;
    public string Header { get; init; } = "";
    public ParaAlign HeaderAlign { get; init; } = ParaAlign.Left;
    public string Footer { get; init; } = "";
    public ParaAlign FooterAlign { get; init; } = ParaAlign.Center;
    /// <summary>One of <see cref="Papers"/>; empty for the one used in this country.</summary>
    public string Paper { get; init; } = "";

    public static readonly PageSetup Original = new();

    /// <summary>The sheets to choose from, in points.</summary>
    public static readonly (string Name, double Width, double Height)[] Papers = [("Letter", 612, 792), ("Legal", 612, 1008), ("A4", 595.3, 841.9), ("A5", 419.5, 595.3)];

    /// <summary>Whether lengths are said in centimeters here, and A4 is the usual sheet.</summary>
    public static bool IsMetric => new RegionInfo(CultureInfo.CurrentCulture.Name is { Length: > 2 } name ? name : "US").IsMetric;
    public static string UsualPaper => IsMetric ? "A4" : "Letter";
    public string PaperName => Papers.Any(p => p.Name == Paper) ? Paper : UsualPaper;

    /// <summary>The sheet's size, in the units windows are drawn in.</summary>
    public Size Sheet => Papers.First(p => p.Name == PaperName) is var p ? new Size(Math.Round(p.Width * NoteLook.PxPerPt), Math.Round(p.Height * NoteLook.PxPerPt)) : default;

    // The least room a line above or below the text needs
    private const double LineRoom = 34;

    /// <summary>The room around the text on a sheet, in the units windows are drawn in. Some width and height always stays for the text.</summary>
    public Thickness Around(Size sheet, bool above, bool below)
    {
        double left = Left * NoteLook.PxPerPt, right = Right * NoteLook.PxPerPt, top = Top * NoteLook.PxPerPt, bottom = Bottom * NoteLook.PxPerPt;
        if (above) top = Math.Max(top, LineRoom);
        if (below) bottom = Math.Max(bottom, LineRoom);
        double wide = Math.Max(1, (left + right) / Math.Max(1, sheet.Width - 120)), high = Math.Max(1, (top + bottom) / Math.Max(1, sheet.Height - 150));
        return new Thickness(left / wide, top / high, right / wide, bottom / high);
    }

    /// <summary>The names in a header or footer that stand for something else on each page.</summary>
    public static readonly (string Field, string Name)[] Fields = [("{page}", "Page number"), ("{pages}", "Number of pages"), ("{title}", "Title of the note"), ("{date}", "Today's date")];

    public static string Fill(string text, string title, int page, int pages, DateTime day) => text
        .Replace("{pages}", pages.ToString(CultureInfo.CurrentCulture), StringComparison.OrdinalIgnoreCase).Replace("{page}", page.ToString(CultureInfo.CurrentCulture), StringComparison.OrdinalIgnoreCase)
        .Replace("{date}", day.ToString("d", CultureInfo.CurrentCulture), StringComparison.OrdinalIgnoreCase).Replace("{title}", title, StringComparison.OrdinalIgnoreCase);

    /// <summary>The same with everything in range, for what was read from somewhere.</summary>
    public PageSetup Sound() => this with
    {
        Left = In(Left), Top = In(Top), Right = In(Right), Bottom = In(Bottom), Header = Line(Header), Footer = Line(Footer), Paper = Papers.Any(p => p.Name == Paper) ? Paper : "",
        HeaderAlign = Enum.IsDefined(HeaderAlign) ? HeaderAlign : ParaAlign.Left, FooterAlign = Enum.IsDefined(FooterAlign) ? FooterAlign : ParaAlign.Center,
    };

    private static double In(double margin) => double.IsFinite(margin) ? Math.Round(Math.Clamp(margin, LeastMargin, MostMargin), 2) : 54;
    private static string Line(string? text) => DocXml.Clean((text ?? "").ReplaceLineEndings(" ").Trim()) is var line && line.Length > 300 ? line[..300] : line;
}

/// <summary>Everything that can be set for all notes at once: how their text looks, and their pages.</summary>
public sealed record NoteFormat(string Font, double Size, bool Bold, bool Italic, string? Color, PageSetup Page)
{
    /// <summary>How the app comes.</summary>
    public static readonly NoteFormat Original = new(NoteLook.Default.Font, NoteLook.Default.Size, false, false, null, PageSetup.Original);

    [System.Text.Json.Serialization.JsonIgnore] public NoteLook Look => new(Font, Size, Bold, Italic, Color);

    public NoteFormat With(NoteLook look) => this with { Font = look.Font, Size = look.Size, Bold = look.Bold, Italic = look.Italic, Color = look.Color };

    public NoteFormat Sound() => new(string.IsNullOrWhiteSpace(Font) ? Original.Font : Font.Split(',')[0].Trim(), double.IsFinite(Size) ? Math.Clamp(Math.Round(Size, 1), 6, 72) : Original.Size, Bold, Italic,
        NoteColor.Parse(Color) is { } c ? NoteColor.Text(c) : null, (Page ?? PageSetup.Original).Sound());

    public string Style => (Bold, Italic) switch { (true, true) => "Bold italic", (true, _) => "Bold", (_, true) => "Italic", _ => "Regular" };

    /// <summary>Its parts with what they are set to, in words.</summary>
    public IEnumerable<(string Name, string Value)> Parts()
    {
        yield return ("Font", Font);
        yield return ("Font style", Style);
        yield return ("Font size", $"{Size.ToString(CultureInfo.CurrentCulture)} pt");
        yield return ("Font color", Color == null ? "Automatic" : NameOf(Color));
        yield return ("Page margins", MarginsInWords(Page));
        yield return ("Paper", Page.PaperName);
        yield return ("Header", LineInWords(Page.Header, Page.HeaderAlign));
        yield return ("Footer", LineInWords(Page.Footer, Page.FooterAlign));
    }

    /// <summary>What is different from another one: "Font: Segoe UI → Georgia".</summary>
    public IEnumerable<string> ChangesFrom(NoteFormat before) => before.Parts().Zip(Parts()).Where(p => p.First.Value != p.Second.Value).Select(p => $"{p.First.Name}: {p.First.Value} → {p.Second.Value}");

    /// <summary>The colors that have a name, set where they are offered.</summary>
    public static IReadOnlyList<(string Name, string? Color)> NamedColors { get; set; } = [];

    public static string NameOf(string color) => NamedColors.FirstOrDefault(c => string.Equals(c.Color, color, StringComparison.OrdinalIgnoreCase)).Name ?? color;

    private static string LineInWords(string text, ParaAlign align) => text.Length == 0 ? "None" : $"\"{text}\" ({align switch { ParaAlign.Center => "in the middle", ParaAlign.Right => "right", _ => "left" }})";

    public static double FromPoints(double points) => Math.Round(PageSetup.IsMetric ? points / 72 * 2.54 : points / 72, 2);
    public static double ToPoints(double length) => PageSetup.IsMetric ? length / 2.54 * 72 : length * 72;
    public static string Unit => PageSetup.IsMetric ? "cm" : "in";

    private static string MarginsInWords(PageSetup p)
    {
        static string N(double v) => FromPoints(v).ToString("0.##", CultureInfo.CurrentCulture);
        return p.Left == p.Right && p.Top == p.Bottom && p.Left == p.Top ? $"{N(p.Left)} {Unit} on all sides" : $"left {N(p.Left)}, right {N(p.Right)}, top {N(p.Top)}, bottom {N(p.Bottom)} {Unit}";
    }
}

/// <summary>What most of a note's text looks like, and making that text follow the settings for all notes.</summary>
public static class MainText
{
    private static IEnumerable<TextInline> Plain(NoteDoc doc) =>
        NoteDoc.Paras(doc.Blocks).Where(p => p.Kind is ParaKind.Text or ParaKind.Quote).SelectMany(p => p.Inlines).OfType<TextInline>();

    private static T Most<T>(IEnumerable<(T Value, int Length)> all, T usual) => all.GroupBy(a => a.Value).Select(g => (g.Key, Sum: g.Sum(a => a.Length))).OrderByDescending(g => g.Sum).Select(g => (g.Key, Is: true)).FirstOrDefault() is { Is: true } most ? most.Key : usual;

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>The look most of the text has; the note's usual one when it has no text.</summary>
    public static NoteLook LookOf(NoteDoc doc, NoteLook look)
    {
        // Spaces look like nothing, and code has a font of its own
        var runs = Plain(doc).Where(r => !r.Format.IsCode || TextFormat.IsCodeFont(look.Font)).Select(r => (r.Format, Length: r.Text.Count(c => !char.IsWhiteSpace(c)))).Where(r => r.Length > 0).ToList();
        if (runs.Count == 0) return look;
        return new NoteLook(
            Most(runs.Select(r => (r.Format.Font ?? look.Font, r.Length)), look.Font),
            Most(runs.Select(r => (r.Format.Size > 0 ? r.Format.Size : look.Size, r.Length)), look.Size),
            Most(runs.Select(r => (r.Format.Bold || look.Bold && !r.Format.NotBold, r.Length)), look.Bold),
            Most(runs.Select(r => (r.Format.Italic || look.Italic && !r.Format.NotItalic, r.Length)), look.Italic),
            Most(runs.Select(r => (r.Format.Color ?? look.Color, r.Length)), look.Color));
    }

    /// <summary>
    /// Takes off the text what makes it look like most of the note, so that it follows the settings for all notes. Words
    /// that were made different (a red one, a large one) keep what makes them so. True when anything was taken off.
    /// </summary>
    public static bool Follow(NoteDoc doc, NoteLook look)
    {
        var main = LookOf(doc, look);
        bool changed = doc.Page != null;
        doc.Page = null;
        foreach (var p in NoteDoc.Paras(doc.Blocks))
        {
            if (p.Kind is ParaKind.Code or ParaKind.Rule) continue;
            foreach (var r in p.Inlines.OfType<TextInline>())
            {
                var f = r.Format;
                if (f.IsCode && !TextFormat.IsCodeFont(main.Font)) { if (Same(f.Color, main.Color)) f = f with { Color = null }; }
                else
                {
                    if (Same(f.Font, main.Font)) f = f with { Font = null };
                    if (Same(f.Color, main.Color)) f = f with { Color = null };
                    if (!p.IsHeading)
                    {
                        if (Math.Abs(f.Size - main.Size) < 0.06) f = f with { Size = 0 };
                        if (main.Bold) f = f with { Bold = false }; else f = f with { NotBold = false };
                        if (main.Italic) f = f with { Italic = false }; else f = f with { NotItalic = false };
                    }
                    else if (main.Italic) f = f with { Italic = false };
                }
                if (f == r.Format) continue;
                r.Format = f;
                changed = true;
            }
        }
        return changed;
    }
}
