using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using ReadyNotes.Core;
using ReadyNotes.Documents;

namespace ReadyNotes.Services;

/// <summary>Notes to files, for those who want them outside the app, and files to notes.</summary>
public static class Exporter
{
    public static readonly (string Extension, string Name)[] Formats =
        [(".txt", "Plain text"), (".md", "Markdown"), (".rtf", "Rich text (opens in Word)"), (".html", "Web page"), (".docx", "Word document"), (".pdf", "PDF")];

    public static string Filter => string.Join("|", Formats.Select(f => $"{f.Name} (*{f.Extension})|*{f.Extension}")) + "|Any other text file (*.*)|*.*";
    public const string OpenFilter = "Text files (*.txt;*.md;*.rtf;*.html;*.bat;*.cmd;*.ps1;*.log;...)|*.txt;*.md;*.markdown;*.rtf;*.html;*.htm;*.bat;*.cmd;*.ps1;*.log;*.csv;*.json;*.xml;*.ini;*.cfg;*.yml;*.yaml;*.py;*.js;*.cs;*.sh;*.sql|All files (*.*)|*.*";

    /// <summary>The place in <see cref="Filter"/> to start with: a note named like a file ("setup.bat") keeps its ending.</summary>
    public static int FilterFor(string name) => EndingOf(name) is { } ending ? Array.FindIndex(Formats, f => f.Extension == ending) is >= 0 and var at ? at + 1 : Formats.Length + 1 : 1;

    private static readonly HashSet<string> Endings = [".txt", ".md", ".rtf", ".html", ".bat", ".cmd", ".ps1", ".log", ".csv", ".json", ".xml", ".ini", ".cfg", ".yml", ".yaml", ".py", ".js", ".cs", ".sh", ".sql"];
    private static string? EndingOf(string name) => Path.GetExtension(name).ToLowerInvariant() is var e && Endings.Contains(e) ? e : null;

    /// <summary>What a note made from a file is called: "Shopping" for Shopping.txt, but "setup.bat" for setup.bat.</summary>
    public static string TitleOf(string path) => Path.GetExtension(path).ToLowerInvariant() is ".txt" or ".md" or ".markdown" or ".rtf" or ".html" or ".htm" ? Path.GetFileNameWithoutExtension(path) : Path.GetFileName(path);

    /// <summary>Whether a file has room for what is on the post-its. In a batch file or another program it would do harm.</summary>
    public static bool TakesStickies(string path) => Path.GetExtension(path).ToLowerInvariant() is ".txt" or ".md" or ".markdown" or ".html" or ".htm" or ".rtf" or ".docx" or ".pdf";

    /// <summary>Whether stickers can lie over the text in a file. A PDF is made from the pages, which have them.</summary>
    public static bool TakesStickers(string path) => Path.GetExtension(path).ToLowerInvariant() is ".html" or ".htm" or ".docx" or ".pdf";

    /// <param name="page">The paper, margins, header and footer: for Word and PDF.</param>
    public static void Save(NoteDoc doc, string title, string path, NoteLook look, INoteImages images, PageSetup? page = null)
    {
        if (TakesStickies(path)) doc = doc.WithStickiesBelow();
        doc = TakesStickers(path) ? Stamp.IntoText(doc) : TakesStickies(path) ? Stamp.PicturesIntoSpaces(doc) : doc;
        // Picture spaces become ordinary pictures. A PDF is made from the pages, where they already are.
        var sheet = page ?? PageSetup.Original;
        if (Path.GetExtension(path).ToLowerInvariant() is var kind && kind is ".md" or ".markdown" or ".html" or ".htm" or ".rtf" or ".docx")
            (doc, images) = SpaceArt.Flatten(doc, images, kind == ".docx" ? Math.Max(48, sheet.Sheet.Width - (sheet.Left + sheet.Right) * NoteLook.PxPerPt) : null, look.Font);
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".md" or ".markdown":
                // Pictures go in a folder beside the file
                var folder = Path.GetFileNameWithoutExtension(path) + " pictures";
                foreach (var id in doc.Images().Select(i => i.Id).Distinct())
                    if (images.Get(id) is { } data)
                    {
                        Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(path)!, folder));
                        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(path)!, folder, id + ".png"), data);
                    }
                Write(path, MarkdownWriter.Write(doc, id => $"{Uri.EscapeDataString(folder)}/{id}.png", "\r\n") + "\r\n");
                break;
            case ".html" or ".htm": Write(path, HtmlWriter.Page(doc, title, look, images)); break;
            case ".rtf": Replace(path, Rtf(doc, look, images)); break;
            case ".docx": Replace(path, WordWriter.Write(doc, title, look, images, page ?? PageSetup.Original)); break;
            case ".pdf": Replace(path, PdfWriter.Write(doc, title, look, images, page ?? PageSetup.Original)); break;
            default: Write(path, PlainText.Write(doc, "\r\n")); break;
        }
    }

    public static byte[] Rtf(NoteDoc doc, NoteLook look, INoteImages images)
    {
        var flow = new DocBuilder(images, look, forPrint: true).Build(doc);
        foreach (var table in flow.Blocks.OfType<System.Windows.Documents.Table>()) NoteStyles.DressEachCell(table);
        using var data = new MemoryStream();
        new TextRange(flow.ContentStart, flow.ContentEnd).Save(data, DataFormats.Rtf);
        return RtfRows(data.ToArray(), flow);
    }

    // Windows writes for every cell that its text is at the top, and nothing of how high a row is. This puts in both, row by row; a cell that
    // reaches over several rows is written in each of them, and each row before and after its words. With tables in cells the rows can't be told apart, and all stays as it is.
    private static byte[] RtfRows(byte[] rich, FlowDocument flow)
    {
        var rows = flow.Blocks.OfType<Table>().SelectMany(t =>
        {
            var places = TablePlaces.Of(t.RowGroups.SelectMany(g => g.Rows).Select(r => (IEnumerable<TableCell>)r.Cells).ToList(), c => (c.RowSpan, c.ColumnSpan));
            return Enumerable.Range(0, places.Select(p => p.Below).DefaultIfEmpty().Max()).Select(r => places.Where(p => p.InRow(r)).OrderBy(p => p.Column).Select(p => NoteStyles.GetCellAlign(p.Cell)).ToList());
        }).ToList();
        var heights = flow.Blocks.OfType<Table>().SelectMany(t => t.RowGroups).SelectMany(g => g.Rows).Select(NoteStyles.GetRowHeight).ToList();
        if (rows.All(r => r.All(a => a == CellAlign.Top)) && heights.All(h => h <= 0)) return rich;
        var parts = Regex.Split(Encoding.Latin1.GetString(rich), @"(?<!\\)(?=\\trowd)");
        const string top = @"(?<!\\)\\clvertalt";
        if (parts.Length - 1 != 2 * rows.Count || parts.Skip(1).Where((p, i) => Regex.Count(p, top) != rows[i / 2].Count).Any()) return rich;
        for (int i = 1; i < parts.Length; i++)
        {
            var row = rows[(i - 1) / 2];
            int c = 0;
            parts[i] = Regex.Replace(parts[i], top, _ => row[c++] switch { CellAlign.Middle => @"\clvertalc", CellAlign.Bottom => @"\clvertalb", _ => @"\clvertalt" });
            if (heights.Count == rows.Count && heights[(i - 1) / 2] is > 0 and var high) parts[i] = parts[i].Insert(@"\trowd".Length, $@"\trrh{Math.Round(high * 15)}");
        }
        return Encoding.Latin1.GetBytes(string.Concat(parts));
    }

    // Without a mark at the start, which a batch file would take for a command. Windows PowerShell needs one for letters like é.
    private static void Write(string path, string text) =>
        Replace(path, Path.GetExtension(path).Equals(".ps1", StringComparison.OrdinalIgnoreCase) ? [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text)] : Encoding.UTF8.GetBytes(text));

    // The old file stays until the new one is whole
    private static void Replace(string path, byte[] data)
    {
        var part = path + ".part";
        try
        {
            File.WriteAllBytes(part, data);
            File.Move(part, path, overwrite: true);
        }
        finally { if (File.Exists(part)) File.Delete(part); }
    }

    /// <summary>Reads a file as a note.</summary>
    public static NoteDoc Open(string path, NoteLook look, INoteImages images)
    {
        var data = File.ReadAllBytes(path);
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".rtf": return FromRtf(data, look, images);
            case ".html" or ".htm": return HtmlParser.Parse(Decode(data), images);
            case ".md" or ".markdown": return MarkdownParser.Parse(Decode(data));
            default:
                if (data.AsSpan(0, Math.Min(data.Length, 8000)).Contains((byte)0) && !HasUtf16Mark(data)) throw new InvalidDataException("This file isn't text.");
                // Batch files are written in the code page of the command prompt
                return NoteDoc.FromText(Decode(data, Path.GetExtension(path).ToLowerInvariant() is ".bat" or ".cmd"));
        }
    }

    public static NoteDoc FromRtf(byte[] data, NoteLook look, INoteImages images)
    {
        var flow = new FlowDocument();
        using var stream = new MemoryStream(data);
        new TextRange(flow.ContentStart, flow.ContentEnd).Load(stream, DataFormats.Rtf);
        return DocReader.ReadForeign(flow, look, images);
    }

    private static bool HasUtf16Mark(byte[] data) => data is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..];

    /// <summary>Text as the file's mark says, otherwise UTF-8, otherwise as Windows programs of old wrote it.</summary>
    public static string Decode(byte[] data, bool batch = false)
    {
        if (data is [0xEF, 0xBB, 0xBF, ..]) return Encoding.UTF8.GetString(data, 3, data.Length - 3);
        if (data is [0xFF, 0xFE, ..]) return Encoding.Unicode.GetString(data, 2, data.Length - 2);
        if (data is [0xFE, 0xFF, ..]) return Encoding.BigEndianUnicode.GetString(data, 2, data.Length - 2);
        try { return new UTF8Encoding(false, true).GetString(data); }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var here = System.Globalization.CultureInfo.CurrentCulture.TextInfo;
            return Encoding.GetEncoding((batch ? here.OEMCodePage : here.ANSICodePage) is > 1 and var page ? page : batch ? 437 : 1252).GetString(data);
        }
    }

    // ---- File names -------------------------------------------------------------------------------------------------

    /// <summary>A note's title as a file name.</summary>
    public static string FileName(string title)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var name = new string(title.Select(c => invalid.Contains(c) || char.IsControl(c) ? '-' : c).ToArray()).Trim(' ', '.', '-');
        if (name.Length > 80) name = name[..(char.IsHighSurrogate(name[79]) ? 79 : 80)].Trim(' ', '.');
        if (name.Length == 0) name = "Note";
        var stem = name.Split('.')[0].TrimEnd();
        return stem.ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL" || System.Text.RegularExpressions.Regex.IsMatch(stem, "^(COM|LPT)[0-9]$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ? "_" + name : name;
    }

    /// <summary>The name, or with a number behind it when it is taken.</summary>
    public static string Unique(string name, Func<string, bool> take)
    {
        if (take(name)) return name;
        for (int n = 2; ; n++) if (take($"{name} ({n})")) return $"{name} ({n})";
    }
}
