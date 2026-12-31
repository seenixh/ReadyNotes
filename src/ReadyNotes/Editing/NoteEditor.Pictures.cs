using System.Windows;
using System.Windows.Documents;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

// Pictures that are taken out of their picture space to lie anywhere on the note, like a sticker, and put into one again. Each is one step to undo.
public sealed partial class NoteEditor
{
    /// <summary>
    /// Takes pictures out of their space. They stay where they are seen, and can be moved anywhere from there. A space with
    /// nothing left in it goes.
    /// </summary>
    /// <param name="carries">What lies on a picture goes along. What hides something of it always does.</param>
    internal List<PlacedStamp> Detach(SpaceView view, IReadOnlyCollection<int> which, bool carries)
    {
        if (IsReadOnly || view.Block is not { } block || !view.IsDescendantOf(this)) return [];
        UpdateLayout();
        var (space, by, to) = (view.Space, view.Scale, view.TransformToAncestor(this));
        var gone = new HashSet<int>();
        var looks = new List<(Stamp Look, Rect Box)>();
        foreach (int n in which.Where(n => n >= 0 && n < space.Items.Count && space.Items[n].Kind == SpaceKind.Picture).Order())
        {
            var picture = space.Items[n];
            var on = Enumerable.Range(0, space.Items.Count).Where(i => space.HostOf(i) == n && (carries || space.Items[i].Hides || which.Contains(i))).ToList();
            gone.Add(n);
            gone.UnionWith(on);
            looks.Add((Documents.Stamp.Of(picture, on.Select(i => space.Items[i])), to.TransformBounds(new Rect(picture.X * by, picture.Y * by + SpaceArt.Edge, picture.Width * by, picture.Height * by))));
        }
        if (looks.Count == 0) return [];
        var left = space.Items.Where((_, i) => !gone.Contains(i)).ToList();
        bool ends = left.Count == 0;
        List<PlacedStamp> made;
        BeginChange();
        try
        {
            // What is below the space moves up when that goes, so then they hold on to the line above it
            made = ends ? HoldAbove(block, looks, to.Transform(default).Y) : [.. looks.Select(l => Hold(l.Look, l.Box)).OfType<PlacedStamp>()];
            if (made.Count < looks.Count) return [];
            SetStamps([.. _stamps, .. made], made[0], null);
            if (ends) RemoveSpace(view); else SetSpace(view, space with { Items = left });
        }
        finally { EndChange(); }
        UpdateLayout();
        return made;
    }

    private List<PlacedStamp> HoldAbove(BlockUIContainer block, List<(Stamp Look, Rect Box)> looks, double top)
    {
        var above = AllParagraphs().LastOrDefault(p => p.ContentStart.CompareTo(block.ContentStart) < 0);
        // Without a line above it the one below comes to where the space began
        var at = above != null ? above.ContentEnd : BesideSpace(SpaceView.In(block)!, below: true).ContentStart;
        at = Settled(at.GetLineStartPosition(0) ?? at);
        if (above != null) { if (at.GetCharacterRect(at.LogicalDirection) is { IsEmpty: false } line) top = line.Top; else return []; }
        return [.. looks.Select(l => new PlacedStamp(l.Look with { ByWord = false, X = (l.Box.X - TextLeft) / Zoom, Below = (l.Box.Y - top) / Zoom, Width = l.Box.Width / Zoom, Height = l.Box.Height / Zoom }, at))];
    }

    /// <summary>Puts a detached picture in a picture space, as near as it can be to where it is seen: all of it is in the space then, which gets higher when it has to.</summary>
    /// <param name="box">Where it is in the editor, before it is turned.</param>
    /// <returns>Which piece of the space it is now, or -1.</returns>
    internal int MergeInto(SpaceView view, PlacedStamp s, Rect box)
    {
        if (IsReadOnly || !s.Look.IsPicture || !_stamps.Contains(s) || view.Block == null || !view.IsDescendantOf(this)) return -1;
        UpdateLayout();
        double by = view.Scale, room = view.Room;
        var on = view.TransformToAncestor(this).Inverse!.TransformBounds(box);
        var space = view.Space;
        var items = Fitted(s.Look.All(new Rect(on.X / by, (on.Y - SpaceArt.Edge) / by, on.Width / by, on.Height / by)), room, space.Height);
        space = space with { Items = [.. space.Items, .. items], Height = Math.Clamp(Math.Max(space.Height, Math.Ceiling(items[0].Bounds.Bottom - 0.01)), Documents.Space.LeastHeight, Documents.Space.MostHeight) };
        int at = view.Space.Items.Count;
        BeginChange();
        try
        {
            SetStamps([.. _stamps.Where(o => o != s)], s, null);
            SetSpace(view, space with { Width = by < 1 ? Math.Max(space.Width, 1) : Math.Clamp(space.Reach, 0, room) });
        }
        finally { EndChange(); }
        UpdateLayout();
        return at;
    }

    // A picture and what lies on it, moved in from the sides, and made smaller when it is too wide
    private static IReadOnlyList<SpaceItem> Fitted(IReadOnlyList<SpaceItem> items, double room, double height)
    {
        var b = items[0].Bounds;
        if (b.Width > room) { items = [.. items.Select(i => i.Scaled(room / b.Width, items[0].Middle))]; b = items[0].Bounds; }
        double x = Math.Clamp(b.X, 0, Math.Max(0, room - b.Width)) - b.X, y = Math.Clamp(b.Y, 0, Math.Max(0, height)) - b.Y;
        return [.. items.Select(i => i.Moved(x, y))];
    }

    /// <summary>Makes a picture space of detached pictures, at the line of the last one of them. They stay as they lie to each other.</summary>
    internal SpaceView? SpaceOf(IReadOnlyList<(PlacedStamp Stamp, Rect Box)> pictures)
    {
        if (IsReadOnly || pictures.Count == 0 || pictures.Any(p => !p.Stamp.Look.IsPicture || !_stamps.Contains(p.Stamp))) return null;
        UpdateLayout();
        double room = TextWidth, left = Unwrapped ? NumbersWidth + Document.PagePadding.Left * Zoom : TextLeft;
        var parts = pictures.Select(p => p.Stamp.Look.All(new Rect((p.Box.X - left) / Zoom, p.Box.Y / Zoom, p.Box.Width / Zoom, p.Box.Height / Zoom))).ToList();
        var all = parts.Select(p => p[0].Bounds).Aggregate(Rect.Union);
        double by = Math.Min(1, room / all.Width);
        var from = new Point(all.X, all.Y);
        double x = Math.Clamp(all.X, 0, Math.Max(0, room - all.Width * by)) - all.X;
        var space = new Space { Items = [.. parts.SelectMany(p => p).Select(i => (by < 1 ? i.Scaled(by, from) : i).Moved(x, -all.Y))], Height = Math.Clamp(Math.Ceiling(all.Height * by - 0.01), Documents.Space.LeastHeight, Documents.Space.MostHeight) };
        SpaceView? made;
        BeginChange();
        try
        {
            // Above or below the line that it belongs to, whichever is nearer to where it is seen
            var under = pictures[^1].Stamp;
            if (under.Place.Paragraph is { } line)
            {
                double top = pictures.Min(p => p.Box.Top);
                var (start, end) = (line.ContentStart.GetCharacterRect(LogicalDirection.Forward), line.ContentEnd.GetCharacterRect(LogicalDirection.Backward));
                CaretPosition = !start.IsEmpty && !end.IsEmpty && Math.Abs(top - start.Top) < Math.Abs(top - end.Bottom) ? line.ContentStart : line.ContentEnd;
            }
            else CaretPosition = Document.ContentEnd;
            made = InsertSpace(space with { Width = Math.Clamp(space.Reach, 0, room) }, starts: false);
            // After that: the mark that undoes it is on a line that stays then
            SetStamps([.. _stamps.Where(o => pictures.All(p => p.Stamp != o))], under, null);
        }
        finally { EndChange(); }
        UpdateLayout();
        return made;
    }

    /// <summary>The picture space or other detached picture that a detached picture is over: where the mouse is, or else where they cover each other well.</summary>
    internal (SpaceView? Space, PlacedStamp? Stamp) Below(PlacedStamp s, Rect box, double angle, Point? at)
    {
        var mine = (s.Look with { Angle = angle }).In(box).Bounds;
        bool Covers(Rect other)
        {
            var both = Rect.Intersect(mine, other);
            return !both.IsEmpty && both.Width * both.Height >= 0.25 * Math.Min(mine.Width * mine.Height, other.Width * other.Height);
        }
        foreach (var o in _stamps.Where(o => o != s && o.Look.IsPicture).Reverse())
            if (BoxOf(o) is { } b && o.Look.In(b) is var there && (at is { } p && b.Contains(there.Inside(p)) || Covers(there.Bounds))) return (null, o);
        var spaces = Spaces.Where(v => v.IsDescendantOf(this) && v.IsVisible).ToList();
        if (at is { } mouse && SpaceAt(mouse) is { } under) return (under, null);
        return (spaces.FirstOrDefault(v => v.TransformToAncestor(this) is var to && v.Space.Items.Any(i => i.Kind == SpaceKind.Picture
            && Covers(to.TransformBounds(new Rect(i.Bounds.X * v.Scale, i.Bounds.Y * v.Scale + SpaceArt.Edge, i.Bounds.Width * v.Scale, i.Bounds.Height * v.Scale))))), null);
    }
}
