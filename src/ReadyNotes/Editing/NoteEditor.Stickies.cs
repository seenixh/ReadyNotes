using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

/// <summary>A post-it on the note that is open. The place it sticks at is one in the text, so it goes along with the words.</summary>
public sealed class StuckNote
{
    internal StuckNote(Sticky from, TextPointer place) => (Id, Text, Color, X, Below, Width, Height, Desk, Place) = (from.Id, from.Text, from.Color, from.X, from.Below, from.Width, from.Height, from.Desk, place);

    public string Id { get; }
    public string Text { get; internal set; }
    public string Color { get; internal set; }
    /// <summary>From the left edge of the paper; as all sizes here, at a zoom of 100%.</summary>
    public double X { get; internal set; }
    /// <summary>How far below the top of its line.</summary>
    public double Below { get; internal set; }
    public double Width { get; internal set; }
    public double Height { get; internal set; }
    /// <summary>Where it is on the desktop, if it was left there. The note doesn't show it then.</summary>
    public DeskPlace? Desk { get; internal set; }
    internal TextPointer Place { get; set; }

    public bool IsBlank => string.IsNullOrWhiteSpace(Text);

    internal Sticky Read(int paragraph, int at) => new() { Id = Id, Text = Text, Color = Color, X = X, Below = Below, Width = Width, Height = Height, Desk = Desk, Paragraph = paragraph, At = at };
}

// The post-its on the note. They aren't part of the text; the layer above the editor shows them.
public sealed partial class NoteEditor
{
    /// <summary>
    /// A step in the text that also took post-its away or brought others, or changed the stickers. The mark is on a line that
    /// came with it or was given it: when undoing takes the mark away, the post-its and the stickers change back.
    /// </summary>
    private sealed class Swap(string mark, Paragraph at, List<StuckNote> gone, List<StuckNote> come, (List<PlacedStamp> Before, List<PlacedStamp> After)? stamps)
    {
        public readonly string Mark = mark;
        public readonly List<StuckNote> Gone = gone, Come = come;
        public readonly (List<PlacedStamp> Before, List<PlacedStamp> After)? Stamps = stamps; // all of them, before and after
        public Paragraph? At = at; // null while it isn't in the text
    }

    private const string StuckKey = "*"; // before the name of a post-it among the places of marks

    private List<StuckNote> _stickies = [];
    private readonly List<Swap> _swaps = [];

    /// <summary>The post-its on the note; the last one lies on top.</summary>
    public IReadOnlyList<StuckNote> Stickies => _stickies;

    /// <summary>There are others now, or they lie in another order.</summary>
    public event Action? StickiesChanged;
    /// <summary>Something about one is different and has to be saved. True when it says something else, not only is elsewhere.</summary>
    public event Action<bool>? StickyEdited;
    /// <summary>Undoing put a post-it back that was added to the text (true), or doing it again took it away (false).</summary>
    public event Action<StuckNote, bool>? StickyBack;

    // ---- In and out ---------------------------------------------------------------------------------------------------

    private void LoadStickies(NoteDoc doc)
    {
        _swaps.Clear();
        if (_stickies.Count == 0 && doc.Stickies.Count == 0) return;
        _stickies = Stuck(doc.Stickies);
        StickiesChanged?.Invoke();
    }

    private List<StuckNote> Stuck(List<Sticky> from)
    {
        if (from.Count == 0) return [];
        var paragraphs = AllParagraphs().ToList();
        return from.Select(s => new StuckNote(s, PlaceAt(paragraphs, s.Paragraph, s.At))).ToList();
    }

    private TextPointer PlaceAt(List<Paragraph> paragraphs, int paragraph, int at) =>
        paragraphs.Count == 0 ? Document.ContentStart : Settled(paragraph < paragraphs.Count ? Places.At(paragraphs[paragraph], at) : paragraphs[^1].ContentStart);

    private void ReadStickies(NoteDoc into)
    {
        if (_stickies.Count == 0) return;
        var numbers = NumbersOf(AllParagraphs());
        foreach (var s in _stickies)
        {
            var (paragraph, at) = PlaceOf(s.Place, numbers);
            into.Stickies.Add(s.Read(paragraph, at));
        }
    }

    private static Dictionary<Paragraph, int> NumbersOf(IEnumerable<Paragraph> all)
    {
        var numbers = new Dictionary<Paragraph, int>();
        foreach (var p in all) numbers[p] = numbers.Count;
        return numbers;
    }

    private static (int Paragraph, int At) PlaceOf(TextPointer? place, Dictionary<Paragraph, int> numbers)
    {
        // Between two paragraphs, where the one it was in has gone
        if (place!.Paragraph == null) place = place.GetInsertionPosition(LogicalDirection.Forward);
        return place?.Paragraph is { } p && numbers.TryGetValue(p, out int n) ? (n, Places.OffsetOf(p, place)) : (0, 0);
    }

    // ---- Where they are -----------------------------------------------------------------------------------------------

    /// <summary>The part of the editor where the note can be seen, without the numbers and the scroll bars.</summary>
    public Rect View => new(NumbersWidth, 0, Math.Max(0, ViewportWidth * Zoom), Math.Max(0, ViewportHeight * Zoom));
    private double NumbersWidth => Numbers is { IsVisible: true } g ? g.ActualWidth : 0;

    /// <summary>Where a post-it is in the editor now, or null as long as its words aren't laid out. All of it stays on the paper, also when there is less of that than before.</summary>
    public Rect? BoxOf(StuckNote s)
    {
        var line = s.Place.GetCharacterRect(s.Place.LogicalDirection);
        if (line.IsEmpty || !(ViewportWidth > 0 && ViewportHeight > 0)) return null;
        double across = Math.Max(ExtentWidth, ViewportWidth), down = Math.Max(ExtentHeight, ViewportHeight);
        double width = Math.Min(s.Width, across), height = Math.Min(s.Height, down);
        double x = Math.Clamp(s.X, 0, across - width), y = Math.Clamp(line.Top / Zoom + VerticalOffset + s.Below, 0, down - height);
        return new Rect(NumbersWidth + (x - HorizontalOffset) * Zoom, (y - VerticalOffset) * Zoom, width * Zoom, height * Zoom);
    }

    /// <summary>Sticks a post-it with its upper left corner at a point in the editor.</summary>
    public void Stick(StuckNote s, Point corner)
    {
        if (!Hold(s, corner)) return;
        ForgetWhereItWas(s);
        StickyEdited?.Invoke(false);
    }

    private bool Hold(StuckNote s, Point corner)
    {
        // The line it is beside is the one behind its upper edge
        var at = GetPositionFromPoint(new Point(Math.Max(corner.X, NumbersWidth) + 4, corner.Y + 10 * Zoom), true);
        if (at == null) return false;
        at = Settled(at.GetLineStartPosition(0) ?? at);
        var line = at.GetCharacterRect(at.LogicalDirection);
        if (line.IsEmpty) return false;
        (s.Place, s.X, s.Below) = (at, Math.Max(0, (corner.X - NumbersWidth) / Zoom + HorizontalOffset), (corner.Y - line.Top) / Zoom);
        return true;
    }

    // Undoing something in the text moves a post-it back with its words, but not one that was stuck elsewhere since
    private void ForgetWhereItWas(StuckNote s)
    {
        foreach (var steps in new[] { _undoMarks, _redoMarks }) foreach (var step in steps) step?.Remove(StuckKey + s.Id);
        _marksNow = WhereMarksAre();
    }

    // ---- What can be done with them -----------------------------------------------------------------------------------

    /// <summary>Puts a new post-it on the note: at a point in the editor, or without one at the upper right of what can be seen.</summary>
    public StuckNote? AddSticky(string color, Point? at = null)
    {
        if (IsReadOnly) return null;
        UpdateLayout();
        var view = View;
        double width = Sticky.UsualWidth * Zoom, height = Sticky.UsualHeight * Zoom;
        Point Inside(Point p) => new(Math.Max(view.Left, Math.Min(p.X, view.Right - width)), Math.Max(0, Math.Min(p.Y, view.Bottom - height)));
        var corner = at ?? new Point(view.Right - width - 22 * Zoom, 14 * Zoom);
        corner = Inside(corner);
        // Not right on top of another one
        for (int i = 0; at == null && i < 12 && _stickies.Any(s => BoxOf(s) is { } b && Math.Abs(b.X - corner.X) < 14 && Math.Abs(b.Y - corner.Y) < 14); i++) corner = Inside(new Point(corner.X - 24, corner.Y + 26));
        var made = new StuckNote(new Sticky { Color = Sticky.ColorNamed(color) }, Document.ContentStart);
        if (!Hold(made, corner)) made.Place = Settled(Document.ContentStart);
        _stickies.Add(made);
        _marksNow = WhereMarksAre();
        StickiesChanged?.Invoke();
        StickyEdited?.Invoke(false);
        return made;
    }

    public void Say(StuckNote s, string text)
    {
        text = DocXml.Clean(text.Replace("\r\n", "\n").Replace('\r', '\n'));
        if (s.Text == text) return;
        s.Text = text;
        StickyEdited?.Invoke(true);
    }

    public void SetColor(StuckNote s, string color)
    {
        if (IsReadOnly || s.Color == color) return;
        s.Color = Sticky.ColorNamed(color);
        StickiesChanged?.Invoke();
        StickyEdited?.Invoke(false);
    }

    public void SetSize(StuckNote s, Size size)
    {
        (s.Width, s.Height) = (Math.Clamp(size.Width, Sticky.LeastWidth, Sticky.Most), Math.Clamp(size.Height, Sticky.LeastHeight, Sticky.Most));
        StickyEdited?.Invoke(false);
    }

    /// <summary>Puts a post-it on the desktop, moves it there, or with null brings it back to its place on the note.</summary>
    public void SetDesk(StuckNote s, DeskPlace? at)
    {
        if (s.Desk == at) return;
        bool changes = s.Desk == null != (at == null);
        s.Desk = at;
        if (changes) StickiesChanged?.Invoke();
        StickyEdited?.Invoke(false);
    }

    /// <summary>Lays a post-it on top of the others.</summary>
    public void BringToFront(StuckNote s)
    {
        if (IsReadOnly || _stickies.Count == 0 || _stickies[^1] == s || !_stickies.Remove(s)) return;
        _stickies.Add(s);
        StickiesChanged?.Invoke();
        StickyEdited?.Invoke(false);
    }

    /// <summary>Takes a post-it off the note, with what it says.</summary>
    public void RemoveSticky(StuckNote s)
    {
        if (IsReadOnly || !_stickies.Remove(s)) return;
        _marksNow = WhereMarksAre();
        StickiesChanged?.Invoke();
        StickyEdited?.Invoke(!s.IsBlank);
    }

    /// <summary>Whether there is nothing in the text itself.</summary>
    public bool IsTextBlank => Document.Blocks.Count == 0 || Document.Blocks.Count == 1 && Document.Blocks.FirstBlock is Paragraph p && p.Inlines.All(i => i is Run { Text.Length: 0 });

    /// <summary>Writes what a post-it says at the top of the note, with an empty line between that and the note's own text, and takes the post-it off. One step to undo.</summary>
    /// <returns>Whether there was something to write.</returns>
    public bool TakeIn(StuckNote s)
    {
        if (IsReadOnly || !_stickies.Contains(s)) return false;
        var lines = s.Text.Split('\n').Select(l => l.TrimEnd()).SkipWhile(l => l.Length == 0).Reverse().SkipWhile(l => l.Length == 0).Reverse().ToList();
        if (lines.Count == 0) { RemoveSticky(s); return false; }

        // What is being looked at further down stays where it is on the screen
        var seen = VerticalOffset > 1 ? GetPositionFromPoint(new Point(View.Left + 40, View.Height / 3), true) : null;
        double top = seen?.GetCharacterRect(LogicalDirection.Forward).Top ?? 0;

        bool blank = IsTextBlank;
        if (!blank && !(Document.Blocks.FirstBlock is Paragraph above && KindOf(above) == ParaKind.Text && above.Inlines.All(i => i is Run { Text.Length: 0 }))) lines.Add("");
        var made = new DocBuilder(_images, _look).Blocks(lines.Select(l => Para.Of(l)));
        BeginChange();
        try
        {
            var first = Document.Blocks.FirstBlock;
            foreach (var line in made) if (first == null) Document.Blocks.Add(line); else Document.Blocks.InsertBefore(first, line);
            if (blank && first != null) { CaretPosition = made[^1].ContentEnd; Document.Blocks.Remove(first); }
            Remember((Paragraph)made[0], [s], [], null);
            _stickies.Remove(s);
        }
        finally { EndChange(); }
        StickiesChanged?.Invoke();
        StickyEdited?.Invoke(true);

        if (seen == null) return true;
        UpdateLayout();
        if (seen.GetCharacterRect(LogicalDirection.Forward) is { IsEmpty: false } now) ScrollToVerticalOffset(VerticalOffset + (now.Top - top) / Zoom);
        return true;
    }

    /// <summary>Puts other post-its and stickers on the note, as a part of the change to the text that is being made.</summary>
    public void ReplaceStickies(NoteDoc doc)
    {
        if (_stickies.Count == 0 && doc.Stickies.Count == 0 && _stamps.Count == 0 && doc.Stamps.Count == 0) return;
        var (before, stamps) = (_stickies, _stamps);
        // What is on the desktop now stays there, whatever was there then
        _stickies = Stuck([.. doc.Stickies.Select(s => s with { Desk = before.FirstOrDefault(b => b.Id == s.Id)?.Desk })]);
        _stamps = Placed(doc.Stamps);
        if (AllParagraphs().FirstOrDefault() is { } first) Remember(first, before, [.. _stickies], (stamps, _stamps));
        StickiesChanged?.Invoke();
        StampsChanged?.Invoke();
    }

    private void Remember(Paragraph on, List<StuckNote> gone, List<StuckNote> come, (List<PlacedStamp>, List<PlacedStamp>)? stamps)
    {
        var swap = new Swap(Sticky.NewId(), on, gone, come, stamps);
        // Added to those of earlier steps: undoing puts back what was there before
        on.SetValue(NoteStyles.TakenInProperty, on.GetValue(NoteStyles.TakenInProperty) is string { Length: > 0 } others ? $"{others} {swap.Mark}" : swap.Mark);
        _swaps.Add(swap);
    }

    // Follows what undo and redo do to the lines that came with a change of the post-its
    private void FollowSwaps(UndoAction action)
    {
        if (action == UndoAction.Clear) _swaps.Clear();
        if (_swaps.Count == 0) return;
        if (action is not (UndoAction.Undo or UndoAction.Redo))
        {
            // Taken out by hand it is gone, and the post-it doesn't come back for that
            foreach (var s in _swaps) if (s.At != null && !s.At.ContentStart.IsInSameDocument(Document.ContentStart)) s.At = null;
            return;
        }
        var marked = new Dictionary<string, Paragraph>();
        foreach (var p in AllParagraphs()) if (p.GetValue(NoteStyles.TakenInProperty) is string marks) foreach (var mark in marks.Split(' ')) marked.TryAdd(mark, p);
        bool any = false, stamped = false;
        foreach (var s in action == UndoAction.Undo ? Enumerable.Reverse(_swaps) : _swaps)
        {
            var now = marked.GetValueOrDefault(s.Mark);
            bool back = action == UndoAction.Undo && s.At != null && now == null, again = action == UndoAction.Redo && s.At == null && now != null;
            s.At = now;
            if (!back && !again) continue;
            if (s.Stamps is { } stamps)
            {
                _stamps = back ? stamps.Before : stamps.After;
                foreach (var one in _stamps) if (!one.Place.IsInSameDocument(Document.ContentStart)) one.Place = Document.ContentStart;
                stamped = true;
            }
            if (s.Gone.Count == 0 && s.Come.Count == 0) continue;
            var (leave, enter) = back ? (s.Come, s.Gone) : (s.Gone, s.Come);
            _stickies.RemoveAll(leave.Contains);
            foreach (var one in enter.Where(e => !_stickies.Contains(e)))
            {
                if (!one.Place.IsInSameDocument(Document.ContentStart)) one.Place = Document.ContentStart;
                _stickies.Add(one);
            }
            if (s.Come.Count == 0) foreach (var one in s.Gone) StickyBack?.Invoke(one, back);
            any = true;
        }
        if (any) StickiesChanged?.Invoke();
        _stampsTurned |= stamped;
    }
}
