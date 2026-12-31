using System.Globalization;
using System.Net;
using System.Text;
using System.Windows.Media;

namespace ReadyNotes.Documents;

/// <summary>
/// Turns a web page, or a piece of one from the clipboard, into a note: that is how text copied in Claude or a browser
/// arrives. It takes over what a note can show and leaves out the rest. Nothing is ever loaded from the web: pictures
/// come along only when they are part of the text itself.
/// </summary>
public sealed class HtmlParser
{
    private sealed class Node
    {
        public string Tag = "";
        public string? Text;
        public Dictionary<string, string> Attributes = [];
        public List<Node> Children = [];
        public string? this[string name] => Attributes.TryGetValue(name, out var v) ? v : null;
    }

    private readonly record struct Context(TextFormat Format, string? Link, bool Pre, ParaKind Kind, ParaAlign Align, bool KeepSpaces = false);

    private static readonly HashSet<string> Void = ["br", "hr", "img", "input", "meta", "link", "wbr", "col", "area", "base", "embed", "source", "track"];
    private static readonly HashSet<string> Skipped = ["script", "style", "head", "title", "template", "noscript", "svg", "button", "select", "iframe", "object", "video", "audio", "canvas", "math"];
    private static readonly HashSet<string> BlockTags =
        ["p", "div", "section", "article", "header", "footer", "main", "aside", "nav", "h1", "h2", "h3", "h4", "h5", "h6", "ul", "ol", "li", "table", "tr", "td", "th", "pre", "blockquote", "hr", "figure", "figcaption", "dl", "dt", "dd", "address", "details", "summary", "form", "fieldset", "body", "html"];

    private readonly INoteImages? _images;
    private Para? _para;
    private List<NoteBlock> _out = [];
    // Set where the page leaves room between paragraphs: the next one gets an empty line above it
    private bool _gap;
    private bool _space;
    // How many lists and tables this is in
    private int _depth;

    private HtmlParser(INoteImages? images) => _images = images;

    public static NoteDoc Parse(string html, INoteImages? images = null)
    {
        int start = html.IndexOf("<!--StartFragment-->", StringComparison.OrdinalIgnoreCase);
        int end = html.LastIndexOf("<!--EndFragment-->", StringComparison.OrdinalIgnoreCase);
        if (start >= 0 && end > start) html = html[(start + "<!--StartFragment-->".Length)..end];
        else if (html.StartsWith("Version:", StringComparison.Ordinal) && html.IndexOf('<') is > 0 and var first) html = html[first..];
        var parser = new HtmlParser(images);
        parser.Walk(Tree(html), new Context(default, null, false, ParaKind.Text, ParaAlign.Left));
        parser.EndPara();
        return new NoteDoc(parser._out);
    }

    // ---- From text to a tree --------------------------------------------------------------------------------------

    private static Node Tree(string html)
    {
        var root = new Node { Tag = "body" };
        var open = new List<Node> { root };
        int at = 0;
        while (at < html.Length)
        {
            int lt = html.IndexOf('<', at);
            if (lt < 0) lt = html.Length;
            if (lt > at) open[^1].Children.Add(new Node { Text = WebUtility.HtmlDecode(html[at..lt]) });
            if (lt >= html.Length) break;
            if (string.CompareOrdinal(html, lt, "<!--", 0, 4) == 0)
            {
                int close = html.IndexOf("-->", lt + 4, StringComparison.Ordinal);
                at = close < 0 ? html.Length : close + 3;
                continue;
            }
            if (lt + 1 >= html.Length || !(char.IsAsciiLetter(html[lt + 1]) || html[lt + 1] is '/' or '!' or '?'))
            {
                open[^1].Children.Add(new Node { Text = "<" });
                at = lt + 1;
                continue;
            }
            bool closing = html[lt + 1] == '/';
            int p = lt + (closing ? 2 : 1), nameStart = p;
            while (p < html.Length && !char.IsWhiteSpace(html[p]) && html[p] is not ('>' or '/')) p++;
            var node = new Node { Tag = html[nameStart..p].ToLowerInvariant() };
            p = Attributes(html, p, node, out bool selfClosed);
            at = p;
            if (node.Tag.Length == 0 || node.Tag[0] is '!' or '?') continue;

            if (closing)
            {
                int match = open.FindLastIndex(n => n.Tag == node.Tag);
                if (match > 0) open.RemoveRange(match, open.Count - match);
                continue;
            }
            // Tags that end an earlier one that was left open
            string[]? ends = node.Tag switch { "li" => ["li"], "tr" => ["tr"], "td" or "th" => ["td", "th"], "dt" or "dd" => ["dt", "dd"], "option" => ["option"], _ => null };
            if (ends != null)
            {
                int last = open.FindLastIndex(n => ends.Contains(n.Tag));
                int wall = open.FindLastIndex(n => n.Tag is "ul" or "ol" or "table" or "dl");
                if (last > 0 && last > wall) open.RemoveRange(last, open.Count - last);
            }
            else if (open[^1].Tag == "p" && BlockTags.Contains(node.Tag)) open.RemoveAt(open.Count - 1);
            open[^1].Children.Add(node);
            if (Void.Contains(node.Tag) || selfClosed) continue;
            if (node.Tag is "script" or "style")
            {
                int close = html.IndexOf("</" + node.Tag, at, StringComparison.OrdinalIgnoreCase);
                int gt = close < 0 ? -1 : html.IndexOf('>', close);
                at = gt < 0 ? html.Length : gt + 1;
                continue;
            }
            if (open.Count < 200) open.Add(node); // pages that nest deeper than this aren't text
        }
        return root;
    }

    private static int Attributes(string html, int p, Node node, out bool selfClosed)
    {
        selfClosed = false;
        while (p < html.Length)
        {
            while (p < html.Length && (char.IsWhiteSpace(html[p]) || html[p] == '/')) { selfClosed = html[p] == '/'; p++; }
            if (p >= html.Length) return p;
            if (html[p] == '>') return p + 1;
            selfClosed = false;
            int start = p;
            while (p < html.Length && !char.IsWhiteSpace(html[p]) && html[p] is not ('=' or '>' or '/')) p++;
            if (p == start) { p++; continue; }
            var name = html[start..p].ToLowerInvariant();
            while (p < html.Length && char.IsWhiteSpace(html[p])) p++;
            var value = "";
            if (p < html.Length && html[p] == '=')
            {
                p++;
                while (p < html.Length && char.IsWhiteSpace(html[p])) p++;
                if (p < html.Length && html[p] is '"' or '\'')
                {
                    char quote = html[p++];
                    int end = html.IndexOf(quote, p);
                    if (end < 0) end = html.Length;
                    value = html[p..end];
                    p = Math.Min(html.Length, end + 1);
                }
                else
                {
                    start = p;
                    while (p < html.Length && !char.IsWhiteSpace(html[p]) && html[p] != '>') p++;
                    value = html[start..p];
                }
            }
            node.Attributes[name] = WebUtility.HtmlDecode(value);
        }
        return p;
    }

    // ---- From the tree to a note ----------------------------------------------------------------------------------

    private void Walk(Node node, Context c)
    {
        foreach (var child in node.Children)
        {
            if (child.Text != null) { Text(child.Text, c); continue; }
            if (Skipped.Contains(child.Tag) || Css(child, "display") == "none") continue;
            Element(child, Styled(child, c));
        }
    }

    private void Element(Node node, Context c)
    {
        switch (node.Tag)
        {
            case "br":
                if (_para == null) { StartPara(c); EndPara(true); }
                else _para.Inlines.Add(new BreakInline());
                _space = false;
                break;
            case "hr":
                EndPara();
                _out.Add(new Para { Kind = ParaKind.Rule });
                _gap = false;
                break;
            case "img" when node["class"] == HtmlWriter.StickerClass: break;
            case "img": Picture(node, c); break;
            case "input":
                if (node["type"] == "checkbox") { StartPara(c); _para!.Add((node.Attributes.ContainsKey("checked") ? PlainText.Checked : PlainText.Unchecked) + " ", default); _space = false; }
                break;
            case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                EndPara();
                _gap = false;
                Walk(node, c with { Kind = node.Tag switch { "h1" => ParaKind.Heading1, "h2" => ParaKind.Heading2, _ => ParaKind.Heading3 }, Format = c.Format with { Bold = true, Size = 0, Font = null } });
                EndPara();
                _gap = false;
                break;
            case "p":
                EndPara();
                Walk(node, c);
                EndPara();
                _gap = _out.Count > 0;
                break;
            case "blockquote":
                EndPara();
                _gap = false;
                Walk(node, c with { Kind = ParaKind.Quote });
                EndPara();
                _gap = true;
                break;
            case "pre":
                EndPara();
                _gap = false;
                StartPara(c with { Kind = ParaKind.Code });
                Walk(node, new Context(default, null, true, ParaKind.Code, ParaAlign.Left));
                if (_para != null)
                {
                    while (_para.Inlines.Count > 0 && _para.Inlines[^1] is BreakInline) _para.Inlines.RemoveAt(_para.Inlines.Count - 1);
                    if (_para.Inlines.Count > 0 && _para.Inlines[0] is BreakInline) _para.Inlines.RemoveAt(0);
                    foreach (var t in _para.Inlines.OfType<TextInline>()) t.Format = default; // colored code is one color here
                }
                EndPara();
                break;
            case "ul" or "ol": List(node, c); break;
            case "table": Table(node, c); break;
            case "li": // one without its list
                EndPara();
                Walk(node, c);
                EndPara();
                break;
            default:
                if (!BlockTags.Contains(node.Tag)) { Walk(node, c); break; }
                EndPara();
                Walk(node, c);
                EndPara();
                break;
        }
    }

    private void List(Node node, Context c)
    {
        EndPara();
        var list = new ListBlock
        {
            Marker = node.Tag == "ul" ? ListMarker.Disc : node["type"] switch { "a" => ListMarker.LowerLatin, "A" => ListMarker.UpperLatin, "i" => ListMarker.LowerRoman, "I" => ListMarker.UpperRoman, _ => ListMarker.Decimal },
            Start = int.TryParse(node["start"], out int start) && start > 0 ? start : 1,
        };
        foreach (var child in node.Children)
        {
            if (child.Text != null && string.IsNullOrWhiteSpace(child.Text)) continue;
            var blocks = Inside(() => { if (child.Text != null) Text(child.Text, c); else if (child.Tag == "li") Walk(child, Styled(child, c)); else Element(child, Styled(child, c)); });
            if (blocks.Count == 0) continue;
            // A list written next to the items instead of in one belongs to the item above it
            if (child.Tag is "ul" or "ol" && list.Items.Count > 0) list.Items[^1].AddRange(blocks);
            else list.Items.Add(blocks);
        }
        // Boxes to tick stand for the bullets
        if (list.Items.Count > 0 && list.Items.All(i => i is [Para p, ..] && PlainText.Text(p) is [PlainText.Checked or PlainText.Unchecked, ..])) _out.AddRange(list.Items.SelectMany(i => i));
        else if (list.Items.Count > 0) _out.Add(list);
        _gap = true;
    }

    private void Table(Node node, Context c)
    {
        EndPara();
        var table = new TableBlock();
        // As this app writes them
        if (node["data-lines"]?.Split(' ') is [var width, var lines, var ink] && double.TryParse(width, NumberStyles.Float, CultureInfo.InvariantCulture, out var w) && Enum.TryParse<TableLines>(lines, true, out var shown) && Enum.IsDefined(shown))
            table.Look = new TableLook(Math.Clamp(w, TableLook.Thinnest, TableLook.Thickest), NoteColor.Parse(ink) == null ? null : ink, shown);
        static double Size(string? text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var size) && double.IsFinite(size) ? size : 0;
        if (Size(node["data-share"]) is > 0 and < 1 and var share) table.Share = Math.Max(TableBlock.SmallestShare, share);
        var heights = new List<double>();
        var widths = new List<double>();
        void Rows(Node parent)
        {
            foreach (var child in parent.Children)
            {
                if (child.Tag is "thead" or "tbody" or "tfoot" or "colgroup") Rows(child);
                if (child.Tag == "col" && Css(child, "width") is { } part && part.EndsWith('%') && double.TryParse(part[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var percent) && percent > 0) widths.Add(percent);
                if (child.Tag != "tr") continue;
                var row = new List<TableCellBlock>();
                foreach (var td in child.Children.Where(n => n.Tag is "td" or "th"))
                {
                    var cell = new TableCellBlock { ColumnSpan = Span(td["colspan"]), RowSpan = Span(td["rowspan"]), Fill = FillOf(td) ?? FillOf(child), Align = AlignOf(td) ?? AlignOf(child) ?? CellAlign.Top };
                    var inside = Styled(td, c);
                    cell.Blocks.AddRange(Inside(() => Walk(td, td.Tag == "th" ? inside with { Format = inside.Format with { Bold = true } } : inside)));
                    row.Add(cell);
                }
                if (row.Count == 0) continue;
                table.Rows.Add(row);
                heights.Add(Math.Clamp(Size(child["data-height"]), 0, TableBlock.HighestRow));
            }
        }
        Rows(node);
        if (widths.Count > 0 && table.Rows.Count > 0 && TablePlaces.Of(table).Max(p => p.Right) == widths.Count) table.Widths = widths;
        if (heights.Any(h => h > 0)) table.Heights = heights;
        // A table of one cell is there to lay out a page
        if (table.Rows is [[var only]]) _out.AddRange(only.Blocks);
        else if (table.Rows.Count > 0) _out.Add(table);
        _gap = true;
    }

    // White and gray stripes belong to the page the table comes from; colors are kept, so that words on them can be read in every theme
    private static string? FillOf(Node cell) =>
        ColorOf(Css(cell, "background-color") ?? Css(cell, "background") ?? cell["bgcolor"]?.ToLowerInvariant()) is { } paper && !NoteColor.IsPlainPaper(paper) ? NoteColor.Text(NoteColor.SeeThrough(paper)) : null;

    private static CellAlign? AlignOf(Node cell) => (Css(cell, "vertical-align") ?? cell["valign"]?.ToLowerInvariant()) switch { "middle" or "center" => CellAlign.Middle, "bottom" => CellAlign.Bottom, "top" => CellAlign.Top, _ => null };

    private static int Span(string? text) => int.TryParse(text, out int n) ? Math.Clamp(n, 1, 50) : 1;

    private List<NoteBlock> Inside(Action walk)
    {
        var (blocks, gap) = (_out, _gap);
        (_out, _gap, _para) = ([], false, null);
        _depth++;
        walk();
        EndPara();
        _depth--;
        var inside = _out;
        (_out, _gap) = (blocks, gap);
        return inside;
    }

    private void StartPara(Context c)
    {
        if (_para != null) return;
        if (_gap && _out.Count > 0 && c.Kind == ParaKind.Text) _out.Add(new Para());
        _gap = false;
        _space = false;
        _para = new Para { Kind = c.Kind, Align = c.Align };
    }

    private void EndPara(bool keepEmpty = false)
    {
        if (_para == null) return;
        // The space before a line's end isn't shown by browsers either; the break after a paragraph's last line is only its end
        if (_para.Kind != ParaKind.Code)
        {
            if (_para.Inlines.Count > 1 && _para.Inlines[^1] is BreakInline) _para.Inlines.RemoveAt(_para.Inlines.Count - 1);
            if (_para.Inlines.Count > 0 && _para.Inlines[^1] is TextInline last)
            {
                last.Text = last.Text.TrimEnd(' ');
                if (last.Text.Length == 0) _para.Inlines.RemoveAt(_para.Inlines.Count - 1);
            }
        }
        // Each line of a text is a paragraph of its own in a note, as if Enter had been pressed after it
        if (_depth == 0 && _para.Kind is ParaKind.Text or ParaKind.Quote && _para.Inlines.Any(i => i is BreakInline))
        {
            var line = new Para { Kind = _para.Kind, Align = _para.Align };
            foreach (var i in _para.Inlines)
                if (i is BreakInline) { _out.Add(line); line = new Para { Kind = _para.Kind, Align = _para.Align }; }
                else line.Inlines.Add(i);
            _out.Add(line);
        }
        else if (_para.Inlines.Count > 0 || keepEmpty) _out.Add(_para);
        _para = null;
    }

    private void Text(string text, Context c)
    {
        if (c.KeepSpaces && _para == null && string.IsNullOrWhiteSpace(text)) return; // only the page's own layout
        if (c.Pre || c.KeepSpaces)
        {
            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                StartPara(c);
                if (i > 0) _para!.Inlines.Add(new BreakInline());
                _para!.Add(lines[i].Replace('\u00A0', ' '), c.Format, c.Link);
            }
            return;
        }
        var clean = new StringBuilder(text.Length);
        foreach (char ch in text)
        {
            if (ch is ' ' or '\n' or '\r' or '\t' or '\f') { _space |= _para is { Inlines: [.., not BreakInline] } || clean.Length > 0; continue; }
            if (ch is '\u200B' or '\uFEFF') continue;
            if (_space) { clean.Append(' '); _space = false; }
            clean.Append(ch == '\u00A0' ? ' ' : ch);
        }
        if (clean.Length == 0) return;
        StartParaKeepingSpace(c);
        _para!.Add(clean.ToString(), c.Format, c.Link);
    }

    // A space at the end of this text belongs before the next one
    private void StartParaKeepingSpace(Context c)
    {
        bool space = _space;
        StartPara(c);
        _space = space;
    }

    private void Picture(Node node, Context c)
    {
        var source = node["src"];
        if (_images == null || source == null || !source.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase)) return;
        int comma = source.IndexOf(',');
        if (comma < 0 || !source[..comma].EndsWith(";base64", StringComparison.OrdinalIgnoreCase) || source.StartsWith("data:image/svg", StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            var id = _images.Add(Convert.FromBase64String(source[(comma + 1)..].Trim()));
            StartPara(c);
            _para!.Inlines.Add(new ImageInline { Id = id, Width = double.TryParse(node["width"], NumberStyles.Float, CultureInfo.InvariantCulture, out var w) && w is > 0 and < 5000 ? w : 0 });
        }
        catch (FormatException) { /* not a picture after all */ }
    }

    // ---- How it looks ---------------------------------------------------------------------------------------------

    private static Context Styled(Node node, Context c)
    {
        var f = c.Format;
        var link = c.Link;
        switch (node.Tag)
        {
            case "b" or "strong": f = f with { Bold = true }; break;
            case "i" or "em" or "cite" or "dfn" or "var": f = f with { Italic = true }; break;
            case "u" or "ins": f = f with { Underline = true }; break;
            case "s" or "del" or "strike": f = f with { Strike = true }; break;
            case "sup": f = f with { Script = 1, Size = 0 }; break;
            case "sub": f = f with { Script = -1, Size = 0 }; break;
            case "mark": f = f with { Highlight = "#66FFD600" }; break;
            case "code" or "kbd" or "samp" or "tt": if (!c.Pre) f = f with { Font = TextFormat.CodeFont, Size = 0 }; break;
            case "a":
                if (node["href"] is { } to && Uri.TryCreate(to, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "mailto") link = to;
                break;
        }
        if (c.Pre) return c with { Link = link };

        if (Css(node, "font-weight") is { } weight) f = f with { Bold = weight is "bold" or "bolder" || int.TryParse(weight, out int w) && w >= 600 };
        if (Css(node, "font-style") is { } slant) f = f with { Italic = slant.StartsWith("italic", StringComparison.Ordinal) || slant.StartsWith("oblique", StringComparison.Ordinal) };
        var lines = (Css(node, "text-decoration") ?? "") + " " + (Css(node, "text-decoration-line") ?? "");
        if (lines.Contains("underline") && node.Tag != "a" && link == null) f = f with { Underline = true };
        if (lines.Contains("line-through")) f = f with { Strike = true };
        if (link == null && ColorOf(Css(node, "color")) is { } ink) f = f with { Color = NoteColor.IsPlainInk(ink) ? null : NoteColor.Text(ink) };
        if (node.Tag != "code" && !BlockTags.Contains(node.Tag) && ColorOf(Css(node, "background-color") ?? Css(node, "background")) is { } paper && !NoteColor.IsPlainPaper(paper)) f = f with { Highlight = NoteColor.Text(paper) };
        var align = (Css(node, "text-align") ?? node["align"]?.ToLowerInvariant()) switch
        {
            "center" => ParaAlign.Center, "right" or "end" => ParaAlign.Right, "justify" => ParaAlign.Justify, "left" or "start" => ParaAlign.Left, _ => c.Align,
        };
        var spaces = Css(node, "white-space");
        return c with { Format = f, Link = link, Align = align, KeepSpaces = spaces == null ? c.KeepSpaces : spaces.StartsWith("pre", StringComparison.Ordinal) && spaces != "pre-line" };
    }

    private static string? Css(Node node, string property)
    {
        if (node["style"] is not { } style) return null;
        foreach (var part in style.Split(';'))
        {
            int colon = part.IndexOf(':');
            if (colon > 0 && part.AsSpan(0, colon).Trim().Equals(property, StringComparison.OrdinalIgnoreCase))
                return part[(colon + 1)..].Replace("!important", "").Trim().ToLowerInvariant();
        }
        return null;
    }

    private static Color? ColorOf(string? text)
    {
        if (string.IsNullOrEmpty(text) || text is "transparent" or "inherit" or "initial" or "currentcolor" or "none" || text.StartsWith("var(", StringComparison.Ordinal)) return null;
        if (text.StartsWith("rgb", StringComparison.Ordinal))
        {
            var parts = text[(text.IndexOf('(') + 1)..].TrimEnd(')').Split([',', ' ', '/'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) return null;
            byte Part(string s) => double.TryParse(s.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? (byte)Math.Clamp(s.EndsWith('%') ? v * 2.55 : v, 0, 255) : (byte)0;
            byte alpha = parts.Length > 3 && double.TryParse(parts[3].TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var a) ? (byte)Math.Clamp((parts[3].EndsWith('%') ? a / 100 : a) * 255, 0, 255) : (byte)255;
            return Color.FromArgb(alpha, Part(parts[0]), Part(parts[1]), Part(parts[2]));
        }
        if (text.Contains('(') || text.Contains(' ')) return null;
        try { return ColorConverter.ConvertFromString(text) is Color c ? c : null; }
        catch (FormatException) { return null; }
    }
}
