using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

/// <summary>A sticker on the note that is open, at a place in its text, so that it goes along with that. It never changes: a change makes another one with the same name.</summary>
public sealed class PlacedStamp
{
    internal PlacedStamp(Stamp look, TextPointer place) => (Look, Place) = (look, place);

    /// <summary>What it looks like and where it is, seen from its place in the text. The numbers of that place are out of date.</summary>
    public Stamp Look { get; }
    public string Id => Look.Id;
    internal TextPointer Place { get; set; }
}

// The stickers stamped over the text. They aren't part of it; the layer above the editor shows them. Each change to them is one step to undo.
public sealed partial class NoteEditor
{
    private const string StampKey = "+"; // before the name of a sticker among the places of marks

    private List<PlacedStamp> _stamps = [];
    private bool _stampsTurned; // undo or redo changed them, and their places are being found

    /// <summary>The stickers over the text; the last one lies on top.</summary>
    public IReadOnlyList<PlacedStamp> Stamps => _stamps;

    /// <summary>There are others now, or they are elsewhere or look different.</summary>
    public event Action? StampsChanged;

    // ---- In and out ---------------------------------------------------------------------------------------------------

    private void LoadStamps(NoteDoc doc)
    {
        if (_stamps.Count == 0 && doc.Stamps.Count == 0) return;
        _stamps = Placed(doc.Stamps);
        StampsChanged?.Invoke();
    }

    private List<PlacedStamp> Placed(List<Stamp> from)
    {
        if (from.Count == 0) return [];
        var paragraphs = AllParagraphs().ToList();
        return [.. from.Select(s => new PlacedStamp(s, PlaceAt(paragraphs, s.Paragraph, s.At)))];
    }

    private void ReadStamps(NoteDoc into)
    {
        if (_stamps.Count == 0) return;
        var numbers = NumbersOf(AllParagraphs());
        foreach (var s in _stamps)
        {
            var (paragraph, at) = PlaceOf(s.Place, numbers);
            into.Stamps.Add(s.Look with { Paragraph = paragraph, At = at });
        }
    }

    // ---- Where they are -----------------------------------------------------------------------------------------------

    // Where the text starts on the left, in the editor
    private double TextLeft => NumbersWidth + (Document.PagePadding.Left - HorizontalOffset) * Zoom;

    /// <summary>Where a sticker is in the editor now, before it is turned, or null as long as its words aren't laid out. All of it stays on the paper, also when there is less of that than before.</summary>
    public Rect? BoxOf(PlacedStamp s)
    {
        var line = s.Place.GetCharacterRect(s.Place.LogicalDirection);
        if (line.IsEmpty || !(ViewportWidth > 0 && ViewportHeight > 0)) return null;
        var look = s.Look;
        double x = ((look.ByWord ? line.X : TextLeft) - NumbersWidth) / Zoom + HorizontalOffset + look.X, y = line.Top / Zoom + VerticalOffset + look.Below;
        var on = OnPaper(new Rect(x, y, look.Width, look.Height), look.Angle);
        return new Rect(NumbersWidth + (on.X - HorizontalOffset) * Zoom, (on.Y - VerticalOffset) * Zoom, on.Width * Zoom, on.Height * Zoom);
    }

    // Moved so that nothing of it is beside the paper
    private Rect OnPaper(Rect box, double angle)
    {
        double across = Math.Max(ExtentWidth, ViewportWidth), down = Math.Max(ExtentHeight, ViewportHeight);
        var all = Turned(box, angle);
        box.Offset(Math.Clamp(all.X, 0, Math.Max(0, across - all.Width)) - all.X, Math.Clamp(all.Y, 0, Math.Max(0, down - all.Height)) - all.Y);
        return box;
    }

    private static Rect Turned(Rect box, double angle) => new SpaceItem { Kind = SpaceKind.Sticker, X = box.X, Y = box.Y, Width = box.Width, Height = box.Height, Angle = angle }.Bounds;

    // Puts a sticker with this look at a box in the editor. On a word it holds on to that; else, and in a table to its cell, to the line behind its middle.
    private PlacedStamp? Hold(Stamp look, Rect box)
    {
        var middle = new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
        var over = GetPositionFromPoint(middle, false);
        bool word = over?.Paragraph != null;
        TextPointer? at;
        if (word) at = StartOfWord(over!);
        else
        {
            at = GetPositionFromPoint(new Point(Math.Max(middle.X, NumbersWidth + 2), middle.Y), true);
            if (at == null) return null;
            at = at.GetLineStartPosition(0) ?? at;
            if (at.Paragraph == null) at = NearestLine(at) ?? at; // beside a picture space
            word = InCell(at.Paragraph);
        }
        at = Settled(at);
        var line = at.GetCharacterRect(at.LogicalDirection);
        if (line.IsEmpty) return null;
        return new PlacedStamp(look with { ByWord = word, X = (box.X - (word ? line.X : TextLeft)) / Zoom, Below = (box.Y - line.Top) / Zoom, Width = box.Width / Zoom, Height = box.Height / Zoom }, at);
    }

    private static TextPointer StartOfWord(TextPointer at)
    {
        var before = at.GetTextInRun(LogicalDirection.Backward);
        int letters = 0;
        while (letters < before.Length && !char.IsWhiteSpace(before[^(letters + 1)])) letters++;
        return letters == 0 ? at : at.GetPositionAtOffset(-letters) ?? at;
    }

    private TextPointer? NearestLine(TextPointer at)
    {
        Paragraph? above = null;
        foreach (var p in AllParagraphs())
        {
            if (p.ContentStart.CompareTo(at) >= 0) return p.ContentStart;
            above = p;
        }
        return above?.ContentEnd;
    }

    // ---- What can be done with them -----------------------------------------------------------------------------------

    /// <summary>Stamps a sticker with its middle at a point in the editor: in the picture space that is there, or else over the text.</summary>
    /// <param name="size">How large it is, seen from how it was drawn.</param>
    /// <returns>Whether it could be put there.</returns>
    public bool Stamp(string name, Point at, double size)
    {
        if (IsReadOnly || Stickers.Of(name) is not { } sticker) return false;
        UpdateLayout();
        var box = BoxFor(sticker, at, size);
        if (SpaceAt(at) is { } space) return StampIn(space, name, at, size * sticker.Size.Width, size * sticker.Size.Height);
        if (Hold(new Stamp { Name = name }, box) is not { } made) return false;
        SetStamps([.. _stamps, made], made, at);
        return true;
    }

    /// <summary>Where a sticker would go that is stamped here: as close as it can be with all of it on the paper.</summary>
    public Rect BoxFor(Sticker sticker, Point at, double size)
    {
        double width = Math.Min(sticker.Size.Width * size, Math.Max(8, Math.Max(ExtentWidth, ViewportWidth))), height = width * sticker.Size.Height / sticker.Size.Width;
        var on = OnPaper(new Rect((at.X - NumbersWidth) / Zoom + HorizontalOffset - width / 2, at.Y / Zoom + VerticalOffset - height / 2, width, height), 0);
        return new Rect(NumbersWidth + (on.X - HorizontalOffset) * Zoom, (on.Y - VerticalOffset) * Zoom, on.Width * Zoom, on.Height * Zoom);
    }

    /// <summary>The picture space at a point in the editor.</summary>
    internal SpaceView? SpaceAt(Point at) => Spaces.FirstOrDefault(s => s.IsDescendantOf(this) && new Rect(s.RenderSize).Contains(TranslatePoint(at, s)));

    // In a picture space it is a piece like the others there, so it stays with the pictures
    private bool StampIn(SpaceView view, string name, Point at, double width, double height)
    {
        var p = TranslatePoint(at, view);
        double scale = view.Scale, room = view.Room;
        if (width > room) (width, height) = (room, height * room / width);
        p = new Point(p.X / scale, (p.Y - SpaceArt.Edge) / scale);
        var space = view.Space;
        double high = Math.Max(space.Height, Math.Ceiling(height));
        var item = new SpaceItem { Kind = SpaceKind.Sticker, Text = name, Width = width, Height = height, X = Math.Clamp(p.X - width / 2, 0, room - width), Y = Math.Clamp(p.Y - height / 2, 0, high - height) };
        space = space with { Items = [.. space.Items, item], Height = high };
        StayInSight(at);
        SetSpace(view, space with { Width = scale < 1 ? Math.Max(view.Space.Width, 1) : Math.Clamp(space.Reach, 0, room) });
        return true;
    }

    /// <summary>Moves a sticker, or gives it another size: to a box in the editor, before it is turned.</summary>
    public void PutStamp(PlacedStamp s, Rect box)
    {
        if (IsReadOnly || Hold(s.Look, box) is not { } next) return;
        SetStamps([.. _stamps.Select(o => o == s ? next : o)], next, new Point(box.X + box.Width / 2, box.Y + box.Height / 2));
    }

    /// <summary>Turns a sticker, or gives it another look, where it is.</summary>
    public void ChangeStamp(PlacedStamp s, Func<Stamp, Stamp> how)
    {
        if (IsReadOnly || how(s.Look) is var look && look == s.Look) return;
        var next = new PlacedStamp(look, s.Place);
        SetStamps([.. _stamps.Select(o => o == s ? next : o)], next, MiddleOf(s));
    }

    /// <summary>Stamps another one like it, a little beside it.</summary>
    public PlacedStamp? CopyStamp(PlacedStamp s)
    {
        if (IsReadOnly || BoxOf(s) is not { } box) return null;
        double away = 18 * Zoom, back = NumbersWidth + (Math.Max(ExtentWidth, ViewportWidth) - HorizontalOffset) * Zoom;
        box.Offset(box.Right + away > back ? -away : away, away);
        if (Hold(s.Look with { Id = Sticky.NewId() }, box) is not { } made) return null;
        SetStamps([.. _stamps, made], made, MiddleOf(s));
        return made;
    }

    public void RemoveStamp(PlacedStamp s) { if (!IsReadOnly) SetStamps([.. _stamps.Where(o => o != s)], s, MiddleOf(s)); }

    /// <summary>Lays a sticker on top of the others, or below them.</summary>
    public void LiftStamp(PlacedStamp s, bool front)
    {
        if (IsReadOnly || _stamps.Count < 2 || (front ? _stamps[^1] : _stamps[0]) == s) return;
        var others = _stamps.Where(o => o != s);
        SetStamps(front ? [.. others, s] : [s, .. others], s, MiddleOf(s));
    }

    private Point? MiddleOf(PlacedStamp s) => BoxOf(s) is { } b ? new Point(b.X + b.Width / 2, b.Y + b.Height / 2) : null;

    // One step to undo: the text box remembers it as a change to the line the sticker is at
    private void SetStamps(List<PlacedStamp> next, PlacedStamp changed, Point? at)
    {
        if (at is { } p) StayInSight(p);
        BeginChange();
        try
        {
            if ((changed.Place.Paragraph ?? AllParagraphs().FirstOrDefault()) is not { } on) Document.Blocks.Add(on = new Paragraph());
            Remember(on, [], [], (_stamps, next));
            _stamps = next;
        }
        finally { EndChange(); }
        StampsChanged?.Invoke();
    }

    // Undoing goes back to where the caret was. When that is out of sight it comes here, so that the note doesn't jump away then
    private void StayInSight(Point near)
    {
        var view = View;
        if (CaretPosition.GetCharacterRect(LogicalDirection.Forward) is { IsEmpty: false } caret && caret.Top >= view.Top && caret.Bottom <= view.Bottom && caret.X >= view.Left - 2 && caret.X <= view.Right + 2) return;
        if (GetPositionFromPoint(new Point(Math.Clamp(near.X, view.Left + 1, Math.Max(view.Left + 1, view.Right - 1)), Math.Clamp(near.Y, 1, Math.Max(1, view.Bottom - 1))), true) is not { } here) return;
        double down = VerticalOffset, across = HorizontalOffset;
        CaretPosition = here;
        if (VerticalOffset != down) ScrollToVerticalOffset(down);
        if (HorizontalOffset != across) ScrollToHorizontalOffset(across);
    }
}
