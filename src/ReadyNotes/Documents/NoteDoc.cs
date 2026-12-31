namespace ReadyNotes.Documents;

/// <summary>
/// A note's contents, apart from how a window shows them. Notes are kept in this form, and everything else (text files,
/// Markdown, web pages, the clipboard) is made from it or turned into it.
/// </summary>
public sealed class NoteDoc
{
    public List<NoteBlock> Blocks { get; } = [];
    /// <summary>The note's own pages; null when they are like those of the other notes.</summary>
    public PageSetup? Page { get; set; }
    /// <summary>The post-its on the note; the last one lies on top of the others.</summary>
    public List<Sticky> Stickies { get; } = [];
    /// <summary>The stickers stamped over the note's text, and pictures that were detached from their picture spaces; the last one lies on top of the others. Those in picture spaces are with those.</summary>
    public List<Stamp> Stamps { get; } = [];

    public NoteDoc() { }
    public NoteDoc(IEnumerable<NoteBlock> blocks) => Blocks.AddRange(blocks);

    public static NoteDoc FromText(string? text)
    {
        var doc = new NoteDoc();
        foreach (var line in (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')) doc.Blocks.Add(Para.Of(line));
        return doc;
    }

    /// <summary>The post-its that say something, from the top of the note to its end.</summary>
    public IEnumerable<Sticky> StickiesInOrder => Stickies.Where(s => !s.IsBlank).OrderBy(s => s.Paragraph).ThenBy(s => s.At).ThenBy(s => s.Below).ThenBy(s => s.X);

    /// <summary>The note with what its post-its say written below it, for where they can't stick: on paper, in files and in other programs.</summary>
    public NoteDoc WithStickiesBelow()
    {
        var stickies = StickiesInOrder.ToList();
        if (stickies.Count == 0) return this;
        var all = new NoteDoc(Blocks) { Page = Page };
        all.Stamps.AddRange(Stamps);
        if (PlainText.Write(this).Trim().Length > 0 || Images().Any() || Stamps.Count > 0 || SpaceArt.HasSpaces(Blocks)) all.Blocks.Add(new Para { Kind = ParaKind.Rule });
        var head = new Para();
        head.Add(stickies.Count == 1 ? "Post-it" : "Post-its", new TextFormat { Bold = true });
        all.Blocks.Add(head);
        foreach (var s in stickies)
        {
            if (s != stickies[0]) all.Blocks.Add(new Para()); // else two quotes would be one
            foreach (var line in s.Text.Trim().Split('\n')) all.Blocks.Add(Para.Of(line.TrimEnd(), ParaKind.Quote));
        }
        return all;
    }

    /// <summary>Every image in the note's text, without those in picture spaces.</summary>
    public IEnumerable<ImageInline> Images() => Paras(Blocks).SelectMany(p => p.Inlines).OfType<ImageInline>();

    public static IEnumerable<Para> Paras(IEnumerable<NoteBlock> blocks)
    {
        foreach (var block in blocks)
            switch (block)
            {
                case Para p: yield return p; break;
                case ListBlock l: foreach (var p in l.Items.SelectMany(Paras)) yield return p; break;
                case TableBlock t: foreach (var p in t.Rows.SelectMany(r => r).SelectMany(c => Paras(c.Blocks))) yield return p; break;
            }
    }

    /// <summary>Every table, also those in cells.</summary>
    public static IEnumerable<TableBlock> Tables(IEnumerable<NoteBlock> blocks)
    {
        foreach (var block in blocks)
        {
            if (block is ListBlock l) foreach (var inner in l.Items.SelectMany(Tables)) yield return inner;
            if (block is not TableBlock t) continue;
            yield return t;
            foreach (var inner in t.Rows.SelectMany(r => r).SelectMany(c => Tables(c.Blocks))) yield return inner;
        }
    }

    /// <summary>The cells of every table, also of those in cells.</summary>
    public static IEnumerable<TableCellBlock> Cells(IEnumerable<NoteBlock> blocks) => Tables(blocks).SelectMany(t => t.Rows).SelectMany(r => r);
}

public abstract class NoteBlock;

public enum ParaKind { Text, Heading1, Heading2, Heading3, Quote, Code, Rule }

public enum ParaAlign { Left, Center, Right, Justify }

/// <summary>Where in its cell a text is when the row is higher than the text.</summary>
public enum CellAlign { Top, Middle, Bottom }

public sealed class Para : NoteBlock
{
    public ParaKind Kind { get; set; }
    public ParaAlign Align { get; set; }
    /// <summary>How far it is moved in, in points.</summary>
    public double Indent { get; set; }
    /// <summary>The marks the user set beside its rows, as <see cref="LineMark"/> writes them.</summary>
    public string? Mark { get; set; }
    public List<NoteInline> Inlines { get; } = [];

    public bool IsHeading => Kind is ParaKind.Heading1 or ParaKind.Heading2 or ParaKind.Heading3;
    public bool IsEmpty => Inlines.Count == 0 && Kind != ParaKind.Rule;

    public static Para Of(string text, ParaKind kind = ParaKind.Text)
    {
        var p = new Para { Kind = kind };
        if (text.Length > 0) p.Add(text, new TextFormat { Bold = p.IsHeading });
        return p;
    }

    /// <summary>Adds text at the end; text that looks the same as what is there joins it.</summary>
    public void Add(string text, TextFormat format, string? link = null)
    {
        if (text.Length == 0) return;
        if (Inlines.Count > 0 && Inlines[^1] is TextInline last && last.Format == format && last.Link == link) last.Text += text;
        else Inlines.Add(new TextInline { Text = text, Format = format, Link = link });
    }
}

public sealed class ListBlock : NoteBlock
{
    public ListMarker Marker { get; set; }
    public int Start { get; set; } = 1;
    public List<List<NoteBlock>> Items { get; } = [];
    public bool IsNumbered => Marker is ListMarker.Decimal or ListMarker.LowerLatin or ListMarker.UpperLatin or ListMarker.LowerRoman or ListMarker.UpperRoman;
}

public enum ListMarker { Disc, Circle, Square, Decimal, LowerLatin, UpperLatin, LowerRoman, UpperRoman, None }

/// <summary>Which lines of a table are drawn. Rows and Columns are the lines across and the lines down, those at the edges too.</summary>
public enum TableLines { All, Outside, Rows, Columns, None }

/// <summary>How the lines of a table look: their width on the screen (1/96 inch), and their color as #RRGGBB, or null to follow the theme.</summary>
public sealed record TableLook(double Width = 1, string? Color = null, TableLines Lines = TableLines.All)
{
    public const double Thinnest = 0.25, Thickest = 12;
    public static readonly TableLook Usual = new();
}

public sealed class TableBlock : NoteBlock
{
    public List<List<TableCellBlock>> Rows { get; } = [];
    public TableLook Look { get; set; } = TableLook.Usual;

    /// <summary>How wide the columns are, compared with each other. Null when all are alike.</summary>
    public List<double>? Widths { get; set; }

    /// <summary>How much of the room across the table takes. 1 is all of it.</summary>
    public double Share { get; set; } = 1;
    public const double SmallestShare = 0.01;

    /// <summary>How high the rows are at least, on the screen (1/96 inch); 0 is as high as what is in them. Null when all are.</summary>
    public List<double>? Heights { get; set; }
    public const double HighestRow = 2000;

    public double HeightOf(int row) => Heights != null && row < Heights.Count ? Heights[row] : 0;

    /// <summary>The same table with other things in its cells.</summary>
    public TableBlock With(Func<List<NoteBlock>, IEnumerable<NoteBlock>> contents)
    {
        var made = new TableBlock { Look = Look, Widths = Widths, Share = Share, Heights = Heights };
        foreach (var row in Rows)
            made.Rows.Add([.. row.Select(c =>
            {
                var cell = new TableCellBlock { ColumnSpan = c.ColumnSpan, RowSpan = c.RowSpan, Fill = c.Fill, Align = c.Align };
                cell.Blocks.AddRange(contents(c.Blocks));
                return cell;
            })]);
        return made;
    }

    public static string WriteWidths(IEnumerable<double> widths) => string.Join(' ', widths.Select(w => Math.Round(w, 4).ToString(System.Globalization.CultureInfo.InvariantCulture)));

    /// <summary>The widths out of a text, or null when it isn't a list of them.</summary>
    public static List<double>? ReadWidths(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var widths = new List<double>();
        foreach (var part in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!double.TryParse(part, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var w) || !(w > 0 && w < 1e6)) return null;
            widths.Add(w);
        }
        return widths;
    }
}

public sealed class TableCellBlock
{
    public List<NoteBlock> Blocks { get; } = [];
    public int ColumnSpan { get; set; } = 1;
    public int RowSpan { get; set; } = 1;
    /// <summary>The color behind the cell as #AARRGGBB (see-through, so it suits every theme), or null.</summary>
    public string? Fill { get; set; }
    public CellAlign Align { get; set; }
}

/// <summary>How a piece of text looks. What is left out follows the note's own font, size and color.</summary>
public readonly record struct TextFormat
{
    public bool Bold { get; init; }
    public bool Italic { get; init; }
    /// <summary>Made ordinary in a note whose text is bold (or italic) of itself.</summary>
    public bool NotBold { get; init; }
    public bool NotItalic { get; init; }
    public bool Underline { get; init; }
    public bool Strike { get; init; }
    /// <summary>1 above the line, -1 below it.</summary>
    public int Script { get; init; }
    public string? Font { get; init; }
    /// <summary>In points; 0 for the usual size.</summary>
    public double Size { get; init; }
    /// <summary>#RRGGBB</summary>
    public string? Color { get; init; }
    /// <summary>#AARRGGBB or #RRGGBB</summary>
    public string? Highlight { get; init; }

    public bool IsCode => Font != null && IsCodeFont(Font);

    public const string CodeFont = "Consolas";

    public static bool IsCodeFont(string font) =>
        font.Contains("Consolas", StringComparison.OrdinalIgnoreCase) || font.Contains("Courier", StringComparison.OrdinalIgnoreCase)
        || font.Contains("Cascadia", StringComparison.OrdinalIgnoreCase) || font.Contains("Lucida Console", StringComparison.OrdinalIgnoreCase);
}

public abstract class NoteInline;

public sealed class TextInline : NoteInline
{
    public string Text { get; set; } = "";
    public TextFormat Format { get; set; }
    public string? Link { get; set; }
}

public sealed class BreakInline : NoteInline;

/// <summary>
/// One of a paragraph's marks. Each has a name of its own and stands at a place, counted in characters from the
/// paragraph's start. "3f2a 77b1@120" is one at the start and one 120 characters further on.
/// </summary>
public readonly record struct LineMark(string Name, int At)
{
    public static LineMark New(int at) => new(Guid.NewGuid().ToString("N")[..8], at);

    public static List<LineMark> Read(string? text)
    {
        var all = new List<LineMark>();
        foreach (var one in (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int cut = one.IndexOf('@');
            var name = cut < 0 ? one : one[..cut];
            int at = cut >= 0 && int.TryParse(one.AsSpan(cut + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n) ? n : 0;
            if (name.Length > 0 && all.All(m => m.Name != name)) all.Add(new LineMark(name, at));
        }
        return all;
    }

    /// <summary>Null when there are none.</summary>
    public static string? Write(IEnumerable<LineMark> marks) =>
        string.Join(' ', marks.OrderBy(m => m.At).Select(m => m.At <= 0 ? m.Name : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{m.Name}@{m.At}"))) is { Length: > 0 } text ? text : null;
}

public sealed class ImageInline : NoteInline
{
    /// <summary>The key of the picture in the store.</summary>
    public string Id { get; set; } = "";
    /// <summary>Shown this wide; 0 for its own size.</summary>
    public double Width { get; set; }
}

/// <summary>Where a note's pictures come from and go to.</summary>
public interface INoteImages
{
    byte[]? Get(string id);
    /// <summary>Keeps a picture and returns its key.</summary>
    string Add(byte[] data);
}
