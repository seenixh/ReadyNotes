using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace ReadyNotes.Documents;

/// <summary>The form notes are kept in: small XML, with pictures only named (they are kept once, on their own).</summary>
public static class DocXml
{
    private static readonly XmlWriterSettings Settings = new() { OmitXmlDeclaration = true, Indent = false, NewLineHandling = NewLineHandling.Entitize, CheckCharacters = true };

    public static string Write(NoteDoc doc)
    {
        var text = new StringBuilder();
        using (var w = XmlWriter.Create(text, Settings))
        {
            w.WriteStartElement("note");
            w.WriteAttributeString("v", "1");
            if (doc.Page is { } page) Write(w, page);
            foreach (var b in doc.Blocks) Write(w, b);
            foreach (var s in doc.Stickies) Write(w, s);
            foreach (var s in doc.Stamps) Write(w, s);
            w.WriteEndElement();
        }
        return text.ToString();
    }

    private static void Write(XmlWriter w, Sticky s)
    {
        w.WriteStartElement("st");
        w.WriteAttributeString("id", s.Id);
        w.WriteAttributeString("p", s.Paragraph.ToString(CultureInfo.InvariantCulture));
        if (s.At > 0) w.WriteAttributeString("a", s.At.ToString(CultureInfo.InvariantCulture));
        foreach (var (name, value) in new[] { ("x", s.X), ("y", s.Below), ("w", s.Width), ("h", s.Height) }) w.WriteAttributeString(name, Number(value));
        if (s.Color != Sticky.Colors[0].Name) w.WriteAttributeString("c", s.Color);
        if (s.Desk is { } d) w.WriteAttributeString("desk", $"{Number(d.X)},{Number(d.Y)}{(d.OnTop ? ",top" : "")}");
        w.WriteString(Clean(s.Text));
        w.WriteEndElement();
    }

    /// <summary>What a note has in it that has a sticker over its text.</summary>
    public const string StampMark = "<sk ";

    private static void Write(XmlWriter w, Stamp s)
    {
        w.WriteStartElement("sk");
        w.WriteAttributeString("id", s.Id);
        w.WriteAttributeString("n", Clean(s.Name));
        w.WriteAttributeString("p", s.Paragraph.ToString(CultureInfo.InvariantCulture));
        if (s.At > 0) w.WriteAttributeString("a", s.At.ToString(CultureInfo.InvariantCulture));
        if (s.ByWord) w.WriteAttributeString("by", "word");
        foreach (var (name, value) in new[] { ("x", s.X), ("y", s.Below), ("w", s.Width), ("h", s.Height) }) w.WriteAttributeString(name, Number(value));
        if (s.Angle != 0) w.WriteAttributeString("r", Number(s.Angle));
        if (s.FlipX) w.WriteAttributeString("fx", "1");
        if (s.FlipY) w.WriteAttributeString("fy", "1");
        if (s.Opacity < 1) w.WriteAttributeString("o", Number(s.Opacity));
        if (s.IsPicture) new Space { Width = s.Pieces[0].Width, Height = s.Pieces[0].Height, Items = s.Pieces }.Write(w);
        w.WriteEndElement();
    }

    private static Stamp StampOf(XElement e) => new Stamp
    {
        Id = (string?)e.Attribute("id") ?? "", Name = (string?)e.Attribute("n") ?? "", Pieces = e.Element("sp") is { } sp && Space.Read(sp).Items is [{ Kind: SpaceKind.Picture }, ..] pieces ? pieces : [], ByWord = (string?)e.Attribute("by") == "word",
        X = Number(e, "x"), Below = Number(e, "y"), Width = Number(e, "w"), Height = Number(e, "h"), Angle = Number(e, "r"), FlipX = Is(e, "fx", true), FlipY = Is(e, "fy", true), Opacity = Number(e, "o"),
        Paragraph = (int)Math.Clamp(Number(e, "p"), 0, int.MaxValue), At = (int)Math.Clamp(Number(e, "a"), 0, int.MaxValue),
    }.Sound();

    /// <summary>What a note has in it that has a post-it on the desktop.</summary>
    public const string DesktopMark = " desk=\"";

    private static DeskPlace? DeskOf(string? text) =>
        text?.Split(',') is [var x, var y, .. var more] && double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var left) && double.TryParse(y, NumberStyles.Float, CultureInfo.InvariantCulture, out var top)
            ? new DeskPlace(left, top, more is ["top"]) : null;

    private static Sticky StickyOf(XElement e) => new Sticky
    {
        Id = (string?)e.Attribute("id") ?? "", Text = e.Value, Color = (string?)e.Attribute("c") ?? "", X = Number(e, "x"), Below = Number(e, "y"), Width = Number(e, "w"), Height = Number(e, "h"),
        Paragraph = (int)Math.Clamp(Number(e, "p"), 0, int.MaxValue), At = (int)Math.Clamp(Number(e, "a"), 0, int.MaxValue),
        Desk = DeskOf((string?)e.Attribute("desk")),
    }.Sound();

    private static void Write(XmlWriter w, PageSetup p)
    {
        w.WriteStartElement("page");
        foreach (var (name, margin) in new[] { ("l", p.Left), ("t", p.Top), ("r", p.Right), ("b", p.Bottom) }) w.WriteAttributeString(name, Number(margin));
        if (p.Paper.Length > 0) w.WriteAttributeString("s", Clean(p.Paper));
        if (p.Header.Length > 0) w.WriteAttributeString("h", Clean(p.Header));
        if (p.HeaderAlign != ParaAlign.Left) w.WriteAttributeString("ha", p.HeaderAlign.ToString());
        if (p.Footer.Length > 0) w.WriteAttributeString("f", Clean(p.Footer));
        if (p.FooterAlign != ParaAlign.Center) w.WriteAttributeString("fa", p.FooterAlign.ToString());
        w.WriteEndElement();
    }

    private static PageSetup? Page(XElement? e) => e == null ? null : new PageSetup
    {
        Left = Number(e, "l"), Top = Number(e, "t"), Right = Number(e, "r"), Bottom = Number(e, "b"), Paper = (string?)e.Attribute("s") ?? "",
        Header = (string?)e.Attribute("h") ?? "", HeaderAlign = Enum<ParaAlign>(e, "ha"), Footer = (string?)e.Attribute("f") ?? "", FooterAlign = e.Attribute("fa") == null ? ParaAlign.Center : Enum<ParaAlign>(e, "fa"),
    }.Sound();

    private static void Write(XmlWriter w, NoteBlock block)
    {
        switch (block)
        {
            case Para p:
                w.WriteStartElement("p");
                if (p.Kind != ParaKind.Text) w.WriteAttributeString("k", KindName(p.Kind));
                if (p.Align != ParaAlign.Left) w.WriteAttributeString("a", p.Align.ToString());
                if (p.Indent > 0) w.WriteAttributeString("in", Number(p.Indent));
                if (p.Mark != null) w.WriteAttributeString("mk", Clean(p.Mark));
                foreach (var i in p.Inlines) Write(w, i);
                w.WriteEndElement();
                break;
            case ListBlock l:
                w.WriteStartElement("l");
                w.WriteAttributeString("m", l.Marker.ToString());
                if (l.Start != 1) w.WriteAttributeString("n", l.Start.ToString(CultureInfo.InvariantCulture));
                foreach (var item in l.Items)
                {
                    w.WriteStartElement("i");
                    foreach (var b in item) Write(w, b);
                    w.WriteEndElement();
                }
                w.WriteEndElement();
                break;
            case TableBlock t:
                w.WriteStartElement("t");
                if (t.Look.Width != 1) w.WriteAttributeString("lw", Number(t.Look.Width));
                if (t.Look.Color != null) w.WriteAttributeString("lc", Clean(t.Look.Color));
                if (t.Look.Lines != TableLines.All) w.WriteAttributeString("ls", t.Look.Lines.ToString());
                if (t.Widths != null) w.WriteAttributeString("w", TableBlock.WriteWidths(t.Widths));
                if (t.Share < 1) w.WriteAttributeString("sh", TableBlock.WriteWidths([t.Share]));
                for (int r = 0; r < t.Rows.Count; r++)
                {
                    w.WriteStartElement("tr");
                    if (t.HeightOf(r) > 0) w.WriteAttributeString("h", Number(t.HeightOf(r)));
                    foreach (var cell in t.Rows[r])
                    {
                        w.WriteStartElement("td");
                        if (cell.ColumnSpan > 1) w.WriteAttributeString("cs", cell.ColumnSpan.ToString(CultureInfo.InvariantCulture));
                        if (cell.RowSpan > 1) w.WriteAttributeString("rs", cell.RowSpan.ToString(CultureInfo.InvariantCulture));
                        if (cell.Fill != null) w.WriteAttributeString("f", Clean(cell.Fill));
                        if (cell.Align != CellAlign.Top) w.WriteAttributeString("va", cell.Align.ToString());
                        foreach (var b in cell.Blocks) Write(w, b);
                        w.WriteEndElement();
                    }
                    w.WriteEndElement();
                }
                w.WriteEndElement();
                break;
            case SpaceBlock s: s.Space.Write(w); break;
        }
    }

    private static void Write(XmlWriter w, NoteInline inline)
    {
        switch (inline)
        {
            case TextInline r:
                w.WriteStartElement("r");
                var f = r.Format;
                if (f.Bold || f.NotBold) w.WriteAttributeString("b", f.Bold ? "1" : "0");
                if (f.Italic || f.NotItalic) w.WriteAttributeString("i", f.Italic ? "1" : "0");
                if (f.Underline) w.WriteAttributeString("u", "1");
                if (f.Strike) w.WriteAttributeString("s", "1");
                if (f.Script != 0) w.WriteAttributeString("sc", f.Script > 0 ? "1" : "-1");
                if (f.Font != null) w.WriteAttributeString("f", Clean(f.Font));
                if (f.Size > 0) w.WriteAttributeString("z", Number(f.Size));
                if (f.Color != null) w.WriteAttributeString("c", f.Color);
                if (f.Highlight != null) w.WriteAttributeString("h", f.Highlight);
                if (r.Link != null) w.WriteAttributeString("to", Clean(r.Link));
                w.WriteString(Clean(r.Text));
                w.WriteEndElement();
                break;
            case BreakInline:
                w.WriteStartElement("br");
                w.WriteEndElement();
                break;
            case ImageInline m:
                w.WriteStartElement("img");
                w.WriteAttributeString("id", m.Id);
                if (m.Width > 0) w.WriteAttributeString("w", Number(m.Width));
                w.WriteEndElement();
                break;
        }
    }

    public static NoteDoc Read(string? xml)
    {
        var doc = new NoteDoc();
        if (string.IsNullOrWhiteSpace(xml)) return doc;
        var root = XElement.Parse(xml, LoadOptions.PreserveWhitespace);
        doc.Page = Page(root.Element("page"));
        doc.Blocks.AddRange(Blocks(root));
        doc.Stickies.AddRange(root.Elements("st").Select(StickyOf).DistinctBy(s => s.Id));
        doc.Stamps.AddRange(root.Elements("sk").Select(StampOf).DistinctBy(s => s.Id));
        return doc;
    }

    private static IEnumerable<NoteBlock> Blocks(XElement parent)
    {
        foreach (var e in parent.Elements())
            switch (e.Name.LocalName)
            {
                case "p":
                    var p = new Para { Kind = KindOf((string?)e.Attribute("k")), Align = Enum<ParaAlign>(e, "a"), Indent = Number(e, "in"), Mark = (string?)e.Attribute("mk") };
                    int length = 0;
                    foreach (var i in e.Elements())
                    {
                        // Version 1.3 kept the marks of further lines on the breaks before them
                        if (i.Name.LocalName == "br" && (string?)i.Attribute("mk") is { } further) p.Mark = LineMark.Write(LineMark.Read(p.Mark).Append(new LineMark(further, length + 1)));
                        length += i.Name.LocalName == "r" ? i.Value.Length : 1;
                        switch (i.Name.LocalName)
                        {
                            case "r":
                                p.Inlines.Add(new TextInline
                                {
                                    Text = i.Value,
                                    Link = (string?)i.Attribute("to"),
                                    Format = new TextFormat
                                    {
                                        Bold = Is(i, "b", true), Italic = Is(i, "i", true), NotBold = Is(i, "b", false), NotItalic = Is(i, "i", false), Underline = i.Attribute("u") != null, Strike = i.Attribute("s") != null,
                                        Script = (int)Number(i, "sc"), Font = (string?)i.Attribute("f"), Size = Number(i, "z"), Color = (string?)i.Attribute("c"), Highlight = (string?)i.Attribute("h"),
                                    },
                                });
                                break;
                            case "br": p.Inlines.Add(new BreakInline()); break;
                            case "img": p.Inlines.Add(new ImageInline { Id = (string?)i.Attribute("id") ?? "", Width = Number(i, "w") }); break;
                        }
                    }
                    yield return p;
                    break;
                case "l":
                    var l = new ListBlock { Marker = Enum<ListMarker>(e, "m"), Start = e.Attribute("n") == null ? 1 : (int)Number(e, "n") };
                    foreach (var item in e.Elements("i")) l.Items.Add(Blocks(item).ToList());
                    yield return l;
                    break;
                case "t":
                    var t = new TableBlock
                    {
                        Look = new TableLook(e.Attribute("lw") == null ? 1 : Math.Clamp(Number(e, "lw"), TableLook.Thinnest, TableLook.Thickest), ColorOf(e, "lc"), Enum<TableLines>(e, "ls")),
                        Widths = TableBlock.ReadWidths((string?)e.Attribute("w")),
                        Share = Number(e, "sh") is > 0 and < 1 and var share ? Math.Max(TableBlock.SmallestShare, share) : 1,
                    };
                    var heights = e.Elements("tr").Select(row => Math.Clamp(Number(row, "h"), 0, TableBlock.HighestRow)).ToList();
                    if (heights.Any(h => h > 0)) t.Heights = heights;
                    foreach (var row in e.Elements("tr"))
                        t.Rows.Add(row.Elements("td").Select(td =>
                        {
                            var cell = new TableCellBlock { ColumnSpan = Math.Max(1, (int)Number(td, "cs")), RowSpan = Math.Max(1, (int)Number(td, "rs")), Fill = ColorOf(td, "f"), Align = Enum<CellAlign>(td, "va") };
                            cell.Blocks.AddRange(Blocks(td));
                            return cell;
                        }).ToList());
                    yield return t;
                    break;
                case "sp": yield return new SpaceBlock { Space = Space.Read(e) }; break;
            }
    }

    public static string? KindName(ParaKind kind) => kind switch
    {
        ParaKind.Heading1 => "h1", ParaKind.Heading2 => "h2", ParaKind.Heading3 => "h3", ParaKind.Quote => "quote", ParaKind.Code => "code", ParaKind.Rule => "rule", _ => null,
    };

    public static ParaKind KindOf(string? name) => name switch
    {
        "h1" => ParaKind.Heading1, "h2" => ParaKind.Heading2, "h3" => ParaKind.Heading3, "quote" => ParaKind.Quote, "code" => ParaKind.Code, "rule" => ParaKind.Rule, _ => ParaKind.Text,
    };

    private static bool Is(XElement e, string name, bool on) => (string?)e.Attribute(name) is { } value && value != "0" == on;

    private static T Enum<T>(XElement e, string name) where T : struct, Enum =>
        System.Enum.TryParse<T>((string?)e.Attribute(name), out var value) && System.Enum.IsDefined(value) ? value : default;

    private static string? ColorOf(XElement e, string name) => (string?)e.Attribute(name) is { } text && NoteColor.Parse(text) != null ? text : null;

    private static string Number(double value) => Math.Round(value, 2).ToString(CultureInfo.InvariantCulture);

    private static double Number(XElement e, string name) =>
        double.TryParse((string?)e.Attribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : 0;

    /// <summary>The text without the characters XML can't hold (control characters, halves of a pair).</summary>
    public static string Clean(string text)
    {
        int i = 0;
        for (; i < text.Length; i++)
        {
            if (XmlConvert.IsXmlChar(text[i])) continue;
            if (i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[i + 1], text[i])) { i++; continue; }
            break;
        }
        if (i >= text.Length) return text;
        var clean = new StringBuilder(text, 0, i, text.Length);
        for (; i < text.Length; i++)
        {
            if (XmlConvert.IsXmlChar(text[i])) clean.Append(text[i]);
            else if (i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[i + 1], text[i])) clean.Append(text[i]).Append(text[++i]);
        }
        return clean.ToString();
    }
}
