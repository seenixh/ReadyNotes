using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using ReadyNotes.Core;

namespace ReadyNotes.Documents;

/// <summary>
/// A note as a Word document (.docx): a zip file with the text, its styles, its lists and its pictures as XML. Headings,
/// lists, tables and links are real ones, so the text can be worked on there.
/// </summary>
public sealed class WordWriter
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main", R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships",
        Wp = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing", A = "http://schemas.openxmlformats.org/drawingml/2006/main", Pic = "http://schemas.openxmlformats.org/drawingml/2006/picture",
        Rel = "http://schemas.openxmlformats.org/package/2006/relationships", Types = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string Relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/", Kinds = "application/vnd.openxmlformats-officedocument.wordprocessingml.";
    private const int TwipsPerPoint = 20, EmuPerPx = 9525;

    private readonly NoteLook _look;
    private readonly INoteImages _images;
    private readonly PageSetup _page;
    private readonly string _title;
    private readonly List<XElement> _relations = [];
    private readonly Dictionary<string, (string Relation, double Width, double Height)?> _pictures = [];
    private readonly Dictionary<string, string> _links = [];
    private readonly List<(string Name, byte[] Data)> _media = [];
    private readonly Dictionary<(ListMarker, int), int> _markers = [];
    private readonly List<(int Marker, int Level, int Start)> _lists = [];
    private readonly double _width; // of the text, in points
    private int _drawings;

    private WordWriter(NoteLook look, INoteImages images, PageSetup page, string title)
    {
        (_look, _images, _page, _title) = (look, images, page, title);
        _width = Math.Max(36, page.Sheet.Width / NoteLook.PxPerPt - page.Left - page.Right);
    }

    public static byte[] Write(NoteDoc doc, string title, NoteLook look, INoteImages images, PageSetup page) => new WordWriter(look, images, page, title).Make(doc);

    private static XElement E(string name, params object?[] contents) => new(W + name, contents);
    private static XAttribute V(object value) => new(W + "val", Convert.ToString(value, CultureInfo.InvariantCulture)!);
    private static XAttribute At(string name, object value) => new(W + name, Convert.ToString(value, CultureInfo.InvariantCulture)!);
    private static int Twips(double points) => (int)Math.Round(points * TwipsPerPoint);

    private byte[] Make(NoteDoc doc)
    {
        var body = E("body", Blocks(doc.Blocks, 0, _width));
        if (body.Elements().LastOrDefault()?.Name != W + "p") body.Add(E("p"));
        var section = E("sectPr");
        var files = new List<(string Name, XElement Contents)>();
        void Strip(string kind, string text, ParaAlign align)
        {
            if (text.Length == 0) return;
            section.Add(E(kind + "Reference", At("type", "default"), new XAttribute(R + "id", Relate(kind, kind + "1.xml"))));
            files.Add(($"word/{kind}1.xml", E(kind == "header" ? "hdr" : "ftr", new XAttribute(XNamespace.Xmlns + "w", W), E("p", E("pPr", E("pStyle", V("Strip")), Aligned(align)), Fields(text)))));
        }
        Strip("header", _page.Header, _page.HeaderAlign);
        Strip("footer", _page.Footer, _page.FooterAlign);
        var sheet = PageSetup.Papers.First(p => p.Name == _page.PaperName);
        section.Add(E("pgSz", At("w", Twips(sheet.Width)), At("h", Twips(sheet.Height))),
            E("pgMar", At("top", Twips(_page.Top)), At("right", Twips(_page.Right)), At("bottom", Twips(_page.Bottom)), At("left", Twips(_page.Left)), At("header", Twips(Math.Max(12, _page.Top / 2 - 6))), At("footer", Twips(Math.Max(12, _page.Bottom / 2 - 6))), At("gutter", 0)));
        body.Add(section);
        files.Add(("word/document.xml", E("document", new XAttribute(XNamespace.Xmlns + "w", W), new XAttribute(XNamespace.Xmlns + "r", R), new XAttribute(XNamespace.Xmlns + "wp", Wp), new XAttribute(XNamespace.Xmlns + "a", A), new XAttribute(XNamespace.Xmlns + "pic", Pic), body)));
        files.Add(("word/styles.xml", Styles()));
        Relate("styles", "styles.xml");
        files.Add(("word/settings.xml", E("settings", new XAttribute(XNamespace.Xmlns + "w", W), E("compat", E("compatSetting", At("name", "compatibilityMode"), At("uri", "http://schemas.microsoft.com/office/word"), V(15))))));
        Relate("settings", "settings.xml");
        if (_lists.Count > 0) { files.Add(("word/numbering.xml", Numbering())); Relate("numbering", "numbering.xml"); }
        files.Add(("word/_rels/document.xml.rels", new XElement(Rel + "Relationships", _relations)));
        files.Add(("_rels/.rels", new XElement(Rel + "Relationships", Relation("rId1", "officeDocument", "word/document.xml"),
            new XElement(Rel + "Relationship", new XAttribute("Id", "rId2"), new XAttribute("Type", "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties"), new XAttribute("Target", "docProps/core.xml")))));
        XNamespace core = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties", dc = "http://purl.org/dc/elements/1.1/";
        files.Add(("docProps/core.xml", new XElement(core + "coreProperties", new XAttribute(XNamespace.Xmlns + "dc", dc), new XElement(dc + "title", DocXml.Clean(_title)))));

        var types = new XElement(Types + "Types");
        void Ending(string ending, string type) => types.Add(new XElement(Types + "Default", new XAttribute("Extension", ending), new XAttribute("ContentType", type)));
        Ending("rels", "application/vnd.openxmlformats-package.relationships+xml");
        Ending("xml", "application/xml");
        foreach (var (ending, type) in new[] { ("png", "image/png"), ("jpeg", "image/jpeg"), ("gif", "image/gif") }) if (_media.Any(m => m.Name.EndsWith(ending, StringComparison.Ordinal))) Ending(ending, type);
        void Part(string name, string type) { if (files.Any(f => f.Name == name)) types.Add(new XElement(Types + "Override", new XAttribute("PartName", "/" + name), new XAttribute("ContentType", type))); }
        Part("word/document.xml", Kinds + "document.main+xml");
        foreach (var kind in new[] { "styles", "settings", "numbering" }) Part($"word/{kind}.xml", $"{Kinds}{kind}+xml");
        foreach (var kind in new[] { "header", "footer" }) Part($"word/{kind}1.xml", $"{Kinds}{kind}+xml");
        Part("docProps/core.xml", "application/vnd.openxmlformats-package.core-properties+xml");
        files.Insert(0, ("[Content_Types].xml", types));

        using var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, contents) in files)
            {
                using var part = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
                using var text = new StreamWriter(part, new UTF8Encoding(false));
                text.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
                text.Write(contents.ToString(SaveOptions.DisableFormatting));
            }
            foreach (var (name, data) in _media)
            {
                using var part = zip.CreateEntry("word/media/" + name, CompressionLevel.NoCompression).Open();
                part.Write(data);
            }
        }
        return file.ToArray();
    }

    private static XElement Relation(string id, string type, string target, bool outside = false) =>
        new(Rel + "Relationship", new XAttribute("Id", id), new XAttribute("Type", Relations + type), new XAttribute("Target", target), outside ? new XAttribute("TargetMode", "External") : null);

    private string Relate(string type, string target, bool outside = false)
    {
        var id = $"rId{_relations.Count + 1}";
        _relations.Add(Relation(id, type, target, outside));
        return id;
    }

    // ---- Paragraphs ---------------------------------------------------------------------------------------------------

    /// <param name="left">How far everything is moved in, in points.</param>
    /// <param name="width">How much room there is, in points.</param>
    private List<XElement> Blocks(List<NoteBlock> blocks, int level, double width, double left = 0)
    {
        var made = new List<XElement>();
        foreach (var block in blocks)
            switch (block)
            {
                case Para p: made.Add(Paragraph(p, left, width)); break;
                case ListBlock l: made.AddRange(List(l, level, width, left)); break;
                case TableBlock t when t.Rows.Any(r => r.Count > 0):
                    if (made.Count > 0 && made[^1].Name == W + "tbl") made.Add(Small()); // or Word would make one table of the two
                    made.Add(Table(t, width - left, left));
                    break;
            }
        return made;
    }

    private static XElement Small() => E("p", E("pPr", E("spacing", At("before", 0), At("after", 0), At("line", 120), At("lineRule", "exact"))));

    private static XElement? Aligned(ParaAlign align) => align == ParaAlign.Left ? null : E("jc", V(align switch { ParaAlign.Center => "center", ParaAlign.Right => "right", _ => "both" }));

    private XElement Paragraph(Para p, double left, double width, XElement? number = null, double hanging = 0)
    {
        var style = p.Kind switch { ParaKind.Heading1 => "Heading1", ParaKind.Heading2 => "Heading2", ParaKind.Heading3 => "Heading3", ParaKind.Quote => "Quote", ParaKind.Code => "Code", ParaKind.Rule => "Divider", _ => number != null || left > 0 ? "ListParagraph" : null };
        // Quotes and code are moved in by their style; in a list or a cell that comes on top
        double own = p.Kind switch { ParaKind.Quote => 14, ParaKind.Code => 9, _ => 0 }, indent = left + p.Indent;
        var properties = E("pPr", style == null ? null : E("pStyle", V(style)), number,
            indent > 0 || number != null ? E("ind", At("left", Twips(indent + own)), hanging > 0 ? At("hanging", Twips(hanging)) : null) : null, Aligned(p.Align));
        return E("p", properties.HasElements ? properties : null, Inlines(p, Math.Max(20, width - indent)));
    }

    private List<object> Inlines(Para p, double width)
    {
        var made = new List<object>();
        XElement? link = null;
        string? target = null;
        foreach (var inline in p.Inlines)
        {
            XElement? one = null;
            string? to = null;
            switch (inline)
            {
                case TextInline { Text.Length: > 0 } t:
                    to = t.Link != null && NoteLink.IdOf(t.Link) == null && DocBuilder.LinkUri(t.Link) != null ? t.Link : null;
                    one = E("r", Format(t.Format, p.Kind, to != null), Text(t.Text));
                    break;
                case BreakInline: one = E("r", E("br")); break;
                case ImageInline m: one = Picture(m, width); break;
                case StampInline s: made.Add(Sticker(s.Stamp)); continue; // beside a link, not in it
            }
            if (one == null) continue;
            if (to == null) { (link, target) = (null, null); made.Add(one); continue; }
            if (link == null || target != to)
            {
                if (!_links.TryGetValue(to, out var id)) _links[to] = id = Relate("hyperlink", DocBuilder.LinkUri(to)!.AbsoluteUri, outside: true);
                (link, target) = (E("hyperlink", new XAttribute(R + "id", id)), to);
                made.Add(link);
            }
            link.Add(one);
        }
        return made;
    }

    private static IEnumerable<XElement> Text(string text)
    {
        var parts = DocXml.Clean(text).Split('\t');
        for (int i = 0; i < parts.Length; i++)
        {
            if (i > 0) yield return E("tab");
            if (parts[i].Length > 0) yield return E("t", new XAttribute(XNamespace.Xml + "space", "preserve"), parts[i]);
        }
    }

    // In the order the format asks for
    private XElement? Format(TextFormat f, ParaKind kind, bool link)
    {
        bool heading = kind is ParaKind.Heading1 or ParaKind.Heading2 or ParaKind.Heading3;
        var r = E("rPr");
        if (link) r.Add(E("rStyle", V("Hyperlink")));
        if (f.Font != null) r.Add(Font(f.Font));
        if (f.Bold && !heading) r.Add(E("b")); else if (!f.Bold && heading || f.NotBold) r.Add(E("b", V(0)));
        if (f.Italic) r.Add(E("i")); else if (f.NotItalic) r.Add(E("i", V(0)));
        if (f.Strike) r.Add(E("strike"));
        if (NoteColor.OnPaper(f.Color) is { } ink) r.Add(E("color", V(ink[1..])));
        if (f.Size > 0) r.Add(Size(f.Size));
        if (f.Underline) r.Add(E("u", V("single")));
        if (NoteColor.OnPaper(f.Highlight) is { } back) r.Add(Shade(back));
        if (f.Script != 0) r.Add(E("vertAlign", V(f.Script > 0 ? "superscript" : "subscript")));
        return r.HasElements ? r : null;
    }

    private static XElement Font(string name) => E("rFonts", At("ascii", name), At("hAnsi", name), At("cs", name));
    private static object[] Size(double points) => [E("sz", V((int)Math.Round(points * 2))), E("szCs", V((int)Math.Round(points * 2)))];
    private static XElement Shade(string color) => E("shd", V("clear"), At("color", "auto"), At("fill", color[1..]));

    // ---- Lists --------------------------------------------------------------------------------------------------------

    private List<XElement> List(ListBlock list, int level, double width, double left)
    {
        var made = new List<XElement>();
        double hanging = Math.Round(_look.Size * 1.8), inside = left + hanging;
        int number = 0;
        if (list.Marker != ListMarker.None)
        {
            level = Math.Min(level, 8);
            if (!_markers.TryGetValue((list.Marker, level), out int marker)) _markers[(list.Marker, level)] = marker = _markers.Count;
            _lists.Add((marker, level, Math.Max(1, list.Start)));
            number = _lists.Count;
        }
        foreach (var item in list.Items)
        {
            XElement? mark = number == 0 ? null : E("numPr", E("ilvl", V(level)), E("numId", V(number)));
            var rest = item;
            if (mark != null)
            {
                var first = item.FirstOrDefault() as Para;
                made.Add(Paragraph(first ?? new Para(), inside, width, mark, hanging));
                if (first != null) rest = item.Skip(1).ToList();
            }
            made.AddRange(Blocks(rest, level + 1, width, inside));
        }
        return made;
    }

    private XElement Numbering()
    {
        var all = E("numbering", new XAttribute(XNamespace.Xmlns + "w", W));
        foreach (var ((marker, level), id) in _markers.OrderBy(m => m.Value))
        {
            var (format, text, font) = marker switch
            {
                ListMarker.Circle => ("bullet", "o", "Courier New"), ListMarker.Square => ("bullet", "\u25AA", "Segoe UI Symbol"), ListMarker.Disc => ("bullet", "\u2022", null),
                ListMarker.LowerLatin => ("lowerLetter", null, null), ListMarker.UpperLatin => ("upperLetter", null, null), ListMarker.LowerRoman => ("lowerRoman", null, null), ListMarker.UpperRoman => ("upperRoman", null, null),
                _ => ("decimal", (string?)null, (string?)null),
            };
            all.Add(E("abstractNum", At("abstractNumId", id), E("multiLevelType", V("hybridMultilevel")), Enumerable.Range(0, 9).Select(l =>
                E("lvl", At("ilvl", l), E("start", V(1)), E("numFmt", V(format)), E("lvlText", V(text ?? $"%{l + 1}.")), E("lvlJc", V("left")), font == null ? null : E("rPr", Font(font))))));
        }
        for (int i = 0; i < _lists.Count; i++)
            all.Add(E("num", At("numId", i + 1), E("abstractNumId", V(_lists[i].Marker)), E("lvlOverride", At("ilvl", _lists[i].Level), E("startOverride", V(_lists[i].Start)))));
        return all;
    }

    // ---- Tables -------------------------------------------------------------------------------------------------------

    private XElement Table(TableBlock table, double width, double left)
    {
        var places = TablePlaces.Of(table);
        int columns = Math.Max(1, places.Max(p => p.Right));
        var parts = table.Widths?.Count == columns ? table.Widths : Enumerable.Repeat(1.0, columns).ToList();
        var widths = parts.Select(p => Math.Max(1, Twips(width * table.Share * p / parts.Sum()))).ToList();
        var look = table.Look;
        XElement Line(string side, bool on) => on ? E(side, V("single"), At("sz", Math.Clamp((int)Math.Round(look.Width * 6), 2, 96)), At("space", 0), At("color", (NoteColor.OnPaper(look.Color) ?? "#999999")[1..])) : E(side, V("nil"));
        bool around = look.Lines is TableLines.All or TableLines.Outside, across = look.Lines is TableLines.All or TableLines.Rows, down = look.Lines is TableLines.All or TableLines.Columns;
        var made = E("tbl",
            E("tblPr", E("tblW", At("w", widths.Sum()), At("type", "dxa")), left > 0 ? E("tblInd", At("w", Twips(left)), At("type", "dxa")) : null,
                E("tblBorders", Line("top", around || across), Line("left", around || down), Line("bottom", around || across), Line("right", around || down), Line("insideH", across), Line("insideV", down)),
                E("tblLayout", At("type", "fixed")),
                E("tblCellMar", E("top", At("w", 60), At("type", "dxa")), E("left", At("w", 105), At("type", "dxa")), E("bottom", At("w", 45), At("type", "dxa")), E("right", At("w", 105), At("type", "dxa")))),
            E("tblGrid", widths.Select(w => E("gridCol", At("w", w)))));
        for (int r = 0; r < table.Rows.Count; r++)
        {
            if (places.All(p => p.Row != r)) continue; // nothing starts here, so there is no such row
            var row = E("tr", table.HeightOf(r) is > 0 and var high ? E("trPr", E("trHeight", At("val", Twips(high / NoteLook.PxPerPt)), At("hRule", "atLeast"))) : null);
            for (int c = 0; c < columns;)
            {
                var place = places.FirstOrDefault(p => p.InRow(r) && p.InColumn(c));
                int span = place == null ? 1 : place.Right - c, room = widths.Skip(c).Take(span).Sum();
                bool goesOn = place != null && place.Row < r;
                var cell = E("tc", E("tcPr", E("tcW", At("w", room), At("type", "dxa")), span > 1 ? E("gridSpan", V(span)) : null,
                    place is { Rows: > 1 } ? goesOn ? E("vMerge") : E("vMerge", V("restart")) : null, NoteColor.OnPaper(place?.Cell.Fill) is { } fill ? Shade(fill) : null,
                    place?.Cell.Align switch { CellAlign.Middle => E("vAlign", V("center")), CellAlign.Bottom => E("vAlign", V("bottom")), _ => null }));
                if (place != null && !goesOn) cell.Add(Blocks(place.Cell.Blocks, 0, Math.Max(10, room / (double)TwipsPerPoint - 11)));
                if (cell.Elements().Last().Name != W + "p") cell.Add(E("p"));
                row.Add(cell);
                c += span;
            }
            made.Add(row);
        }
        return made;
    }

    // ---- Pictures -----------------------------------------------------------------------------------------------------

    private XElement? Picture(ImageInline m, double width)
    {
        if (!_pictures.TryGetValue(m.Id, out var known)) _pictures[m.Id] = known = Keep(m.Id);
        if (known is not { } picture) return E("r", E("rPr", E("i")), E("t", "[picture missing]"));
        double wide = Math.Min(m.Width > 0 ? m.Width : Math.Min(picture.Width, 640), width * NoteLook.PxPerPt), high = wide * picture.Height / picture.Width;
        long cx = Math.Max(1, (long)(wide * EmuPerPx)), cy = Math.Max(1, (long)(high * EmuPerPx));
        int number = ++_drawings;
        return E("r", E("drawing", new XElement(Wp + "inline", new XAttribute("distT", 0), new XAttribute("distB", 0), new XAttribute("distL", 0), new XAttribute("distR", 0),
            new XElement(Wp + "extent", new XAttribute("cx", cx), new XAttribute("cy", cy)), new XElement(Wp + "docPr", new XAttribute("id", number), new XAttribute("name", $"Picture {number}")),
            Graphic(number, picture.Relation, cx, cy))));
    }

    private static XElement Graphic(int number, string relation, long cx, long cy) =>
        new(A + "graphic", new XElement(A + "graphicData", new XAttribute("uri", Pic.NamespaceName),
            new XElement(Pic + "pic",
                new XElement(Pic + "nvPicPr", new XElement(Pic + "cNvPr", new XAttribute("id", number), new XAttribute("name", $"Picture {number}")), new XElement(Pic + "cNvPicPr")),
                new XElement(Pic + "blipFill", new XElement(A + "blip", new XAttribute(R + "embed", relation)), new XElement(A + "stretch", new XElement(A + "fillRect"))),
                new XElement(Pic + "spPr", new XElement(A + "xfrm", new XElement(A + "off", new XAttribute("x", 0), new XAttribute("y", 0)), new XElement(A + "ext", new XAttribute("cx", cx), new XAttribute("cy", cy))),
                    new XElement(A + "prstGeom", new XAttribute("prst", "rect"), new XElement(A + "avLst"))))));

    // A picture that lies over the text: beside its word, or as far from the left edge of the text as in the note
    private XElement Sticker(Stamp s)
    {
        var (picture, box) = s.Flat(images: _images, font: _look.Font);
        var name = $"image{_media.Count + 1}.png";
        _media.Add((name, DocReader.Png(picture)));
        long cx = Math.Max(1, (long)(box.Width * EmuPerPx)), cy = Math.Max(1, (long)(box.Height * EmuPerPx));
        int number = ++_drawings;
        XElement At(string way, string from, double by) => new(Wp + way, new XAttribute("relativeFrom", from), new XElement(Wp + "posOffset", (long)(by * EmuPerPx)));
        return E("r", E("drawing", new XElement(Wp + "anchor", new XAttribute("distT", 0), new XAttribute("distB", 0), new XAttribute("distL", 0), new XAttribute("distR", 0), new XAttribute("simplePos", 0), new XAttribute("relativeHeight", 251658240L + number),
            new XAttribute("behindDoc", 0), new XAttribute("locked", 0), new XAttribute("layoutInCell", 1), new XAttribute("allowOverlap", 1),
            new XElement(Wp + "simplePos", new XAttribute("x", 0), new XAttribute("y", 0)), At("positionH", s.ByWord ? "character" : "column", s.X + box.X), At("positionV", "line", s.Below + box.Y),
            new XElement(Wp + "extent", new XAttribute("cx", cx), new XAttribute("cy", cy)), new XElement(Wp + "wrapNone"),
            new XElement(Wp + "docPr", new XAttribute("id", number), new XAttribute("name", $"{(s.IsPicture ? "Picture" : "Sticker")} {number}"), new XAttribute("descr", s.IsPicture ? "Picture" : Stickers.Of(s.Name)?.Says ?? "Sticker")), Graphic(number, Relate("image", "media/" + name), cx, cy))));
    }

    private (string, double, double)? Keep(string id)
    {
        try
        {
            if (_images.Get(id) is not { } data) return null;
            var frame = BitmapFrame.Create(new MemoryStream(data), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            var ending = HtmlWriter.ImageType(data) switch { "image/jpeg" => "jpeg", "image/gif" => "gif", "image/png" => "png", _ => null };
            if (ending == null) (ending, data) = ("png", DocReader.Png(frame)); // what Word doesn't know
            var name = $"image{_media.Count + 1}.{ending}";
            _media.Add((name, data));
            return (Relate("image", "media/" + name), Math.Max(1, frame.Width), Math.Max(1, frame.Height));
        }
        catch (Exception e) when (e is NotSupportedException or IOException or FileFormatException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Log.Warn("A picture couldn't be put in the document", e);
            return null;
        }
    }

    // ---- Styles and strips ----------------------------------------------------------------------------------------------

    private XElement Styles()
    {
        XElement Style(string id, string name, object[]? paragraph, object[]? run, string type = "paragraph", string? next = null, bool usual = false) =>
            E("style", At("type", type), usual ? At("default", 1) : null, At("styleId", id), E("name", V(name)), usual ? null : E("basedOn", V(type == "paragraph" ? "Normal" : "DefaultParagraphFont")),
                next == null ? null : E("next", V(next)), E("qFormat"), paragraph == null ? null : E("pPr", paragraph), run == null ? null : E("rPr", run));
        static XElement Border(string side, int size, string color, int space) => E(side, V("single"), At("sz", size), At("space", space), At("color", color));
        static XElement Spacing(double before, double after) => E("spacing", At("before", Twips(before)), At("after", Twips(after)));

        var usual = new List<object?> { Font(_look.Font), _look.Bold ? E("b") : null, _look.Italic ? E("i") : null, NoteColor.OnPaper(_look.Color) is { } ink ? E("color", V(ink[1..])) : null, Size(_look.Size) };
        var styles = E("styles", new XAttribute(XNamespace.Xmlns + "w", W), E("docDefaults", E("rPrDefault", E("rPr", usual)), E("pPrDefault", E("pPr", E("spacing", At("after", Twips(2.25)), At("line", 252), At("lineRule", "auto"))))),
            Style("Normal", "Normal", null, null, usual: true));
        styles.Add(E("style", At("type", "character"), At("default", 1), At("styleId", "DefaultParagraphFont"), E("name", V("Default Paragraph Font"))));
        foreach (var (kind, number, above) in new[] { (ParaKind.Heading1, 1, 10.5), (ParaKind.Heading2, 2, 9.0), (ParaKind.Heading3, 3, 7.5) })
            styles.Add(Style($"Heading{number}", $"heading {number}", [E("keepNext"), E("keepLines"), Spacing(above, 3.75), E("outlineLvl", V(number - 1))], [E("b"), .. Size(_look.SizeOf(kind))], next: "Normal"));
        styles.Add(
            Style("Quote", "Quote", [E("pBdr", Border("left", 18, "BBBBBB", 9)), Spacing(0, 0), E("ind", At("left", Twips(14)))], [E("color", V("444444"))]),
            Style("Code", "Code", [E("pBdr", new[] { "top", "left", "bottom", "right" }.Select(s => Border(s, 6, "D5D5D5", 6))), Shade("#F6F6F6"), Spacing(4, 6), E("ind", At("left", Twips(9)), At("right", Twips(9)))],
                [Font(TextFormat.CodeFont), E("b", V(0)), E("i", V(0)), .. Size(_look.SizeOf(ParaKind.Code))]),
            Style("Divider", "Divider", [E("pBdr", Border("bottom", 6, "999999", 1)), E("spacing", At("before", 0), At("after", Twips(7)), At("line", 100), At("lineRule", "exact"))], null, next: "Normal"),
            Style("ListParagraph", "List Paragraph", null, null),
            Style("Strip", "Strip", [Spacing(0, 0)], [E("color", V("696969")), .. Size(9)]),
            Style("Hyperlink", "Hyperlink", null, [E("color", V("0B57B0")), E("u", V("single"))], type: "character"));
        return styles;
    }

    // Page numbers go on counting in Word; the title and the day are written out
    private List<XElement> Fields(string text)
    {
        var made = new List<XElement>();
        text = PageSetup.Fill(text.Replace("{pages}", "\u0002", StringComparison.OrdinalIgnoreCase).Replace("{page}", "\u0001", StringComparison.OrdinalIgnoreCase), DocXml.Clean(_title), 0, 0, DateTime.Today);
        int from = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && text[i] > '\u0002') continue;
            if (i > from) made.Add(E("r", Text(text[from..i])));
            if (i < text.Length) made.Add(E("fldSimple", At("instr", text[i] == '\u0001' ? " PAGE " : " NUMPAGES "), E("r", E("t", "1"))));
            from = i + 1;
        }
        return made;
    }
}
