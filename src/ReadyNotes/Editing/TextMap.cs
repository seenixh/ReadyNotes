using System.Text;
using System.Windows;
using System.Windows.Documents;

namespace ReadyNotes.Editing;

/// <summary>The text of a document as one string, that knows where in the document each character is.</summary>
public sealed class TextMap
{
    private readonly List<(int At, int Length, TextPointer Start)> _runs = [];

    public string Text { get; }

    public TextMap(FlowDocument doc)
    {
        var text = new StringBuilder();
        for (var p = doc.ContentStart; p != null && p.CompareTo(doc.ContentEnd) < 0; p = p.GetNextContextPosition(LogicalDirection.Forward))
            switch (p.GetPointerContext(LogicalDirection.Forward))
            {
                case TextPointerContext.Text:
                    var run = p.GetTextInRun(LogicalDirection.Forward);
                    _runs.Add((text.Length, run.Length, p));
                    text.Append(run);
                    break;
                case TextPointerContext.EmbeddedElement: text.Append('\uFFFC'); break;
                case TextPointerContext.ElementEnd when p.Parent is Paragraph or LineBreak: text.Append('\n'); break;
            }
        Text = text.ToString();
    }

    /// <summary>The place before the character at this index, or after the one before it.</summary>
    public TextPointer? At(int index, bool end)
    {
        int low = 0, high = _runs.Count - 1;
        while (low <= high)
        {
            int middle = (low + high) / 2;
            var (at, length, start) = _runs[middle];
            if (end ? index <= at : index < at) high = middle - 1;
            else if (end ? index > at + length : index >= at + length) low = middle + 1;
            else return start.GetPositionAtOffset(index - at, end ? LogicalDirection.Backward : LogicalDirection.Forward);
        }
        return null;
    }

    public static List<(int At, int Length)> Find(string text, string what, bool matchCase, bool wholeWord)
    {
        var found = new List<(int, int)>();
        if (what.Length == 0) return found;
        var how = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        for (int at = text.IndexOf(what, how); at >= 0; at = at < text.Length ? text.IndexOf(what, at, how) : -1)
        {
            if (!wholeWord || (at == 0 || !IsWord(text[at - 1]) || !IsWord(what[0])) && (at + what.Length >= text.Length || !IsWord(text[at + what.Length]) || !IsWord(what[^1])))
            {
                found.Add((at, what.Length));
                at += what.Length;
            }
            else at++;
        }
        return found;
    }

    private static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_';
}

/// <summary>Draws the matches of a search over the text, without changing the note.</summary>
public sealed class FindLayer : FrameworkElement
{
    private List<(TextPointer Start, TextPointer End)> _matches = [];
    private int _current = -1;

    public NoteEditor? Editor { get; set; }

    public FindLayer()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    public void Show(List<(TextPointer, TextPointer)> matches, int current)
    {
        _matches = matches;
        _current = current;
        InvalidateVisual();
    }

    public bool IsShowing => _matches.Count > 0;

    protected override void OnRender(System.Windows.Media.DrawingContext d)
    {
        if (Editor == null || _matches.Count == 0 || TryFindResource("Note.Found") is not System.Windows.Media.Brush brush || TryFindResource("Note.FoundNow") is not System.Windows.Media.Brush now) return;
        var top = Editor.GetPositionFromPoint(new Point(0, 0), true);
        var bottom = Editor.GetPositionFromPoint(new Point(ActualWidth, ActualHeight), true);
        if (top == null || bottom == null) return;
        // The matches lie in order: start at the first that can be seen
        int low = 0, high = _matches.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (_matches[middle].End.CompareTo(top) < 0) low = middle + 1; else high = middle;
        }
        for (int i = low; i < _matches.Count && _matches[i].Start.CompareTo(bottom) <= 0; i++)
            foreach (var r in Rects(_matches[i].Start, _matches[i].End)) d.DrawRoundedRectangle(i == _current ? now : brush, null, r, 2, 2);
    }

    private IEnumerable<Rect> Rects(TextPointer start, TextPointer end)
    {
        Rect? line = null;
        for (var p = start; p != null; p = p.GetNextInsertionPosition(LogicalDirection.Forward))
        {
            bool last = p.CompareTo(end) >= 0;
            var r = (last ? end : p).GetCharacterRect(last ? LogicalDirection.Backward : LogicalDirection.Forward);
            if (r.IsEmpty) { if (last) break; continue; }
            if (line is { } l && Math.Abs(l.Top - r.Top) < 1) line = Rect.Union(l, r);
            else { if (line is { Width: > 0 } done) yield return done; line = r; }
            if (last) break;
        }
        if (line is { Width: > 0 } rest) yield return rest;
    }
}
