using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

// What the mouse does in a picture space, the frame and grips around what is picked, and the box words are written in
public sealed partial class SpaceLayer
{
    // ---- What is where ----------------------------------------------------------------------------------------------------

    /// <summary>The piece at a place in the space, the one on top first; -1 when there is none.</summary>
    internal int ItemAt(Point p)
    {
        double near = 6 / K;
        var items = Space.Items;
        for (int i = items.Count - 1; i >= 0; i--) if (IsOn(items[i], p, near)) return i;
        // In the middle of a shape that is only an outline: that shape, when nothing else is there
        for (int i = items.Count - 1; i >= 0; i--) if (!items[i].IsLine && !items[i].IsDrawn && items[i].Box.Contains(items[i].Inside(p))) return i;
        return -1;
    }

    private static bool IsOn(SpaceItem i, Point p, double near)
    {
        near = Math.Max(near, i.Thick / 2 + near / 2);
        if (i.IsLine)
        {
            Vector way = new(i.Width, i.Height), to = p - new Point(i.X, i.Y);
            double part = way.LengthSquared < 1e-6 ? 0 : Math.Clamp(to * way / way.LengthSquared, 0, 1);
            return (to - way * part).Length <= near;
        }
        var box = i.Box;
        var at = i.Inside(p);
        var wide = box;
        wide.Inflate(near, near);
        if (!wide.Contains(at)) return false;
        if (i.IsDrawn)
        {
            if (i.FlipX) at.X = 2 * i.Middle.X - at.X;
            if (i.FlipY) at.Y = 2 * i.Middle.Y - at.Y;
            return SpaceArt.Way(i).StrokeContains(new Pen(Brushes.Black, 2 * near), at);
        }
        if (i.Kind is SpaceKind.Picture or SpaceKind.Text || i.KeepsShape || i.Hides) return box.Contains(at);
        if (i.FlipX) at.X = 2 * i.Middle.X - at.X;
        if (i.FlipY) at.Y = 2 * i.Middle.Y - at.Y;
        var shape = SpaceArt.Shape(i.Kind, box);
        return i.Fill != null && shape.FillContains(at) || shape.StrokeContains(new Pen(Brushes.Black, 2 * near), at);
    }

    /// <summary>The grips of the one piece that is picked, in this layer.</summary>
    private IEnumerable<(Hold What, int X, int Y, Point At)> Grips()
    {
        if (_view is not { } view || _tool != null || Writing != null || _picked.Count != 1 || _picked[0] >= view.Shown.Items.Count) yield break;
        var i = view.Shown.Items[_picked[0]];
        if (i.IsLine)
        {
            yield return (Hold.End, 0, 0, Out(new Point(i.X, i.Y)));
            yield return (Hold.End, 1, 1, Out(new Point(i.X + i.Width, i.Y + i.Height)));
            yield break;
        }
        var box = i.Box;
        Point On(double x, double y) => Out(i.Outside(new Point(box.X + (x + 1) / 2 * box.Width, box.Y + (y + 1) / 2 * box.Height)));
        bool small = box.Width * K < 26, low = box.Height * K < 26;
        foreach (var (x, y) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1), (0, -1), (1, 0), (0, 1), (-1, 0) })
        {
            if (x == 0 && (small || i.KeepsShape) || y == 0 && (low || i.KeepsShape)) continue;
            yield return (_cropping ? Hold.Crop : Hold.Size, x, y, On(x, y));
        }
        if (!_cropping && !i.Hides && i.Kind != SpaceKind.Step) yield return (Hold.Turn, 0, 0, TurnAt(i));
    }

    // Above the piece or below it as long as that is in the space, else in it, and with a small one where it can be seen
    private Point TurnAt(SpaceItem i)
    {
        var box = i.Box;
        double away = TurnAway / K;
        Point At(double y) => Out(i.Outside(new Point(i.Middle.X, y)));
        var bar = Bar is { Visibility: Visibility.Visible } b ? new Rect(GetLeft(b), GetTop(b), b.ActualWidth, b.ActualHeight) : Rect.Empty;
        bar.Inflate(bar.IsEmpty ? 0 : 7, bar.IsEmpty ? 0 : 7);
        bool Seen(Point p) => Rect.Inflate(_seen.View, -8, -8).Contains(p) && !bar.Contains(p);
        Point over = At(box.Top - away), under = At(box.Bottom + away), on = At(box.Top + away);
        var space = Whole;
        if (Seen(over) && space.Contains(over)) return over;
        if (Seen(under) && space.Contains(under)) return under;
        if (box.Height * K > 90 && Seen(on)) return on;
        return Seen(over) ? over : Seen(under) ? under : box.Height * K > 90 ? At(box.Bottom - away) : on;
    }

    // In this layer
    private (Hold What, int X, int Y) GripUnder(Point at)
    {
        foreach (var (what, x, y, p) in Grips().Reverse())
            if (Math.Abs(at.X - p.X) <= Grip / 2 + 3 && Math.Abs(at.Y - p.Y) <= Grip / 2 + 3) return (what, x, y);
        return (Hold.None, 0, 0);
    }

    // ---- The button goes down ---------------------------------------------------------------------------------------------

    private void Pressed(SpaceView view, MouseButtonEventArgs e)
    {
        bool already = _view == view;
        if (!already) FinishWriting();
        if (!Start(view)) return;
        Down(e.ChangedButton, MouseAt(this), e.ClickCount, opens: !already);
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.OriginalSource != this || _view == null || e.ChangedButton is not (MouseButton.Left or MouseButton.Right)) return;
        e.Handled = true;
        Down(e.ChangedButton, MouseAt(this), e.ClickCount);
    }

    /// <summary>A button goes down at a place in this layer.</summary>
    /// <param name="opens">The space wasn't worked in yet, so its bars didn't show and can't be meant.</param>
    internal void Down(MouseButton button, Point at, int clicks = 1, bool opens = false)
    {
        if (_view is not { } view || _editor is not { } e || _hold != Hold.None) return;
        if (Writing != null) FinishWriting();
        Focus();
        var p = In(at);
        bool more = (Held() & (ModifierKeys.Shift | ModifierKeys.Control)) != 0;
        if (button == MouseButton.Right)
        {
            int on = ItemAt(p);
            _tool = null;
            if (on < 0) Pick(); else if (!_picked.Contains(on)) Pick(on);
            return;
        }
        (_pressed, _pressedAt, _from, _scrollFrom) = (p, at, view.Space, e.VerticalOffset);
        int bar = opens ? 0 : BarUnder(at);
        var (what, x, y) = GripUnder(at);
        if (bar > 0 && what == Hold.None) Take(bar == 1 ? Hold.Top : Hold.Bottom);
        else if (_tool is SpaceKind.Pen or SpaceKind.Marker) { _way.Clear(); _way.Add(Inside(p)); Take(Hold.Draw); Try(); }
        else if (_tool != null) Take(Hold.Make);
        else if (what != Hold.None) { (_gripX, _gripY) = (x, y); Take(what); }
        else if (ItemAt(p) is >= 0 and var item)
        {
            if (clicks == 2 && Space.Items[item].Kind == SpaceKind.Text) { Pick(item); Write(item, at); return; }
            if (more) { if (!_picked.Remove(item)) _picked.Add(item); Say(); if (!_picked.Contains(item)) return; }
            else if (!_picked.Contains(item)) Pick(item);
            Take(Hold.Press);
        }
        else
        {
            if (_cropping) Cropping = false;
            if (!more) Pick();
            Take(Hold.Frame);
        }
    }

    private void Take(Hold what)
    {
        _hold = what;
        if (!CaptureMouse()) { _hold = Hold.None; return; }
        if (what is not (Hold.Press or Hold.Top)) _scroll.Start();
    }

    private Point Inside(Point p) => _view is not { } v ? p : new(Math.Clamp(p.X, 0, v.Room), Math.Clamp(p.Y, 0, _from.Height));

    private int BarUnder(Point at) => _view is { } view && IsAncestorOfBoth(view) ? view.BarUnder(TranslatePoint(at, view)) : 0;
    private bool IsAncestorOfBoth(SpaceView view) => PresentationSource.FromVisual(view) != null && PresentationSource.FromVisual(this) != null;

    // ---- It moves ---------------------------------------------------------------------------------------------------------

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_view == null) return;
        if (_hold == Hold.None) { if (e.OriginalSource == this) ShowCursor(MouseAt(this)); return; }
        if (!IsDown()) { LetGo(true); return; }
        Drag(MouseAt(this));
    }

    private void ShowCursor(Point at)
    {
        int bar = BarUnder(at);
        var (what, x, y) = GripUnder(at);
        Cursor = what == Hold.Turn ? Cursors.Hand : what == Hold.End ? Cursors.Cross : what != Hold.None ? SizeCursor(x, y, One?.Angle ?? 0) : bar > 0 ? Cursors.SizeNS
            : _tool is SpaceKind.Pen or SpaceKind.Marker ? Cursors.Pen : _tool == SpaceKind.Text ? Cursors.IBeam : _tool != null ? Cursors.Cross : ItemAt(In(at)) >= 0 ? Cursors.SizeAll : Cursors.Arrow;
    }

    private static Cursor SizeCursor(int x, int y, double angle)
    {
        double way = (Math.Atan2(y, x) * 180 / Math.PI + angle + 720) % 180;
        return way switch { < 22.5 or >= 157.5 => Cursors.SizeWE, < 67.5 => Cursors.SizeNWSE, < 112.5 => Cursors.SizeNS, _ => Cursors.SizeNESW };
    }

    /// <summary>The mouse is at another place in this layer, with the button held.</summary>
    internal void Drag(Point at)
    {
        if (_view is not { } view || _editor is not { } e || _hold == Hold.None) return;
        if (_hold == Hold.Press)
        {
            if (Math.Abs(at.X - _pressedAt.X) < 4 && Math.Abs(at.Y - _pressedAt.Y) < 4) return;
            _hold = Hold.Move;
            _scroll.Start();
        }
        if (_hold == Hold.Draw)
        {
            var next = Inside(In(at));
            if ((next - _way[^1]).Length < 1.6 / K) return;
            _way.Add(next);
        }
        Try();
    }

    private void Try()
    {
        if (_view is not { } view || _editor is not { } e) return;
        var at = MouseAt(this);
        Point p = In(at);
        Vector by = p - _pressed;
        var held = Held();
        bool shift = (held & ModifierKeys.Shift) != 0;
        _guides.Clear();
        _says = null;
        Space next = _from;
        switch (_hold)
        {
            case Hold.Move: next = Moving(by, (held & ModifierKeys.Alt) == 0, shift); break;
            case Hold.Size: next = Higher(Carried(_from, _from.With(_picked[0], Sizing(_from.Items[_picked[0]], p, shift)))); break;
            case Hold.Crop: next = _from.With(_picked[0], Cutting(_from.Items[_picked[0]], p)); break;
            case Hold.Turn: next = Higher(Carried(_from, Turning(at, shift))); break;
            case Hold.End: next = Higher(_from.With(_picked[0], Ending(_from.Items[_picked[0]], new Point(Math.Clamp(p.X, 0, view.Room), Math.Max(0, p.Y)), shift))); break;
            case Hold.Frame: _frame = new Rect(Inside(_pressed), Inside(p)); InvalidateVisual(); return;
            case Hold.Make: if (Making(p, shift) is { } made) next = _from with { Items = [.. _from.Items, made] }; break;
            case Hold.Draw: next = _from with { Items = [.. _from.Items, Stroke()] }; break;
            case Hold.Top or Hold.Bottom:
                // Seen on the screen, so that the space can move under the mouse as it gets another height
                double part = K / view.Scale, way = (at.Y - _pressedAt.Y) / part;
                double height = _hold == Hold.Top ? _from.Height - way / view.Scale : _from.Height + (way + e.VerticalOffset - _scrollFrom) / view.Scale;
                next = _from.Resized(Math.Round(height), _hold == Hold.Top);
                view.Try(next);
                e.UpdateLayout();
                // What is below stays where it is, as far as the note can be scrolled
                if (_hold == Hold.Top) { e.ScrollToVerticalOffset(Math.Max(0, _scrollFrom + (next.Height - _from.Height) * view.Scale)); e.UpdateLayout(); }
                Place();
                InvalidateVisual();
                return;
        }
        view.Try(next);
        InvalidateVisual();
    }

    private static Space Higher(Space s) => s with { Height = Math.Clamp(Math.Max(s.Height, Math.Ceiling(s.Items.Max(i => Math.Min(i.Bounds.Bottom, Space.MostHeight)) - 0.01)), Space.LeastHeight, Space.MostHeight) } is var made && made.Height > s.Height + 0.5 ? made : s;

    private Space Moving(Vector by, bool snaps, bool straight)
    {
        var view = _view!;
        if (straight) by = Math.Abs(by.X) > Math.Abs(by.Y) ? new Vector(by.X, 0) : new Vector(0, by.Y);
        var mine = _picked.Select(i => _from.Items[i]).ToList();
        var b = Around(mine);
        // Nothing leaves the space, also not what goes along
        var along = Along(_from).ToList();
        var all = Around(mine.Concat(along.Select(n => _from.Items[n])));
        double Kept(double way, double from, double size, double room) => Math.Clamp(way, Math.Min(0, size <= room ? -from : room - size - from), Math.Max(0, size <= room ? room - size - from : -from));
        double AcrossOf(double x) => b.X + Kept(x - b.X, all.X, all.Width, view.Room);
        double DownOf(double y) => b.Y + Kept(y - b.Y, all.Y, all.Height, _from.Height);
        double x = AcrossOf(b.X + by.X), y = DownOf(b.Y + by.Y);
        if (snaps)
        {
            // Its edges and middle meet those of the other pieces and of the space
            var others = _from.Items.Where((_, n) => !_picked.Contains(n) && !along.Contains(n)).Select(i => i.Bounds).Append(new Rect(0, 0, view.Room, _from.Height)).ToList();
            double near = 6 / K;
            (double Off, double Line)? Best(double at, double size, Func<Rect, (double, double)> of)
            {
                (double Off, double Line)? best = null;
                foreach (var o in others)
                {
                    var (from, wide) = of(o);
                    foreach (double line in new[] { from, from + wide / 2, from + wide })
                        foreach (double mine in new[] { at, at + size / 2, at + size })
                            if (Math.Abs(line - mine) < Math.Min(near, best is { } b ? Math.Abs(b.Off) : near)) best = (line - mine, line);
                }
                return best;
            }
            if (Best(x, b.Width, o => (o.X, o.Width)) is { } across && Math.Abs(AcrossOf(x + across.Off) - x - across.Off) < 1e-6) { x += across.Off; _guides.Add((new Point(across.Line, 0), new Point(across.Line, _from.Height))); }
            if (Best(y, b.Height, o => (o.Y, o.Height)) is { } down && Math.Abs(DownOf(y + down.Off) - y - down.Off) < 1e-6) { y += down.Off; _guides.Add((new Point(0, down.Line), new Point(view.Room, down.Line))); }
        }
        return Carried(_from, _from with { Items = [.. _from.Items.Select((i, n) => _picked.Contains(n) ? i.Moved(x - b.X, y - b.Y) : i)] });
    }

    // The side or corner across from the grip stays where it is
    private SpaceItem Sizing(SpaceItem i, Point p, bool shift)
    {
        var view = _view!;
        bool keeps = _gripX != 0 && _gripY != 0 && (i.KeepsShape || (i.Kind is SpaceKind.Picture or SpaceKind.Pen or SpaceKind.Marker) != shift);
        double least = i.Kind == SpaceKind.Text ? 34 : 10, w = i.Width, h = i.Height;
        var m = i.Middle;
        // Where it is held isn't quite the corner
        var corner = new Point(m.X + _gripX * w / 2, m.Y + _gripY * h / 2);
        var to = i.Inside(p) - i.Inside(_pressed) + corner;
        var still = new Point(m.X - _gripX * w / 2, m.Y - _gripY * h / 2);
        double width = _gripX == 0 ? w : Math.Max(least, (to.X - still.X) * _gripX), height = _gripY == 0 ? h : Math.Max(least, (to.Y - still.Y) * _gripY);
        if (keeps)
        {
            double by = Math.Max(least / Math.Min(w, h), ((to.X - still.X) * _gripX * w + (to.Y - still.Y) * _gripY * h) / (w * w + h * h));
            (width, height) = (w * by, h * by);
        }
        SpaceItem Of(double part)
        {
            double nw = w + (width - w) * part, nh = h + (height - h) * part;
            var made = i with { Width = nw, Height = nh };
            if (i.Kind == SpaceKind.Text) made = made with { Height = nh = Math.Max(nh, view.Art.HeightFor(made)) };
            // Its new middle, seen from what stays, in the direction it is turned
            var middle = i.Outside(new Point(still.X + _gripX * nw / 2, still.Y + _gripY * nh / 2));
            if (_gripY == 0 && i.Kind == SpaceKind.Text) middle += i.Outside(new Point(0, nh / 2 - h / 2)) - i.Outside(new Point(0, 0));
            return made with { X = middle.X - nw / 2, Y = middle.Y - nh / 2 };
        }
        bool Fits(SpaceItem s) => s.Bounds is var b && b.Left >= -0.5 && b.Right <= view.Room + 0.5 && b.Top >= -0.5;
        if (Fits(Of(1)) || !Fits(i)) return Of(1);
        double low = 0, high = 1;
        for (int n = 0; n < 16; n++) { double middle = (low + high) / 2; if (Fits(Of(middle))) low = middle; else high = middle; }
        return Of(low);
    }

    // The sides of the part that shows, on the whole picture
    private SpaceItem Cutting(SpaceItem i, Point p)
    {
        var by = i.Inside(p) - i.Inside(_pressed);
        double wide = i.Width / i.Crop.Across, high = i.Height / i.Crop.Down;
        // Mirrored, the left side is the right one of the picture itself
        var (left, right) = i.FlipX ? (i.Crop.Right, i.Crop.Left) : (i.Crop.Left, i.Crop.Right);
        var (top, bottom) = i.FlipY ? (i.Crop.Bottom, i.Crop.Top) : (i.Crop.Top, i.Crop.Bottom);
        double leastX = Math.Min(0.9, 12 / wide), leastY = Math.Min(0.9, 12 / high);
        var (l, r, t, b) = (left, right, top, bottom);
        if (_gripX < 0) l = Math.Clamp(left + by.X / wide, 0, 1 - right - leastX);
        if (_gripX > 0) r = Math.Clamp(right - by.X / wide, 0, 1 - left - leastX);
        if (_gripY < 0) t = Math.Clamp(top + by.Y / high, 0, 1 - bottom - leastY);
        if (_gripY > 0) b = Math.Clamp(bottom - by.Y / high, 0, 1 - top - leastY);
        double w = wide * (1 - l - r), h = high * (1 - t - b);
        var middle = i.Outside(new Point(i.X + (l - left) * wide + w / 2, i.Y + (t - top) * high + h / 2));
        return i with { X = middle.X - w / 2, Y = middle.Y - h / 2, Width = w, Height = h, Crop = new Crop(i.FlipX ? r : l, i.FlipY ? b : t, i.FlipX ? l : r, i.FlipY ? t : b) };
    }

    private Space Turning(Point at, bool steps)
    {
        var i = _from.Items[_picked[0]];
        Vector from = _pressedAt - Out(i.Middle), to = at - Out(i.Middle);
        if (to.Length < 3) return _from;
        double angle = i.Angle + Vector.AngleBetween(from, to);
        if (steps) angle = Math.Round(angle / 15) * 15;
        else if (Math.Abs(angle / 90 - Math.Round(angle / 90)) * 90 < 3) angle = Math.Round(angle / 90) * 90;
        angle = SpaceItem.Norm(Math.Round(angle));
        _says = $"{angle:0}°";
        return Settled(_from.With(_picked[0], i with { Angle = angle }));
    }

    private SpaceItem Ending(SpaceItem i, Point p, bool straight)
    {
        Point from = new(i.X, i.Y), to = new(i.X + i.Width, i.Y + i.Height);
        if (_gripX == 0) from = straight ? Straight(to, p) : p; else to = straight ? Straight(from, p) : p;
        return i with { X = from.X, Y = from.Y, Width = to.X - from.X, Height = to.Y - from.Y };
    }

    // Across, down or halfway between
    private static Point Straight(Point from, Point to)
    {
        var way = to - from;
        double angle = Math.Round(Math.Atan2(way.Y, way.X) / (Math.PI / 4)) * (Math.PI / 4);
        var one = new Vector(Math.Cos(angle), Math.Sin(angle));
        return from + one * Math.Max(0, way * one);
    }

    // ---- Making something ---------------------------------------------------------------------------------------------------

    /// <summary>A new piece in this box, that looks like the last ones.</summary>
    internal SpaceItem Fresh(SpaceKind kind, Rect box)
    {
        var item = new SpaceItem { Kind = kind, X = box.X, Y = box.Y, Width = box.Width, Height = box.Height, Color = Look.Color, Thick = Look.Thick };
        return kind switch
        {
            // On a picture words are hard to read without paper
            SpaceKind.Text => item with { Color = Look.Ink, Fill = Look.PaperPicked ? Look.Paper : OnPicture(box) ? "#FFFFFF" : null, Thick = 0, Size = Look.Size, Bold = Look.Bold },
            SpaceKind.Blur or SpaceKind.Pixels => item with { Color = null, Thick = Look.Blur },
            SpaceKind.Step => item with { Thick = 0, Text = (Space.Items.Where(i => i.Kind == SpaceKind.Step).Select(i => int.TryParse(i.Text, out int n) ? n : 0).DefaultIfEmpty().Max() + 1).ToString(CultureInfo.InvariantCulture) },
            SpaceKind.Marker => item with { Color = Look.Marker, Thick = 16, Opacity = 0.45 },
            SpaceKind.Box when Covers => item with { Color = null, Thick = 0, Fill = "#000000" },
            _ when item.CanFill => item with { Fill = Look.Fill },
            _ => item,
        };
    }

    private bool OnPicture(Rect box) => Space.Items.Any(i => i.Kind == SpaceKind.Picture && i.Box.Contains(i.Inside(new Point(box.X + box.Width / 2, box.Y + box.Height / 2))));

    // What the tool makes from where the button went down to here; null when that is nothing yet
    private SpaceItem? Making(Point p, bool shift)
    {
        var kind = _tool!.Value;
        Point a = Inside(_pressed), b = Inside(p);
        if ((b - a).Length * K < 5) return null;
        if (kind is SpaceKind.Line or SpaceKind.Arrow or SpaceKind.Arrows)
        {
            if (shift) b = Inside(Straight(a, b));
            return Fresh(kind, new Rect(a, new Size(1, 1))) with { X = a.X, Y = a.Y, Width = b.X - a.X, Height = b.Y - a.Y };
        }
        if (shift || kind == SpaceKind.Step)
        {
            double side = Math.Min(Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y)), Math.Min(b.X < a.X ? a.X : _view!.Room - a.X, b.Y < a.Y ? a.Y : _from.Height - a.Y));
            b = new Point(a.X + (b.X < a.X ? -side : side), a.Y + (b.Y < a.Y ? -side : side));
        }
        var box = new Rect(a, b);
        return Fresh(kind, new Rect(box.X, box.Y, Math.Max(SpaceItem.Least, box.Width), Math.Max(SpaceItem.Least, box.Height)));
    }

    // Only clicked: one of a usual size
    private SpaceItem Usual(Point p, double high)
    {
        var kind = _tool!.Value;
        var size = kind switch { SpaceKind.Step => new Size(30, 30), SpaceKind.Text => new Size(190, 24), SpaceKind.Blur or SpaceKind.Pixels => new Size(150, 60), SpaceKind.Oval or SpaceKind.Star => new Size(90, 90), _ => new Size(130, 80) };
        size = new Size(Math.Min(size.Width, _view!.Room), Math.Min(size.Height, Math.Max(20, high)));
        if (kind is SpaceKind.Line or SpaceKind.Arrow or SpaceKind.Arrows) return Fresh(kind, new Rect(p, new Size(1, 1))) with { X = Math.Max(0, Math.Min(p.X, _view.Room - 120)), Width = Math.Min(120, _view.Room), Height = 0 };
        var corner = kind == SpaceKind.Text ? p : new Point(p.X - size.Width / 2, p.Y - size.Height / 2);
        return Fresh(kind, Placed(corner, size));

        Rect Placed(Point at, Size size) => new(new Point(Math.Clamp(at.X, 0, Math.Max(0, _view!.Room - size.Width)), Math.Clamp(at.Y, 0, Math.Max(0, high - size.Height))), size);
    }

    private SpaceItem Stroke()
    {
        var item = Fresh(_tool ?? SpaceKind.Pen, new Rect(0, 0, 1, 1));
        var way = SpaceItem.Drawn(item.Kind, _way);
        return item with { X = way.X, Y = way.Y, Width = way.Width, Height = way.Height, Points = way.Points };
    }

    // ---- The button is let go of ----------------------------------------------------------------------------------------------

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (_view == null || e.OriginalSource != this) return;
        e.Handled = true;
        if (e.ChangedButton == MouseButton.Right && _hold == Hold.None) MenuWanted?.Invoke();
        else if (e.ChangedButton == MouseButton.Left) LetGo(true);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (e.OriginalSource == this) LetGo(true); // taken away by Windows: it stays as it is now
    }

    /// <summary>Puts down what is held: as it is now, or as it was before.</summary>
    public void LetGo(bool keep)
    {
        if (_hold == Hold.None || _view is not { } view) return;
        var (hold, made) = (_hold, view.Shown);
        _hold = Hold.None;
        _scroll.Stop();
        _guides.Clear();
        var frame = _frame;
        (_frame, _says) = (null, null);
        if (IsMouseCaptured) ReleaseMouseCapture();
        Cursor = null;
        if (!keep || hold == Hold.Press) { view.Try(null); Place(); PlaceBar(); Say(); return; }
        switch (hold)
        {
            case Hold.Frame:
                if (frame is { } around && (around.Width > 2 || around.Height > 2))
                    foreach (var (i, n) in Space.Items.Select((i, n) => (i, n))) if (i.Bounds.IntersectsWith(around) && !_picked.Contains(n)) _picked.Add(n);
                Say();
                break;
            case Hold.Make:
                var item = made.Items.Count > _from.Items.Count ? made.Items[^1] : Usual(Inside(_pressed), _from.Height);
                if (item.Kind == SpaceKind.Text)
                {
                    item = item with { Width = Math.Max(60, Math.Min(item.Width, view.Room)) };
                    item = item with { X = Math.Clamp(item.X, 0, Math.Max(0, view.Room - item.Width)), Height = Math.Max(item.Height, view.Art.HeightFor(item)) };
                }
                view.Try(null);
                if (!item.KeepsShape) (_tool, Covers) = (null, false); // steps and stickers are mostly several
                var before = Space;
                Add([item]);
                if (item.Kind == SpaceKind.Text) Write(_picked[0], fresh: before);
                else if (_tool != null) { _picked.Clear(); Say(); }
                break;
            case Hold.Draw:
                var stroke = Stroke();
                view.Try(null);
                Add([stroke]);
                _picked.Clear(); // and the pen draws on
                Say();
                break;
            default:
                Commit(made);
                if (hold == Hold.Size && One is { Kind: SpaceKind.Sticker } sticker) StickerLayer.KeepSize(sticker.Text, sticker.Height);
                break;
        }
        PlaceBar();
    }

    // Held at the upper or lower edge, the note goes on under it
    private void ScrollAtEdge()
    {
        if (_hold is Hold.None or Hold.Press or Hold.Top || _editor is not { } e) { _scroll.Stop(); return; }
        double y = MouseAt(this).Y, edge = 24, down = e.View.Bottom;
        double by = y < edge ? -Math.Min(24, 3 + (edge - y) / 2) : y > down - edge ? Math.Min(24, 3 + (y - down + edge) / 2) : 0;
        // Only as long as there is more of the space there
        if (by == 0 || _hold != Hold.Bottom && (by < 0 ? Whole.Top >= e.View.Top + 4 : Whole.Bottom <= down - 4)) return;
        if (_hold == Hold.Bottom && by < 0) return;
        double was = e.VerticalOffset;
        e.ScrollToVerticalOffset(was + by / e.Zoom);
        e.UpdateLayout();
        if (_hold == Hold.Bottom && e.VerticalOffset <= was) _scrollFrom -= by / e.Zoom; // at the end of the note it makes the room itself
        Place();
        Drag(MouseAt(this));
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_editor is not { } editor || e.Handled) return;
        // The note scrolls and zooms as it does beside the space
        e.Handled = true;
        editor.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = Held() == ModifierKeys.Control ? PreviewMouseWheelEvent : MouseWheelEvent });
    }

    // ---- Writing in a text box ------------------------------------------------------------------------------------------------

    /// <summary>The box in which the words of a piece are written.</summary>
    public TextBox? Writing { get; private set; }
    private int _written = -1;
    private Space _stepFrom = new(); // before the step that the writing is
    private bool _stepMade;

    /// <summary>Starts to write in a text box: at a place in this layer, or behind its words.</summary>
    /// <param name="fresh">What the space was like before the text box was made: that and the writing are one step to undo.</param>
    internal void Write(int index, Point? at = null, Space? fresh = null)
    {
        if (_view is not { } view || index < 0 || index >= Space.Items.Count || Space.Items[index].Kind != SpaceKind.Text) return;
        FinishWriting();
        Pick(index);
        (_written, _stepFrom, _stepMade) = (index, fresh ?? Space, fresh != null);
        var item = Space.Items[index];
        var box = new TextBox
        {
            Style = (Style)FindResource("StickyText"), Text = item.Text, Padding = new Thickness(SpaceArt.PadX - 2, SpaceArt.PadY, SpaceArt.PadX - 2, SpaceArt.PadY), Margin = default, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, UndoLimit = 500, RenderTransformOrigin = new Point(0.5, 0.5), BorderThickness = default,
        };
        TextOptions.SetTextFormattingMode(box, TextFormattingMode.Ideal);
        box.ContextMenu = null;
        System.Windows.Automation.AutomationProperties.SetName(box, "Text in the picture space");
        Writing = box;
        Children.Add(box);
        view.Silent = index;
        PlaceBox();
        box.TextChanged += (_, _) => Written(i => i with { Text = DocXml.Clean(box.Text.Replace("\r\n", "\n")) });
        box.LostKeyboardFocus += (_, e) => { if (Writing == box && e.NewFocus is NoteEditor or StickyView) FinishWriting(); };
        UpdateLayout();
        box.Focus();
        box.CaretIndex = box.Text.Length;
        if (at is { } p && box.GetCharacterIndexFromPoint(TranslatePoint(p, box), true) is >= 0 and var there) box.CaretIndex = there;
        Say();
    }

    // As it is written it goes into the note, so nothing can be lost. All of it is one step to undo.
    private void Written(Func<SpaceItem, SpaceItem> how)
    {
        if (_view is not { } view || Writing == null || _written >= Space.Items.Count) return;
        var item = how(Space.Items[_written]);
        var least = view.Art.HeightFor(item);
        item = item with { Height = item.Text.Length < Space.Items[_written].Text.Length && Space.Items[_written].Height - view.Art.HeightFor(Space.Items[_written]) < 1 ? least : Math.Max(item.Height, least) };
        var next = Space.With(_written, item);
        next = Higher(next);
        Commit(next, sameStep: true);
        PlaceBox();
    }

    // The step that the writing already made is taken back, to be made again with what is written now
    private void TakeStepBack(SpaceView view, NoteEditor e)
    {
        if (!_stepMade) { _stepMade = true; return; }
        var now = view.Space.Xml();
        e.Undo();
        if (view.Block != null && view.Space.Xml() == _stepFrom.Xml()) return;
        // Something else was the last step: then this is another one
        e.Redo();
        if (view.Space.Xml() != now) Core.Log.Warn("A step of writing in a picture space couldn't be joined with the one before");
    }

    private void PlaceBox()
    {
        if (Writing is not { } box || _view is not { } view || _written >= Space.Items.Count) return;
        var i = Space.Items[_written];
        box.FontFamily = (FontFamily)view.GetValue(TextElement.FontFamilyProperty);
        box.FontSize = Math.Max(1, i.Size * NoteLook.PxPerPt);
        (box.FontWeight, box.FontStyle, box.TextAlignment) = (i.Bold ? FontWeights.Bold : FontWeights.Normal, i.Italic ? FontStyles.Italic : FontStyles.Normal, DocBuilder.Align(i.Align));
        box.Foreground = box.CaretBrush = view.Art.InkOf(i, Space.Fill);
        (box.Width, box.Height) = (i.Width, i.Height);
        box.LayoutTransform = new ScaleTransform(K, K);
        box.RenderTransform = i.Angle == 0 ? Transform.Identity : new RotateTransform(i.Angle);
        var at = Out(new Point(i.X, i.Y));
        SetLeft(box, at.X);
        SetTop(box, at.Y);
    }

    /// <summary>Done writing. An empty text box goes away.</summary>
    private void FinishWriting(bool tidies = true)
    {
        if (Writing is not { } box) return;
        int index = _written;
        bool had = box.IsKeyboardFocusWithin;
        Writing = null;
        _written = -1;
        if (_view is { } view)
        {
            view.Silent = -1;
            if (tidies && index < Space.Items.Count && Space.Items[index].Text.Trim().Length == 0)
            {
                _picked.Clear();
                Commit(Space with { Items = [.. Space.Items.Where((_, n) => n != index)] }, sameStep: true);
            }
        }
        if (had) Focus();
        Children.Remove(box);
        Say();
    }

    // ---- Drawing --------------------------------------------------------------------------------------------------------------

    protected override void OnRender(DrawingContext d)
    {
        base.OnRender(d);
        if (_view is not { } view || _seen.K <= 0) return;
        var accent = view.Accent;
        var all = Whole;
        double edge = SpaceArt.Edge * K / view.Scale;
        d.DrawRectangle(Brushes.Transparent, null, Rect.Inflate(all, 0, 3)); // here the mouse is for the space
        foreach (double y in new[] { all.Top + edge / 2, all.Bottom - edge / 2 }) d.DrawRectangle(accent, null, new Rect(all.Left, Math.Round(y) - 0.5, all.Width, 1.5));
        double zoom = K / view.Scale, wide = SpaceView.BarWidth * zoom, high = SpaceView.BarHeight * zoom, bar = all.Left + view.BarAt * zoom;
        foreach (double y in new[] { all.Top + edge / 2, all.Bottom - edge / 2 }) d.DrawRoundedRectangle(accent, null, new Rect(bar - wide / 2, y - high / 2, wide, high), high / 2, high / 2);

        var shown = view.Shown;
        foreach (var (a, b) in _guides) d.DrawLine(new Pen(accent, 1) { DashStyle = new DashStyle([4, 3], 0) }, Out(a), Out(b));
        if (_cropping && One is not null && _picked[0] < shown.Items.Count && view.Picture(shown.Items[_picked[0]].Id) is { } picture)
        {
            // What is cut off shows faintly
            var i = shown.Items[_picked[0]];
            d.PushTransform(new MatrixTransform(K, 0, 0, K, _seen.At.X, _seen.At.Y));
            d.PushTransform(new RotateTransform(i.Angle, i.Middle.X, i.Middle.Y));
            d.PushTransform(new ScaleTransform(i.FlipX ? -1 : 1, i.FlipY ? -1 : 1, i.Middle.X, i.Middle.Y));
            var whole = SpaceArt.Whole(i);
            d.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(whole), new RectangleGeometry(i.Box)));
            d.PushOpacity(0.4);
            d.DrawImage(picture, whole);
            for (int n = 0; n < 5; n++) d.Pop();
        }
        var line = new Pen(accent, 1.4);
        foreach (int n in _picked)
        {
            if (n >= shown.Items.Count) continue;
            var i = shown.Items[n];
            if (i.IsLine) { if (_picked.Count > 1) d.DrawLine(new Pen(accent, 1) { DashStyle = DashStyles.Dash }, Out(new Point(i.X, i.Y)), Out(new Point(i.X + i.Width, i.Y + i.Height))); continue; }
            var box = i.Box;
            var corners = new[] { box.TopLeft, box.TopRight, box.BottomRight, box.BottomLeft }.Select(p => Out(i.Outside(p))).ToList();
            var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(corners[0], false, true); c.PolyLineTo(corners.Skip(1).ToList(), true, true); }
            d.DrawGeometry(null, line, g);
        }
        foreach (var (what, x, y, at) in Grips())
        {
            if (what == Hold.Turn)
            {
                var i = shown.Items[_picked[0]];
                var from = new[] { new Point(i.Middle.X, i.Box.Top), new Point(i.Middle.X, i.Box.Bottom) }.Select(p => Out(i.Outside(p))).MinBy(p => (p - at).Length);
                d.DrawLine(line, from, at);
                d.DrawEllipse(Brushes.White, line, at, 6, 6);
                // An arrow that goes around
                var g = new StreamGeometry();
                using (var c = g.Open()) { c.BeginFigure(at + new Vector(2.6, -1.2), false, false); c.ArcTo(at + new Vector(1.6, 2.3), new Size(2.9, 2.9), 0, true, SweepDirection.Counterclockwise, true, false); }
                d.DrawGeometry(null, new Pen(accent, 1.1), g);
            }
            else if (what == Hold.End) d.DrawEllipse(Brushes.White, line, at, Grip / 2, Grip / 2);
            else if (what == Hold.Crop) d.DrawRectangle(accent, new Pen(Brushes.White, 1), new Rect(at.X - Grip / 2, at.Y - Grip / 2, Grip, Grip));
            else d.DrawRoundedRectangle(Brushes.White, line, new Rect(at.X - Grip / 2, at.Y - Grip / 2, Grip, Grip), 2, 2);
        }
        if (_frame is { } f)
        {
            var seen = new Rect(Out(f.TopLeft), Out(f.BottomRight));
            d.PushOpacity(0.12); d.DrawRectangle(accent, null, seen); d.Pop();
            d.DrawRectangle(null, new Pen(accent, 1), seen);
        }
        if (_says != null)
        {
            var words = new FormattedText(_says, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var at = MouseAt(this) + new Vector(16, 8);
            d.DrawRoundedRectangle(accent, null, new Rect(at.X, at.Y, words.Width + 12, words.Height + 6), 4, 4);
            d.DrawText(words, at + new Vector(6, 3));
        }
    }
}
