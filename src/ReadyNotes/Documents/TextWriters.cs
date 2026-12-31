using System.Globalization;
using System.Net;
using System.Text;

namespace ReadyNotes.Documents;

/// <summary>A note as plain text: what search looks through and what a .txt file gets.</summary>
public static class PlainText
{
    public const char Unchecked = '☐', Checked = '☑';

    public static string Write(NoteDoc doc, string newLine = "\n") => string.Join(newLine, Lines(doc.Blocks, newLine));

    /// <summary>Everything a note says, its post-its too: for searching, and to know whether there is anything in it.</summary>
    public static string OfNote(NoteDoc doc) => string.Join("\n", doc.StickiesInOrder.Select(s => s.Text).Concat(doc.Stamps.SelectMany(s => s.Texts)).Prepend(Write(doc)));

    private static IEnumerable<string> Lines(IEnumerable<NoteBlock> blocks, string newLine)
    {
        foreach (var block in blocks)
            switch (block)
            {
                case Para p:
                    yield return p.Kind == ParaKind.Rule ? "----------" : Text(p, newLine);
                    break;
                case ListBlock l:
                    int n = l.Start;
                    foreach (var item in l.Items)
                    {
                        var marker = l.IsNumbered ? Number(l.Marker, n) + ". " : l.Marker == ListMarker.None ? "" : "• ";
                        n++;
                        bool first = true;
                        foreach (var line in Lines(item, newLine))
                        {
                            yield return first ? marker + line : new string(' ', marker.Length) + line;
                            first = false;
                        }
                        if (first) yield return marker;
                    }
                    break;
                case TableBlock t:
                    foreach (var row in TablePlaces.Texts(t, c => string.Join(" ", Lines(c.Blocks, " ")))) yield return string.Join("\t", row);
                    break;
                case SpaceBlock s: foreach (var one in s.Space.Texts) yield return one.Text.Trim().Replace("\n", newLine); break;
            }
    }

    public static string Text(Para p, string newLine = "\n") =>
        string.Concat(p.Inlines.Select(i => i switch { TextInline t => t.Text, BreakInline => newLine, _ => "" }));

    public static string Number(ListMarker marker, int n) => marker switch
    {
        ListMarker.LowerLatin => Letters(n).ToLowerInvariant(), ListMarker.UpperLatin => Letters(n),
        ListMarker.LowerRoman => Roman(n).ToLowerInvariant(), ListMarker.UpperRoman => Roman(n),
        _ => n.ToString(CultureInfo.InvariantCulture),
    };

    private static string Letters(int n)
    {
        var text = "";
        for (; n > 0; n = (n - 1) / 26) text = (char)('A' + (n - 1) % 26) + text;
        return text.Length == 0 ? "0" : text;
    }

    private static string Roman(int n)
    {
        if (n is <= 0 or >= 4000) return n.ToString(CultureInfo.InvariantCulture);
        var text = new StringBuilder();
        foreach (var (value, sign) in new[] { (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") })
            for (; n >= value; n -= value) text.Append(sign);
        return text.ToString();
    }

    /// <summary>The name of a note that wasn't given one: its first line with something in it.</summary>
    public static string TitleOf(string text)
    {
        foreach (var raw in text.AsSpan().EnumerateLines())
        {
            var line = raw.Trim().TrimStart("☐☑•# \t-").Trim();
            if (line.IsEmpty) continue;
            var title = line.ToString().Replace('\t', ' ');
            if (title.Length <= 60) return title;
            int cut = title.LastIndexOf(' ', 60);
            cut = cut > 30 ? cut : 60;
            if (char.IsHighSurrogate(title[cut - 1])) cut--;
            return title[..cut] + "…";
        }
        return "";
    }
}

/// <summary>
/// A note as Markdown, the way Claude writes and reads it. Markdown signs that were typed by hand stay as they are, so
/// they count as Markdown too.
/// </summary>
public static class MarkdownWriter
{
    /// <param name="picture">The address to write for a picture; without it a picture is only mentioned.</param>
    public static string Write(NoteDoc doc, Func<string, string?>? picture = null, string newLine = "\n")
    {
        var text = Blocks(doc.Blocks, picture).TrimEnd('\n', ' ');
        return newLine == "\n" ? text : text.Replace("\n", newLine);
    }

    private enum Last { None, Line, Check, Other }

    private static string Blocks(List<NoteBlock> blocks, Func<string, string?>? picture)
    {
        var text = new StringBuilder();
        var last = Last.None;
        bool gap = false;
        void Put(string block, Last kind)
        {
            if (last != Last.None)
                text.Append(gap || kind == Last.Other || last == Last.Other || kind != last ? "\n\n" : kind == Last.Line ? "  \n" : "\n");
            text.Append(block);
            last = kind;
            gap = false;
        }
        for (int i = 0; i < blocks.Count; i++)
            switch (blocks[i])
            {
                case Para { IsEmpty: true, Kind: not ParaKind.Code }: gap = true; break;
                case Para p:
                    switch (p.Kind)
                    {
                        case ParaKind.Rule: Put("---", Last.Other); break;
                        case ParaKind.Code:
                            var code = PlainText.Text(p);
                            var fence = code.Contains("```") ? "````" : "```";
                            Put($"{fence}\n{code}\n{fence}", Last.Other);
                            break;
                        case ParaKind.Quote:
                            // Lines of a quote that follow each other are one quote
                            var quote = new List<string>();
                            for (; i < blocks.Count && blocks[i] is Para { Kind: ParaKind.Quote } q; i++) quote.Add(Inlines(q, picture));
                            i--;
                            Put(string.Join("  \n", quote.SelectMany(q => q.Split('\n')).Select(l => ("> " + l.TrimEnd()).TrimEnd())), Last.Other);
                            break;
                        case ParaKind.Heading1 or ParaKind.Heading2 or ParaKind.Heading3:
                            Put(new string('#', p.Kind - ParaKind.Heading1 + 1) + " " + Inlines(p, picture).Replace("  \n", " "), Last.Other);
                            break;
                        default:
                            var line = Inlines(p, picture);
                            if (line.Length > 0 && line[0] is PlainText.Unchecked or PlainText.Checked)
                                Put((line[0] == PlainText.Checked ? "- [x] " : "- [ ] ") + line[1..].TrimStart(), Last.Check);
                            else Put(line, Last.Line);
                            break;
                    }
                    break;
                case ListBlock l: Put(List(l, picture), Last.Other); break;
                case TableBlock t: Put(Table(t, picture), Last.Other); break;
                case SpaceBlock s: Put(string.Join("\n\n", s.Space.Texts.Select(t => t.Text.Trim().Replace("\n", "  \n")).Prepend("[picture]")), Last.Other); break;
            }
        return text.ToString();
    }

    private static string List(ListBlock list, Func<string, string?>? picture)
    {
        var lines = new List<string>();
        int n = list.Start;
        foreach (var item in list.Items)
        {
            var marker = list.IsNumbered ? n++.ToString(CultureInfo.InvariantCulture) + ". " : "- ";
            var pad = new string(' ', marker.Length);
            // A list right under the item's text needs no empty line between them
            var parts = new List<string>();
            foreach (var block in item) parts.Add((parts.Count > 0 && block is not ListBlock ? "\n" : "") + Blocks([block], picture));
            var body = string.Join("\n", parts).Split('\n');
            lines.Add(marker + body[0]);
            lines.AddRange(body.Skip(1).Select(l => l.Length == 0 ? "" : pad + l));
        }
        return string.Join("\n", lines);
    }

    private static string Table(TableBlock table, Func<string, string?>? picture)
    {
        var rows = TablePlaces.Texts(table, c => Blocks(c.Blocks, picture).Replace("  \n", "<br>").Replace("\n", "<br>").Replace("|", "\\|"));
        int columns = Math.Max(1, rows.Max(r => r.Count));
        var lines = new List<string>();
        var places = TablePlaces.Of(table);
        foreach (var cells in rows)
        {
            while (cells.Count < columns) cells.Add("");
            lines.Add("| " + string.Join(" | ", cells) + " |");
            if (lines.Count == 1) lines.Add("|" + string.Concat(Enumerable.Range(0, columns).Select(c => ColumnAlign(places, c) switch { ParaAlign.Center => " :---: |", ParaAlign.Right => " ---: |", _ => " --- |" })));
        }
        return string.Join("\n", lines);
    }

    // In Markdown a whole column is aligned: the way all lines in it are that say something
    private static ParaAlign ColumnAlign(List<CellPlace<TableCellBlock>> places, int column) =>
        NoteDoc.Paras(places.Where(p => p.InColumn(column)).SelectMany(p => p.Cell.Blocks)).Where(p => !p.IsEmpty).Select(p => p.Align).Distinct().Take(2).ToList() is [var only] ? only : ParaAlign.Left;

    private static string Inlines(Para p, Func<string, string?>? picture)
    {
        var text = new StringBuilder();
        foreach (var inline in p.Inlines)
            switch (inline)
            {
                case BreakInline: text.Append("  \n"); break;
                case ImageInline m: text.Append(picture?.Invoke(m.Id) is { } url ? $"![picture]({url})" : "[picture]"); break;
                case TextInline t: text.Append(Inline(t, p.IsHeading)); break;
            }
        return text.ToString();
    }

    private static string Inline(TextInline t, bool heading)
    {
        // The signs must touch the words: spaces at the ends stay outside
        var body = t.Text.Trim();
        if (body.Length == 0) return t.Text;
        int start = t.Text.IndexOf(body, StringComparison.Ordinal);
        var f = t.Format;
        var marked = body;
        if (f.IsCode) marked = body.Contains('`') ? $"`` {body} ``" : $"`{body}`";
        if (f.Strike) marked = $"~~{marked}~~";
        if (f.Italic) marked = $"*{marked}*";
        if (f.Bold && !heading) marked = $"**{marked}**";
        if (t.Link != null && NoteLink.IdOf(t.Link) == null && t.Link.TrimEnd('/') != body.TrimEnd('/')) marked = $"[{marked}]({t.Link})";
        return t.Text[..start] + marked + t.Text[(start + body.Length)..];
    }
}

/// <summary>A note as a web page, or as the piece of one that goes on the clipboard.</summary>
public static class HtmlWriter
{
    public static string Page(NoteDoc doc, string title, NoteLook look, INoteImages images) => $$"""
        <!DOCTYPE html>
        <html>
        <head>
        <meta charset="utf-8">
        <title>{{WebUtility.HtmlEncode(title)}}</title>
        <style>
        body { font-family: "{{look.Font}}", sans-serif; font-size: {{N(look.Size)}}pt; line-height: 1.45; position: relative; max-width: 52em; margin: 2em auto; padding: 0 1em; color: #1b1b1b; }
        p { margin: 0 0 .8em; } pre { background: #f6f6f6; border: 1px solid #d5d5d5; border-radius: 4px; padding: .7em .9em; white-space: pre-wrap; font-family: Consolas, monospace; font-size: .95em; }
        code { font-family: Consolas, monospace; } blockquote { margin: 0 0 .8em .2em; padding-left: .9em; border-left: 3px solid #bbb; color: #444; }
        table { border-collapse: collapse; margin-bottom: .8em; } td { border: 1px solid #999; padding: .3em .55em; vertical-align: top; } td p { margin: 0; } li p { margin: 0; } img { max-width: 100%; height: auto; }
        </style>
        </head>
        <body>
        {{Fragment(doc, images)}}
        </body>
        </html>

        """;

    public static string Fragment(NoteDoc doc, INoteImages images)
    {
        var text = new StringBuilder();
        Blocks(text, doc.Blocks, images, false);
        return text.ToString().TrimEnd('\n');
    }

    private static void Blocks(StringBuilder text, List<NoteBlock> blocks, INoteImages images, bool inItem)
    {
        for (int i = 0; i < blocks.Count; i++)
            switch (blocks[i])
            {
                case Para { Kind: ParaKind.Text } p:
                    // Lines under each other are one paragraph; an empty line parts two of them, and more of them stay
                    if (OnlyStickers(p)) { text.Append("<p>").Append(Inlines(p, images)).Append("<br></p>\n"); break; } // an empty line with stickers on it
                    if (p.IsEmpty)
                    {
                        if (i > 0 && blocks[i - 1] is Para { IsEmpty: true } || blocks.Count == 1) text.Append(blocks.Count == 1 ? "" : "<p><br></p>\n");
                        break;
                    }
                    var lines = new List<string> { Inlines(p, images) };
                    while (i + 1 < blocks.Count && blocks[i + 1] is Para { Kind: ParaKind.Text, IsEmpty: false } next && next.Align == p.Align && next.Indent == p.Indent && !OnlyStickers(next))
                    {
                        lines.Add(Inlines(next, images));
                        i++;
                    }
                    var body = string.Join("<br>\n", lines);
                    if (inItem && p.Align == ParaAlign.Left && p.Indent == 0) text.Append(body);
                    else text.Append($"<p{Style(p)}>").Append(body).Append("</p>\n");
                    break;
                case Para { Kind: ParaKind.Rule } rule:
                    if (rule.Inlines.OfType<StampInline>().ToList() is { Count: > 0 } on) text.Append("<div>").Append(string.Concat(on.Select(s => Sticker(s.Stamp, images)))).Append("</div>");
                    text.Append("<hr>\n");
                    break;
                case Para { Kind: ParaKind.Code } p:
                    text.Append("<pre><code>").Append(string.Concat(p.Inlines.Select(o => o switch { TextInline t => WebUtility.HtmlEncode(t.Text), BreakInline => "\n", StampInline s => Sticker(s.Stamp, images), _ => "" }))).Append("</code></pre>\n");
                    break;
                case Para { Kind: ParaKind.Quote } q:
                    text.Append("<blockquote>").Append(Inlines(q, images));
                    while (i + 1 < blocks.Count && blocks[i + 1] is Para { Kind: ParaKind.Quote } more) { text.Append("<br>\n").Append(Inlines(more, images)); i++; }
                    text.Append("</blockquote>\n");
                    break;
                case Para h:
                    var tag = "h" + (h.Kind - ParaKind.Heading1 + 1);
                    text.Append($"<{tag}{Style(h)}>").Append(Inlines(h, images)).Append($"</{tag}>\n");
                    break;
                case ListBlock l:
                    text.Append(l.IsNumbered ? $"<ol{(l.Start != 1 ? $" start=\"{l.Start}\"" : "")}{OlType(l.Marker)}>\n" : "<ul>\n");
                    foreach (var item in l.Items) { text.Append("<li>"); Blocks(text, item, images, true); text.Append("</li>\n"); }
                    text.Append(l.IsNumbered ? "</ol>\n" : "</ul>\n");
                    break;
                case TableBlock t:
                    var line = $"{N(t.Look.Width)}px solid {NoteColor.OnPaper(t.Look.Color) ?? "#999"}";
                    text.Append("<table");
                    if (t.Look != TableLook.Usual) text.Append($" data-lines=\"{N(t.Look.Width)} {t.Look.Lines} {t.Look.Color}\"");
                    if (t.Share < 1) text.Append($" data-share=\"{TableBlock.WriteWidths([t.Share])}\"");
                    var box = (t.Look.Lines == TableLines.Outside ? $"border:{line};" : "") + (t.Share < 1 ? $"width:{N(100 * t.Share)}%;" : "");
                    text.Append(box.Length > 0 ? $" style=\"{box.TrimEnd(';')}\">\n" : ">\n");
                    if (t.Widths != null) text.Append("<colgroup>").Append(string.Concat(t.Widths.Select(w => $"<col style=\"width:{N(100 * w / t.Widths.Sum())}%\">"))).Append("</colgroup>\n");
                    var sides = t.Look == TableLook.Usual ? "" : t.Look.Lines switch
                    {
                        TableLines.All => $"border:{line};", TableLines.Rows => $"border:none;border-top:{line};border-bottom:{line};",
                        TableLines.Columns => $"border:none;border-left:{line};border-right:{line};", _ => "border:none;",
                    };
                    for (int r = 0; r < t.Rows.Count; r++)
                    {
                        text.Append(t.HeightOf(r) is > 0 and var high ? $"<tr data-height=\"{N(high)}\" style=\"height:{N(high)}px\">" : "<tr>");
                        foreach (var cell in t.Rows[r])
                        {
                            text.Append("<td").Append(cell.ColumnSpan > 1 ? $" colspan=\"{cell.ColumnSpan}\"" : "").Append(cell.RowSpan > 1 ? $" rowspan=\"{cell.RowSpan}\"" : "");
                            var css = sides + (NoteColor.OnPaper(cell.Fill) is { } fill ? $"background-color:{fill};" : "") + (cell.Align == CellAlign.Top ? "" : $"vertical-align:{cell.Align.ToString().ToLowerInvariant()};");
                            text.Append(css.Length > 0 ? $" style=\"{css}\">" : ">");
                            Blocks(text, cell.Blocks, images, true);
                            text.Append("</td>");
                        }
                        text.Append("</tr>\n");
                    }
                    text.Append("</table>\n");
                    break;
            }
    }

    private static bool OnlyStickers(Para p) => p.Inlines.Count > 0 && p.Inlines.All(i => i is StampInline);

    private static string OlType(ListMarker m) => m switch { ListMarker.LowerLatin => " type=\"a\"", ListMarker.UpperLatin => " type=\"A\"", ListMarker.LowerRoman => " type=\"i\"", ListMarker.UpperRoman => " type=\"I\"", _ => "" };

    private static string Style(Para p)
    {
        var css = (p.Align == ParaAlign.Left ? "" : $"text-align:{p.Align.ToString().ToLowerInvariant()};") + (p.Indent > 0 ? $"margin-left:{N(p.Indent)}pt;" : "");
        return css.Length == 0 ? "" : $" style=\"{css}\"";
    }

    private static string Inlines(Para p, INoteImages images)
    {
        var text = new StringBuilder();
        foreach (var inline in p.Inlines)
            switch (inline)
            {
                case BreakInline: text.Append("<br>\n"); break;
                case ImageInline m when images.Get(m.Id) is { } data:
                    text.Append($"<img src=\"data:{ImageType(data)};base64,{Convert.ToBase64String(data)}\"{(m.Width > 0 ? $" width=\"{Math.Round(m.Width)}\"" : "")}>");
                    break;
                case TextInline t: text.Append(Inline(t, p.IsHeading)); break;
                case StampInline s: text.Append(Sticker(s.Stamp, images)); break;
            }
        return text.ToString();
    }

    /// <summary>The class of the pictures that are stickers. They lie over the text, so they aren't pictures in it.</summary>
    public const string StickerClass = "sticker";

    // A picture that takes no room. Without a place across the browser puts it at its word; one that isn't on a word counts from the left edge of the text
    private static string Sticker(Stamp s, INoteImages images)
    {
        var (picture, box) = s.Flat(images: images);
        double x = s.X + box.X, y = s.Below + box.Y;
        var at = s.ByWord ? $"margin:{N(y)}px 0 0 {N(x)}px" : $"left:calc(1em + {N(x)}px);margin:{N(y)}px 0 0 0";
        return $"<img class=\"{(s.IsPicture ? "picture" : StickerClass)}\" alt=\"{WebUtility.HtmlEncode(s.IsPicture ? "Picture" : Stickers.Of(s.Name)?.Says ?? "Sticker")}\" style=\"position:absolute;max-width:none;width:{N(box.Width)}px;height:{N(box.Height)}px;{at}\" src=\"data:image/png;base64,{Convert.ToBase64String(DocReader.Png(picture))}\">";
    }

    private static string Inline(TextInline t, bool heading)
    {
        var f = t.Format;
        var html = Spaces(WebUtility.HtmlEncode(t.Text));
        var css = new StringBuilder();
        if (f.Font != null && !f.IsCode) css.Append($"font-family:'{f.Font.Replace("'", "").Replace("\"", "")}';");
        if (f.Size > 0) css.Append($"font-size:{N(f.Size)}pt;");
        if (NoteColor.OnPaper(f.Color) is { } ink) css.Append($"color:{ink};");
        if (NoteColor.OnPaper(f.Highlight) is { } paper) css.Append($"background-color:{paper};");
        if (heading && !f.Bold) css.Append("font-weight:normal;");
        if (css.Length > 0) html = $"<span style=\"{WebUtility.HtmlEncode(css.ToString()).Replace("&#39;", "'")}\">{html}</span>";
        if (f.IsCode) html = $"<code>{html}</code>";
        if (f.Script != 0) html = f.Script > 0 ? $"<sup>{html}</sup>" : $"<sub>{html}</sub>";
        if (f.Strike) html = $"<s>{html}</s>";
        if (f.Underline) html = $"<u>{html}</u>";
        if (f.Italic) html = $"<em>{html}</em>";
        if (f.Bold && !heading) html = $"<strong>{html}</strong>";
        return t.Link == null || NoteLink.IdOf(t.Link) != null ? html : $"<a href=\"{WebUtility.HtmlEncode(t.Link)}\">{html}</a>";
    }

    // Spaces after each other and tabs count in a note; a browser would show one
    private static string Spaces(string html) => html.Replace("\t", "&emsp;").Replace("  ", "&nbsp; ");

    public static string ImageType(byte[] data) => data switch
    {
        [0xFF, 0xD8, ..] => "image/jpeg", [0x47, 0x49, 0x46, ..] => "image/gif", [0x42, 0x4D, ..] => "image/bmp",
        [0x52, 0x49, 0x46, 0x46, _, _, _, _, 0x57, 0x45, 0x42, 0x50, ..] => "image/webp", _ => "image/png",
    };

    private static string N(double value) => Math.Round(value, 2).ToString(CultureInfo.InvariantCulture);

    /// <summary>The form the clipboard wants a piece of a web page in: with a header that says where it starts and ends.</summary>
    public static string ForClipboard(string fragment)
    {
        const string header = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
        const string before = "<html><head><meta charset=\"utf-8\"></head><body>\r\n<!--StartFragment-->", after = "<!--EndFragment-->\r\n</body></html>";
        int start = string.Format(CultureInfo.InvariantCulture, header, 0, 0, 0, 0).Length;
        int from = start + before.Length, to = from + Encoding.UTF8.GetByteCount(fragment);
        return string.Format(CultureInfo.InvariantCulture, header, start, to + after.Length, from, to) + before + fragment + after;
    }
}
