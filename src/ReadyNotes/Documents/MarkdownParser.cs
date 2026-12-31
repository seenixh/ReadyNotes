using System.Text;
using System.Text.RegularExpressions;

namespace ReadyNotes.Documents;

/// <summary>Turns Markdown, as Claude writes it, into a note with real headings, lists, tables and code.</summary>
public static partial class MarkdownParser
{
    [GeneratedRegex(@"^(\s*)([-*+]|\d{1,9}[.)])(?:\s+(.*)|$)")] private static partial Regex Item();
    [GeneratedRegex(@"^\s{0,3}(#{1,6})\s+(.*?)(?:\s+#+)?\s*$")] private static partial Regex Heading();
    [GeneratedRegex(@"^\s{0,3}(?:(?:-\s*){3,}|(?:\*\s*){3,}|(?:_\s*){3,})$")] private static partial Regex Rule();
    [GeneratedRegex(@"^\s*(`{3,}|~{3,})[^`]*$")] private static partial Regex Fence();
    [GeneratedRegex(@"^\s*\|?\s*:?-+:?\s*(\|\s*:?-+:?\s*)*\|?\s*$")] private static partial Regex TableLine();
    [GeneratedRegex(@"^\[([ xX])\]\s+")] private static partial Regex Check();
    [GeneratedRegex(@"\G\[(?<text>(?:[^\[\]]|\[[^\[\]]*\])*)\]\((?<to>[^\s()]*(?:\([^\s()]*\)[^\s()]*)*)(?:\s+""[^""]*"")?\)")] private static partial Regex Link();
    [GeneratedRegex(@"\Ghttps?://[^\s<>""]+", RegexOptions.IgnoreCase)] private static partial Regex Address();

    public static NoteDoc Parse(string markdown) => new(Blocks(markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')));

    /// <summary>Whether text looks like it was written as Markdown.</summary>
    public static bool LooksLikeMarkdown(string text) =>
        text.Split('\n').Any(l => Heading().IsMatch(l) || Fence().IsMatch(l) || Item().IsMatch(l) && l.TrimStart().Length > 2) || text.Contains("**");

    private static List<NoteBlock> Blocks(IReadOnlyList<string> lines)
    {
        var blocks = new List<NoteBlock>();
        bool gap = false;
        void Text(Para p)
        {
            // An empty line parts two paragraphs; headings, lists and code bring room of their own
            if (gap && blocks.Count > 0 && blocks[^1] is Para { Kind: ParaKind.Text or ParaKind.Quote } or ListBlock or TableBlock) blocks.Add(new Para());
            gap = false;
            blocks.Add(p);
        }
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line)) { gap = true; continue; }

            if (Fence().Match(line) is { Success: true } fence)
            {
                var sign = fence.Groups[1].Value;
                int pad = line.Length - line.TrimStart().Length;
                var code = new Para { Kind = ParaKind.Code };
                for (i++; i < lines.Count && !(lines[i].Trim() is var end && end.StartsWith(sign, StringComparison.Ordinal) && end.Trim(sign[0]).Length == 0); i++)
                {
                    if (code.Inlines.Count > 0) code.Inlines.Add(new BreakInline());
                    var one = lines[i];
                    code.Inlines.Add(new TextInline { Text = one[Math.Min(pad, one.Length - one.TrimStart().Length)..] });
                }
                code.Inlines.RemoveAll(t => t is TextInline { Text.Length: 0 });
                blocks.Add(code);
                gap = false;
                continue;
            }
            if (Heading().Match(line) is { Success: true } head)
            {
                var h = new Para { Kind = head.Groups[1].Length switch { 1 => ParaKind.Heading1, 2 => ParaKind.Heading2, _ => ParaKind.Heading3 } };
                Inlines(h, head.Groups[2].Value, new TextFormat { Bold = true }, null);
                blocks.Add(h);
                gap = false;
                continue;
            }
            if (Rule().IsMatch(line)) { blocks.Add(new Para { Kind = ParaKind.Rule }); gap = false; continue; }
            if (line.TrimStart().StartsWith('>'))
            {
                for (; i < lines.Count && lines[i].TrimStart().StartsWith('>'); i++)
                {
                    var q = new Para { Kind = ParaKind.Quote };
                    Inlines(q, lines[i].TrimStart()[1..].Trim(), default, null);
                    blocks.Add(q);
                }
                i--;
                gap = false;
                continue;
            }
            if (line.Contains('|') && i + 1 < lines.Count && lines[i + 1].Contains('-') && lines[i + 1].Contains('|') && TableLine().IsMatch(lines[i + 1]))
            {
                var table = new TableBlock();
                table.Rows.Add(Row(line, true));
                var marks = lines[i + 1];
                for (i += 2; i < lines.Count && lines[i].Contains('|') && !string.IsNullOrWhiteSpace(lines[i]); i++) table.Rows.Add(Row(lines[i], false));
                i--;
                blocks.Add(table);
                gap = false;
                // ":---:" is a column that is centered, "---:" one at the right
                var signs = marks.Trim().Trim('|').Split('|').Select(m => m.Trim()).Select(m => !m.EndsWith(':') ? ParaAlign.Left : m.StartsWith(':') ? ParaAlign.Center : ParaAlign.Right).ToList();
                foreach (var row in table.Rows)
                    for (int c = 0; c < Math.Min(row.Count, signs.Count); c++)
                        foreach (var p in row[c].Blocks.OfType<Para>()) p.Align = signs[c];
                continue;
            }
            if (Item().Match(line) is { Success: true } item)
            {
                i = List(lines, i, item, blocks) - 1;
                gap = false;
                continue;
            }
            var para = new Para();
            Inlines(para, line.TrimEnd().TrimEnd('\\'), default, null);
            Text(para);
        }
        return blocks;
    }

    // Reads the list that starts at this line, and returns the line after it
    private static int List(IReadOnlyList<string> lines, int i, Match first, List<NoteBlock> blocks)
    {
        int indent = first.Groups[1].Length;
        bool numbered = char.IsAsciiDigit(first.Groups[2].Value[0]);
        var list = new ListBlock { Marker = numbered ? ListMarker.Decimal : ListMarker.Disc, Start = numbered ? Math.Max(1, int.Parse(first.Groups[2].Value[..^1])) : 1 };
        bool allChecks = Check().IsMatch(first.Groups[3].Value);
        while (i < lines.Count)
        {
            var m = Item().Match(lines[i]);
            if (!m.Success || Rule().IsMatch(lines[i]) || m.Groups[1].Length < indent || m.Groups[1].Length > indent + 1 || char.IsAsciiDigit(m.Groups[2].Value[0]) != numbered || Check().IsMatch(m.Groups[3].Value) != allChecks) break;
            int inside = m.Groups[1].Length + m.Groups[2].Length + 1;
            var body = new List<string>();
            var text = m.Groups[3].Value;
            if (Check().Match(text) is { Success: true } check) text = (check.Groups[1].Value == " " ? PlainText.Unchecked : PlainText.Checked) + " " + text[check.Length..];
            body.Add(text);
            for (i++; i < lines.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i]))
                {
                    // An empty line ends the item unless what follows still belongs to it
                    int next = i;
                    while (next < lines.Count && string.IsNullOrWhiteSpace(lines[next])) next++;
                    if (next >= lines.Count || Pad(lines[next]) < Math.Min(inside, indent + 2)) { if (next < lines.Count && Item().Match(lines[next]) is { Success: true } more && more.Groups[1].Length == indent) i = next; break; }
                    body.Add("");
                    continue;
                }
                if (Pad(lines[i]) <= indent + 1) { if (Item().IsMatch(lines[i]) || Heading().IsMatch(lines[i]) || Fence().IsMatch(lines[i]) || Rule().IsMatch(lines[i]) || Pad(lines[i]) <= indent) break; }
                body.Add(lines[i][Math.Min(Pad(lines[i]), inside)..]);
            }
            list.Items.Add(Blocks(body) is { Count: > 0 } made ? made : [new Para()]);
        }
        if (allChecks) blocks.AddRange(list.Items.SelectMany(x => x));
        else blocks.Add(list);
        return i;
    }

    private static int Pad(string line) => line.TakeWhile(c => c is ' ' or '\t').Sum(c => c == '\t' ? 4 : 1) is var n && n <= line.Length ? n : line.Length - line.TrimStart().Length;

    private static List<TableCellBlock> Row(string line, bool head)
    {
        var text = line.Trim();
        if (text.StartsWith('|')) text = text[1..];
        if (text.EndsWith('|') && !text.EndsWith("\\|", StringComparison.Ordinal)) text = text[..^1];
        var cells = new List<TableCellBlock>();
        foreach (var part in Regex.Split(text, @"(?<!\\)\|"))
        {
            var cell = new TableCellBlock();
            foreach (var one in part.Trim().Replace("\\|", "|").Split("<br>"))
            {
                var p = new Para();
                Inlines(p, one, new TextFormat { Bold = head }, null);
                cell.Blocks.Add(p);
            }
            cells.Add(cell);
        }
        return cells;
    }

    // ---- Inside a line --------------------------------------------------------------------------------------------

    private static void Inlines(Para p, string text, TextFormat f, string? link)
    {
        var plain = new StringBuilder();
        void Flush() { p.Add(plain.ToString(), f, link); plain.Clear(); }
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\\' && i + 1 < text.Length && "\\`*_{}[]()#+-.!|~>".Contains(text[i + 1])) { plain.Append(text[++i]); continue; }
            if (c == '`')
            {
                int n = Count(text, i, '`');
                int end = text.IndexOf(new string('`', n), i + n, StringComparison.Ordinal);
                if (end > 0)
                {
                    Flush();
                    var code = text[(i + n)..end];
                    if (code.Length > 2 && code[0] == ' ' && code[^1] == ' ') code = code[1..^1];
                    p.Add(code, f with { Font = TextFormat.CodeFont }, link);
                    i = end + n - 1;
                    continue;
                }
            }
            if (c is '*' or '_' or '~')
            {
                int n = Math.Min(3, Count(text, i, c));
                // An underscore inside a word (snake_case) is only an underscore
                bool opens = i + n < text.Length && !char.IsWhiteSpace(text[i + n]) && (c != '_' || i == 0 || !char.IsLetterOrDigit(text[i - 1])) && (c != '~' || n == 2);
                int end = opens ? Closing(text, i + n, c, n) : -1;
                if (end > 0)
                {
                    Flush();
                    Inlines(p, text[(i + n)..end], c == '~' ? f with { Strike = true } : f with { Bold = f.Bold || n >= 2, Italic = f.Italic || n is 1 or 3 }, link);
                    i = end + n - 1;
                    continue;
                }
                plain.Append(c, n);
                i += n - 1;
                continue;
            }
            if (link == null && c == '[' && Link().Match(text, i) is { Success: true } m)
            {
                Flush();
                Inlines(p, m.Groups["text"].Value, f, m.Groups["to"].Value);
                i += m.Length - 1;
                continue;
            }
            if (link == null && c is 'h' or 'H' && (i == 0 || !char.IsLetterOrDigit(text[i - 1])) && Address().Match(text, i) is { Success: true } a)
            {
                Flush();
                var to = a.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')', '*', '_');
                p.Add(to, f, to);
                i += to.Length - 1;
                continue;
            }
            if (c == '<' && string.Compare(text, i, "<br>", 0, 4, StringComparison.OrdinalIgnoreCase) == 0) { Flush(); p.Inlines.Add(new BreakInline()); i += 3; continue; }
            plain.Append(c);
        }
        Flush();
    }

    private static int Count(string text, int i, char c)
    {
        int n = 0;
        while (i + n < text.Length && text[i + n] == c) n++;
        return n;
    }

    private static int Closing(string text, int from, char c, int n)
    {
        for (int i = from; i < text.Length; i++)
        {
            if (text[i] == '\\') { i++; continue; }
            if (text[i] == '`' && text.IndexOf('`', i + 1) is > 0 and var skip) { i = skip; continue; }
            if (text[i] != c) continue;
            int run = Count(text, i, c);
            if ((run == n || run == 3) && run >= n && i > from && !char.IsWhiteSpace(text[i - 1]) && (c != '_' || i + run >= text.Length || !char.IsLetterOrDigit(text[i + run])))
                return i + (run - n);
            i += run - 1;
        }
        return -1;
    }
}
