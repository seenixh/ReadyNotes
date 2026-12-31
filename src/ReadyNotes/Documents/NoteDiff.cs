using System.Globalization;
using System.Text;

namespace ReadyNotes.Documents;

/// <summary>A line of a note for comparing: what it says, and everything about how it looks in one word.</summary>
public sealed record DiffLine(string Text, string Look = "");

public enum DiffKind { Same, Look, Changed, Left, Right }

/// <summary>
/// Two lines beside each other: equal, looking different, with other words, or only on one side. A side that has none is -1.
/// The marks say which parts of the words are different.
/// </summary>
public sealed record DiffRow(DiffKind Kind, int Left, int Right, IReadOnlyList<(int At, int Length)> LeftMarks, IReadOnlyList<(int At, int Length)> RightMarks);

public sealed record DiffOptions(bool IgnoreCase = false, bool IgnoreSpaces = false, bool IgnoreLook = false);

/// <summary>Finds what is different between two notes: first which lines, and then which words in them.</summary>
public static class NoteDiff
{
    private const long MostCells = 4_000_000;
    private const int MostPaired = 160;
    private const double Alike = 0.45;
    private static readonly IReadOnlyList<(int, int)> None = [];

    // ---- The lines of a note ----------------------------------------------------------------------------------------------

    public static List<DiffLine> Lines(NoteDoc doc)
    {
        var lines = Lines(doc.Blocks).ToList();
        foreach (var s in doc.Stamps.Where(s => s.IsPicture)) { lines.Add(new DiffLine("[Picture]", PictureLook(s.Pieces))); lines.AddRange(s.Texts.SelectMany(Split).Select(t => new DiffLine(t))); }
        foreach (var s in doc.StickiesInOrder) lines.AddRange(Split(s.Text.Trim()).Select((t, n) => new DiffLine((n == 0 ? "Post-it: " : "") + t)));
        return lines;
    }

    private static IEnumerable<DiffLine> Lines(IEnumerable<NoteBlock> blocks)
    {
        foreach (var block in blocks)
            switch (block)
            {
                case Para { Kind: ParaKind.Rule }: yield return new DiffLine("──────────", "Rule"); break;
                case Para p: foreach (var line in Lines(p)) yield return line; break;
                case ListBlock l:
                    int number = l.Start;
                    foreach (var item in l.Items)
                    {
                        var marker = l.IsNumbered ? PlainText.Number(l.Marker, number) + ". " : l.Marker == ListMarker.None ? "" : "• ";
                        number++;
                        bool first = true;
                        foreach (var line in Lines(item)) { yield return line with { Text = (first ? marker : new string(' ', marker.Length)) + line.Text, Look = l.Marker + " " + line.Look }; first = false; }
                        if (first) yield return new DiffLine(marker, l.Marker.ToString());
                    }
                    break;
                case TableBlock t:
                    foreach (var row in t.Rows)
                    {
                        var cells = row.Select(c => (Cell: c, Lines: Lines(c.Blocks).ToList())).ToList();
                        yield return new DiffLine(string.Join("  |  ", cells.Select(c => string.Join(" ", c.Lines.Select(l => l.Text)))),
                            string.Join("|", cells.Select(c => $"{c.Cell.Fill} {c.Cell.Align} {c.Cell.ColumnSpan}x{c.Cell.RowSpan} {string.Join(";", c.Lines.Select(l => l.Look))}")) + (row == t.Rows[0] ? t.Look : ""));
                    }
                    break;
                case SpaceBlock s:
                    int pictures = s.Space.Items.Count(i => i.Kind == SpaceKind.Picture);
                    yield return new DiffLine(pictures switch { 0 => "[Picture space]", 1 => "[Picture space with a picture]", _ => $"[Picture space with {pictures} pictures]" }, s.Space.Fill + PictureLook(s.Space.Items));
                    foreach (var one in s.Space.Texts) foreach (var line in Split(one.Text.Trim())) yield return new DiffLine(line);
                    break;
            }
    }

    // Where things lie and how large they are, to whole points: the words on them have lines of their own
    private static string PictureLook(IEnumerable<SpaceItem> items) => string.Join(";", items.Select(i => (i with { Text = "", X = Math.Round(i.X), Y = Math.Round(i.Y), Width = Math.Round(i.Width), Height = i.Kind == SpaceKind.Text ? 0 : Math.Round(i.Height), Angle = Math.Round(i.Angle) }).ToString()));

    private static string[] Split(string text) => text.Replace("\r", "").Split('\n');

    private static IEnumerable<DiffLine> Lines(Para p)
    {
        var (text, look) = (new StringBuilder(), new StringBuilder());
        var about = $"{p.Kind} {p.Align} {p.Indent.ToString("0.#", CultureInfo.InvariantCulture)} ";
        string? last = null;
        int from = 0;
        void Close() { if (last != null && text.Length > from) look.Append(text.Length - from).Append(last); (last, from) = (null, text.Length); }
        DiffLine Line() { Close(); var made = new DiffLine(text.ToString(), about + look); text.Clear(); look.Clear(); from = 0; return made; }
        foreach (var i in p.Inlines)
            switch (i)
            {
                case BreakInline: yield return Line(); break;
                case TextInline t:
                    var now = $"{t.Format}{t.Link}";
                    if (now != last) { Close(); last = now; }
                    text.Append(t.Text);
                    break;
                case ImageInline m: Close(); last = $"{m.Id} {m.Width:0}"; text.Append("[Picture]"); break;
            }
        yield return Line();
    }

    // ---- Which lines --------------------------------------------------------------------------------------------------------

    public static List<DiffRow> Compare(IReadOnlyList<DiffLine> left, IReadOnlyList<DiffLine> right, DiffOptions? options = null)
    {
        var o = options ?? new DiffOptions();
        var numbers = new Dictionary<string, int>();
        int Number(string text) => numbers.TryGetValue(Plain(text, o), out var n) ? n : numbers[Plain(text, o)] = numbers.Count;
        var (a, b) = (left.Select(l => Number(l.Text)).ToArray(), right.Select(l => Number(l.Text)).ToArray());
        var rows = new List<DiffRow>();
        int i = 0, j = 0;
        foreach (var (x, y) in Equal(a, b).Append((a.Length, b.Length)))
        {
            Different(left, right, i, x, j, y, o, rows);
            if (x < a.Length) rows.Add(new DiffRow(!o.IgnoreLook && left[x].Text == right[y].Text && left[x].Look != right[y].Look ? DiffKind.Look : DiffKind.Same, x, y, None, None));
            (i, j) = (x + 1, y + 1);
        }
        return rows;
    }

    private static string Plain(string text, DiffOptions o)
    {
        if (o.IgnoreSpaces) text = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return o.IgnoreCase ? text.ToUpper(CultureInfo.CurrentCulture) : text;
    }

    // Lines between two equal ones: those that are much alike come beside each other
    private static void Different(IReadOnlyList<DiffLine> left, IReadOnlyList<DiffLine> right, int i, int toI, int j, int toJ, DiffOptions o, List<DiffRow> rows)
    {
        foreach (var (x, y) in Pairs(left, right, i, toI, j, toJ, o).Append((toI, toJ)))
        {
            for (; i < x; i++) rows.Add(new DiffRow(DiffKind.Left, i, -1, None, None));
            for (; j < y; j++) rows.Add(new DiffRow(DiffKind.Right, -1, j, None, None));
            if (x == toI) break;
            var (l, r) = Words(left[x].Text, right[y].Text, o);
            rows.Add(new DiffRow(DiffKind.Changed, x, y, l, r));
            (i, j) = (x + 1, y + 1);
        }
    }

    private static List<(int, int)> Pairs(IReadOnlyList<DiffLine> left, IReadOnlyList<DiffLine> right, int i, int toI, int j, int toJ, DiffOptions o)
    {
        int n = toI - i, m = toJ - j;
        var pairs = new List<(int, int)>();
        if (n == 0 || m == 0) return pairs;
        if (n > MostPaired || m > MostPaired)
        {
            // Too many to try all with all: only those at the same place
            for (int k = 0; k < Math.Min(n, m); k++) if (Likeness(Bag(left[i + k].Text, o), Bag(right[j + k].Text, o)) >= Alike) pairs.Add((i + k, j + k));
            return pairs;
        }
        var (a, b) = (Enumerable.Range(i, n).Select(k => Bag(left[k].Text, o)).ToArray(), Enumerable.Range(j, m).Select(k => Bag(right[k].Text, o)).ToArray());
        var (like, best) = (new double[n, m], new double[n + 1, m + 1]);
        for (int x = n - 1; x >= 0; x--)
            for (int y = m - 1; y >= 0; y--)
            {
                // One line instead of another one is that line changed, also when little of it was left
                double l = like[x, y] = Likeness(a[x], b[y]) is var is_ && is_ >= Alike || n == 1 && m == 1 && is_ > 0.2 ? is_ : 0;
                best[x, y] = Math.Max(l > 0 ? l + best[x + 1, y + 1] : 0, Math.Max(best[x + 1, y], best[x, y + 1]));
            }
        for (int x = 0, y = 0; x < n && y < m;)
            if (like[x, y] > 0 && best[x, y] == like[x, y] + best[x + 1, y + 1]) pairs.Add((i + x++, j + y++));
            else if (best[x, y] == best[x + 1, y]) x++;
            else y++;
        return pairs;
    }

    // How often each two letters stand beside each other, and each word: that finds a line again of which some words were changed
    private static (Dictionary<int, int> Twos, Dictionary<string, int> Words) Bag(string text, DiffOptions o)
    {
        var (twos, words) = (new Dictionary<int, int>(), new Dictionary<string, int>());
        text = Plain(text, o with { IgnoreSpaces = true });
        if (text.Length > 2000) text = text[..2000];
        for (int k = 0; k < text.Length; k++) { int two = text[k] << 16 | (k + 1 < text.Length ? text[k + 1] : 0); twos[two] = twos.GetValueOrDefault(two) + 1; }
        foreach (var (at, length) in Parts(text)) if (char.IsLetterOrDigit(text[at])) { var word = text.Substring(at, length); words[word] = words.GetValueOrDefault(word) + 1; }
        return (twos, words);
    }

    private static double Likeness((Dictionary<int, int> Twos, Dictionary<string, int> Words) a, (Dictionary<int, int> Twos, Dictionary<string, int> Words) b) =>
        a.Twos.Count == 0 && b.Twos.Count == 0 ? 1 : Math.Max(Shared(a.Twos, b.Twos), Shared(a.Words, b.Words));

    private static double Shared<T>(Dictionary<T, int> a, Dictionary<T, int> b) where T : notnull =>
        a.Count == 0 || b.Count == 0 ? 0 : 2.0 * a.Sum(p => Math.Min(p.Value, b.GetValueOrDefault(p.Key))) / (a.Values.Sum() + b.Values.Sum());

    // ---- Which words --------------------------------------------------------------------------------------------------------

    /// <summary>The parts of two lines that are different, on each side.</summary>
    public static (IReadOnlyList<(int At, int Length)> Left, IReadOnlyList<(int At, int Length)> Right) Words(string left, string right, DiffOptions? options = null)
    {
        var o = options ?? new DiffOptions();
        var (a, b) = (Parts(left), Parts(right));
        var numbers = new Dictionary<string, int>();
        int[] Numbers(string text, List<(int At, int Length)> parts) => [.. parts.Select(p =>
        {
            var word = text.Substring(p.At, p.Length);
            word = o.IgnoreSpaces && string.IsNullOrWhiteSpace(word) ? " " : Plain(word, o with { IgnoreSpaces = false });
            return numbers.TryGetValue(word, out var n) ? n : numbers[word] = numbers.Count;
        })];
        var equal = Equal(Numbers(left, a), Numbers(right, b));
        return (Rest(left, a, [.. equal.Select(e => e.Item1)], o), Rest(right, b, [.. equal.Select(e => e.Item2)], o));
    }

    // Words, each space or sign by itself, and signs of languages without spaces one by one
    private static List<(int At, int Length)> Parts(string text)
    {
        var parts = new List<(int, int)>();
        for (int i = 0; i < text.Length;)
        {
            int from = i++;
            if (char.IsHighSurrogate(text[from]) && i < text.Length) i++;
            else if (char.IsWhiteSpace(text[from])) while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
            else if (InWord(text[from])) while (i < text.Length && InWord(text[i])) i++;
            parts.Add((from, i - from));
        }
        return parts;
        static bool InWord(char c) => (char.IsLetterOrDigit(c) || c == '_' || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark) && c < 0x2E80;
    }

    // What isn't equal, with parts that have only a space between them as one
    private static List<(int At, int Length)> Rest(string text, List<(int At, int Length)> parts, HashSet<int> equal, DiffOptions o)
    {
        var rest = new List<(int At, int Length)>();
        for (int k = 0; k < parts.Count; k++)
        {
            var (at, length) = parts[k];
            if (equal.Contains(k) || o.IgnoreSpaces && string.IsNullOrWhiteSpace(text.Substring(at, length))) continue;
            if (rest.Count > 0 && rest[^1] is var last && last.At + last.Length is var end && string.IsNullOrWhiteSpace(text[end..at])) rest[^1] = (last.At, at + length - last.At);
            else rest.Add((at, length));
        }
        return rest;
    }

    // ---- What two rows of numbers have in common ----------------------------------------------------------------------------

    /// <summary>Which ones are equal, in their order: as many as can be found without looking at everything against everything in long ones.</summary>
    internal static List<(int, int)> Equal(int[] a, int[] b)
    {
        var equal = new List<(int, int)>();
        var parts = new Stack<(int From, int To, int FromB, int ToB)>();
        parts.Push((0, a.Length, 0, b.Length));
        while (parts.Count > 0)
        {
            var (i, toI, j, toJ) = parts.Pop();
            for (; i < toI && j < toJ && a[i] == b[j]; i++, j++) equal.Add((i, j));
            for (; i < toI && j < toJ && a[toI - 1] == b[toJ - 1]; toI--, toJ--) equal.Add((toI - 1, toJ - 1));
            if (i == toI || j == toJ) continue;
            if ((long)(toI - i) * (toJ - j) <= MostCells / 16) { Common(a, b, i, toI, j, toJ, equal); continue; }
            var anchors = Anchors(a, b, i, toI, j, toJ);
            if (anchors.Count == 0) { if ((long)(toI - i) * (toJ - j) <= MostCells * 4) Common(a, b, i, toI, j, toJ, equal); continue; }
            foreach (var (x, y) in anchors)
            {
                equal.Add((x, y));
                parts.Push((i, x, j, y));
                (i, j) = (x + 1, y + 1);
            }
            parts.Push((i, toI, j, toJ));
        }
        equal.Sort();
        return equal;
    }

    // Those that are there once on each side, as many as are in the same order
    private static List<(int, int)> Anchors(int[] a, int[] b, int i, int toI, int j, int toJ)
    {
        var places = new Dictionary<int, (int A, int B)>(); // -1 not there, -2 more than once
        for (int x = i; x < toI; x++) places[a[x]] = places.ContainsKey(a[x]) ? (-2, -1) : (x, -1);
        for (int y = j; y < toJ; y++) if (places.TryGetValue(b[y], out var p)) places[b[y]] = (p.A, p.B == -1 ? y : -2);
        var both = places.Values.Where(p => p is { A: >= 0, B: >= 0 }).OrderBy(p => p.A).ToList();
        // The longest way through them that goes up on both sides
        var (ends, before) = (new List<int>(), new int[both.Count]);
        for (int k = 0; k < both.Count; k++)
        {
            int low = 0, high = ends.Count;
            while (low < high) { int mid = (low + high) / 2; if (both[ends[mid]].B < both[k].B) low = mid + 1; else high = mid; }
            before[k] = low > 0 ? ends[low - 1] : -1;
            if (low == ends.Count) ends.Add(k); else ends[low] = k;
        }
        var way = new List<(int, int)>();
        for (int k = ends.Count > 0 ? ends[^1] : -1; k >= 0; k = before[k]) way.Add(both[k]);
        way.Reverse();
        return way;
    }

    private static void Common(int[] a, int[] b, int i, int toI, int j, int toJ, List<(int, int)> equal)
    {
        int n = toI - i, m = toJ - j;
        var best = new ushort[(n + 1) * (m + 1)];
        int At(int x, int y) => x * (m + 1) + y;
        for (int x = n - 1; x >= 0; x--)
            for (int y = m - 1; y >= 0; y--)
                best[At(x, y)] = a[i + x] == b[j + y] ? (ushort)Math.Min(ushort.MaxValue, best[At(x + 1, y + 1)] + 1) : Math.Max(best[At(x + 1, y)], best[At(x, y + 1)]);
        for (int x = 0, y = 0; x < n && y < m;)
            if (a[i + x] == b[j + y]) equal.Add((i + x++, j + y++));
            else if (best[At(x + 1, y)] >= best[At(x, y + 1)]) x++;
            else y++;
    }
}
