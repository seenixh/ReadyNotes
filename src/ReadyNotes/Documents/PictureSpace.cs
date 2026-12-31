using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Xml;
using System.Xml.Linq;

namespace ReadyNotes.Documents;

/// <summary>What can lie in a picture space.</summary>
public enum SpaceKind { Picture, Box, Round, Oval, Triangle, Diamond, Star, Bubble, Line, Arrow, Arrows, Pen, Marker, Text, Step, Blur, Pixels, Sticker }

/// <summary>How much is cut off a picture at each side, in parts of it.</summary>
public readonly record struct Crop(double Left, double Top, double Right, double Bottom)
{
    public bool IsNone => this == default;
    public double Across => 1 - Left - Right;
    public double Down => 1 - Top - Bottom;
}

/// <summary>A picture, shape, line, drawing, text box, sticker or blurred spot in a picture space. It never changes: a change makes another one.</summary>
public sealed record SpaceItem
{
    public const double Least = 4, Most = 20_000;

    public SpaceKind Kind { get; init; }
    /// <summary>Its upper left corner before it is turned; of a line its start.</summary>
    public double X { get; init; }
    public double Y { get; init; }
    /// <summary>Its size before it is turned; of a line the way to its end, which can go left or up.</summary>
    public double Width { get; init; }
    public double Height { get; init; }
    /// <summary>How far it is turned to the right about its middle, in degrees.</summary>
    public double Angle { get; init; }
    public bool FlipX { get; init; }
    public bool FlipY { get; init; }
    /// <summary>The key of the picture in the store.</summary>
    public string Id { get; init; } = "";
    public Crop Crop { get; init; }
    /// <summary>The color of its lines or words as #RRGGBB. Null follows the theme for words, and means no line for the others.</summary>
    public string? Color { get; init; }
    public string? Fill { get; init; }
    /// <summary>The thickness of its lines; of a blurred spot how strong it is.</summary>
    public double Thick { get; init; }
    /// <summary>1 can't be seen through.</summary>
    public double Opacity { get; init; } = 1;
    /// <summary>The words of a text box, the number of a step, or the name of a sticker.</summary>
    public string Text { get; init; } = "";
    /// <summary>Of the words, in points.</summary>
    public double Size { get; init; }
    public bool Bold { get; init; }
    public bool Italic { get; init; }
    public ParaAlign Align { get; init; }
    /// <summary>Where a pen went, in parts of its box: "0,0.5 0.25,1".</summary>
    public string Points { get; init; } = "";

    public bool IsLine => Kind is SpaceKind.Line or SpaceKind.Arrow or SpaceKind.Arrows;
    public bool IsDrawn => Kind is SpaceKind.Pen or SpaceKind.Marker;
    public bool Hides => Kind is SpaceKind.Blur or SpaceKind.Pixels;
    /// <summary>Whether it is always as high for its width as it is.</summary>
    public bool KeepsShape => Kind is SpaceKind.Step or SpaceKind.Sticker;
    /// <summary>Whether it can look different when it is turned around like in a mirror. Words stay readable.</summary>
    public bool CanFlip => Kind is not (SpaceKind.Text or SpaceKind.Step or SpaceKind.Blur or SpaceKind.Pixels or SpaceKind.Box or SpaceKind.Round or SpaceKind.Oval or SpaceKind.Diamond)
        && !(Kind == SpaceKind.Sticker && Stickers.Of(Text) is { HasWords: true });
    public bool CanFill => Kind is SpaceKind.Box or SpaceKind.Round or SpaceKind.Oval or SpaceKind.Triangle or SpaceKind.Diamond or SpaceKind.Star or SpaceKind.Bubble or SpaceKind.Text;

    /// <summary>Its box before it is turned.</summary>
    public Rect Box => new(new Point(X, Y), new Point(X + Width, Y + Height));
    public Point Middle => new(X + Width / 2, Y + Height / 2);

    /// <summary>The upright box around it as it is seen.</summary>
    public Rect Bounds
    {
        get
        {
            if (IsLine || Angle == 0) return Box;
            var turn = new RotateTransform(Angle, Middle.X, Middle.Y);
            return turn.TransformBounds(Box);
        }
    }

    /// <summary>A place seen in the space, as a place on it before it is turned.</summary>
    public Point Inside(Point p) => IsLine || Angle == 0 ? p : new RotateTransform(-Angle, Middle.X, Middle.Y).Transform(p);
    public Point Outside(Point p) => IsLine || Angle == 0 ? p : new RotateTransform(Angle, Middle.X, Middle.Y).Transform(p);

    public SpaceItem Moved(double dx, double dy) => dx == 0 && dy == 0 ? this : this with { X = X + dx, Y = Y + dy };

    private SpaceItem About(Point middle) => this with { X = middle.X - Width / 2, Y = middle.Y - Height / 2 };

    /// <summary>Turned to the right about a point.</summary>
    public SpaceItem Turned(double degrees, Point about)
    {
        var turn = new RotateTransform(degrees, about.X, about.Y);
        if (!IsLine) return About(turn.Transform(Middle)) with { Angle = Norm(Angle + degrees) };
        Point from = turn.Transform(new Point(X, Y)), to = turn.Transform(new Point(X + Width, Y + Height));
        return this with { X = from.X, Y = from.Y, Width = to.X - from.X, Height = to.Y - from.Y };
    }

    public static double Norm(double degrees) => Math.Round((degrees % 360 + 540) % 360 - 180, 2) is var a && a == -180 ? 180 : a == 0 ? 0 : a;

    /// <summary>As seen in a mirror that stands upright at x = <paramref name="at"/>, or lies at y = <paramref name="at"/>.</summary>
    public SpaceItem Mirrored(bool across, double at)
    {
        if (IsLine) return across ? this with { X = 2 * at - X, Width = -Width } : this with { Y = 2 * at - Y, Height = -Height };
        var middle = across ? new Point(2 * at - Middle.X, Middle.Y) : new Point(Middle.X, 2 * at - Middle.Y);
        return About(middle) with { Angle = Norm(-Angle), FlipX = across && CanFlip ? !FlipX : FlipX, FlipY = !across && CanFlip ? !FlipY : FlipY };
    }

    /// <summary>Larger or smaller, with everything on it, seen from a point that stays where it is.</summary>
    public SpaceItem Scaled(double by, Point from) => this with
    {
        X = from.X + (X - from.X) * by, Y = from.Y + (Y - from.Y) * by, Width = Width * by, Height = Height * by, Thick = Hides ? Thick : Thick * by, Size = Size * by,
    };

    // A place in the space as a place on the picture itself, in parts of it, and back
    private Point OnPicture(Point p)
    {
        var (at, whole) = (Inside(p), SpaceArt.Whole(this));
        return new((( FlipX ? 2 * Middle.X - at.X : at.X) - whole.X) / whole.Width, ((FlipY ? 2 * Middle.Y - at.Y : at.Y) - whole.Y) / whole.Height);
    }

    private Point OffPicture(Point p)
    {
        var whole = SpaceArt.Whole(this);
        double x = whole.X + p.X * whole.Width, y = whole.Y + p.Y * whole.Height;
        return Outside(new Point(FlipX ? 2 * Middle.X - x : x, FlipY ? 2 * Middle.Y - y : y));
    }

    /// <summary>This piece on a picture, after that was moved, turned, flipped, or made larger or smaller.</summary>
    public SpaceItem Along(SpaceItem was, SpaceItem now)
    {
        Rect before = SpaceArt.Whole(was), after = SpaceArt.Whole(now);
        double by = Math.Sqrt(after.Width / before.Width * after.Height / before.Height);
        var m = Middle;
        var way = now.OffPicture(was.OnPicture(m)) - m;
        var made = this;
        if (was.Angle != now.Angle || was.FlipX != now.FlipX || was.FlipY != now.FlipY)
        {
            made = made.Turned(-was.Angle, m);
            if (was.FlipX != now.FlipX) made = made.Mirrored(true, m.X);
            if (was.FlipY != now.FlipY) made = made.Mirrored(false, m.Y);
            made = made.Turned(now.Angle, m);
        }
        if (Math.Abs(by - 1) > 1e-6) made = made.Scaled(by, m);
        return way.Length > 0.005 ? made.Moved(way.X, way.Y) : made;
    }

    public List<Point> Path() => ReadPoints(Points);

    public static List<Point> ReadPoints(string text)
    {
        var points = new List<Point>();
        foreach (var one in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int cut = one.IndexOf(',');
            if (cut > 0 && double.TryParse(one.AsSpan(0, cut), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.TryParse(one.AsSpan(cut + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
                && Math.Abs(x) <= 10 && Math.Abs(y) <= 10) points.Add(new Point(x, y));
        }
        return points;
    }

    /// <summary>What a pen drew: its way, with its box around it.</summary>
    public static SpaceItem Drawn(SpaceKind kind, IReadOnlyList<Point> way)
    {
        double left = way.Min(p => p.X), top = way.Min(p => p.Y), width = Math.Max(1, way.Max(p => p.X) - left), height = Math.Max(1, way.Max(p => p.Y) - top);
        var text = new StringBuilder();
        foreach (var p in way) text.Append(text.Length > 0 ? " " : "").Append(CultureInfo.InvariantCulture, $"{Math.Round((p.X - left) / width, 4)},{Math.Round((p.Y - top) / height, 4)}");
        return new SpaceItem { Kind = kind, X = left, Y = top, Width = width, Height = height, Points = text.ToString() };
    }

    /// <summary>With values that can be shown, whatever a file said.</summary>
    public SpaceItem Sound()
    {
        static double In(double v, double from, double to) => double.IsFinite(v) ? Math.Clamp(v, from, to) : from;
        static string? Ink(string? c) => NoteColor.Parse(c) != null ? c : null;
        var crop = Crop;
        crop = new Crop(In(crop.Left, 0, 0.98), In(crop.Top, 0, 0.98), In(crop.Right, 0, 0.98), In(crop.Bottom, 0, 0.98));
        if (crop.Across < 0.01 || crop.Down < 0.01) crop = default;
        double least = IsLine ? -Most : IsDrawn ? 1 : Least;
        return this with
        {
            X = In(X, -Most, Most), Y = In(Y, -Most, Most), Width = In(Width, least, Most), Height = In(Height, least, Most), Angle = IsLine ? 0 : Norm(In(Angle, -36000, 36000)), Crop = Kind == SpaceKind.Picture ? crop : default,
            Color = Ink(Color), Fill = Ink(Fill), Thick = In(Thick, 0, 200), Opacity = In(Opacity, 0.05, 1), Size = Kind == SpaceKind.Text ? In(Size, 4, 400) : 0, Text = DocXml.Clean(Text),
        };
    }
}

/// <summary>What a picture space shows. It goes over the whole width of the note; <see cref="Width"/> is how much of that is needed.</summary>
public sealed record Space
{
    public const double LeastHeight = 24, MostHeight = 20_000, UsualHeight = 220;

    public double Height { get; init; } = UsualHeight;
    /// <summary>How wide a note has to be to show all of it. In a narrower one everything is shown smaller.</summary>
    public double Width { get; init; }
    /// <summary>The color behind it, or null for that of the note.</summary>
    public string? Fill { get; init; }
    /// <summary>The last one lies on top.</summary>
    public IReadOnlyList<SpaceItem> Items { get; init; } = [];

    /// <summary>The text boxes that say something, from the top to the bottom.</summary>
    public IEnumerable<SpaceItem> Texts => Items.Where(i => i.Kind == SpaceKind.Text && i.Text.Trim().Length > 0).OrderBy(i => i.Y).ThenBy(i => i.X);

    /// <summary>How far to the right there is something.</summary>
    public double Reach => Items.Count == 0 ? 0 : Math.Max(0, Items.Max(i => i.Bounds.Right));

    public Space With(int index, SpaceItem item) => this with { Items = [.. Items.Select((i, n) => n == index ? item : i)] };

    /// <summary>The picture that a shape, a text box or a blurred spot lies on, or -1. Of an arrow the tip counts too.</summary>
    public int HostOf(int index)
    {
        var i = Items[index];
        if (i.Kind == SpaceKind.Picture) return -1;
        for (int h = index - 1; h >= 0; h--)
            if (Items[h] is { Kind: SpaceKind.Picture } p && (p.Box.Contains(p.Inside(i.Middle)) || i.IsLine && p.Box.Contains(p.Inside(new Point(i.X + i.Width, i.Y + i.Height))))) return h;
        return -1;
    }

    /// <summary>What becomes of this space when its pictures change to those of another one: what lies on them goes along.</summary>
    public Space CarryTo(Space next)
    {
        if (next.Items.Count != Items.Count) return next;
        var items = next.Items.ToList();
        for (int n = 0; n < items.Count; n++)
            if (items[n] == Items[n] && HostOf(n) is >= 0 and var h && Items[h] != next.Items[h]) items[n] = Items[n].Along(Items[h], next.Items[h]);
        return next with { Items = items };
    }

    /// <summary>
    /// With another height. What wouldn't fit any more moves up as far as it can, and only then gets smaller, so nothing is cut
    /// off. From the top, everything keeps its distance to the lower edge.
    /// </summary>
    public Space Resized(double height, bool fromTop)
    {
        height = Math.Clamp(height, LeastHeight, MostHeight);
        var items = Items;
        double by = fromTop ? height - Height : 0;
        if (Items.Count > 0)
        {
            double top = Math.Max(0, Items.Min(i => i.Bounds.Top)), bottom = Math.Min(Height, Items.Max(i => i.Bounds.Bottom)), needs = bottom - top;
            if (needs > height && needs > 1)
            {
                double f = height / needs, middle = (Items.Min(i => i.Bounds.Left) + Items.Max(i => i.Bounds.Right)) / 2;
                return this with { Height = height, Items = [.. Items.Select(i => i.Scaled(f, new Point(middle, top)).Moved(0, -top))] };
            }
            by = Math.Clamp(by, -top, Math.Max(-top, height - bottom));
        }
        if (by != 0) items = [.. Items.Select(i => i.Moved(0, by))];
        return this with { Height = height, Items = items };
    }

    /// <summary>The widest a picture is when it is put in.</summary>
    public const double UsualWidth = 640;
    private const double Gap = 12;

    private static SpaceItem Fitted(SpaceItem i, double width, double height)
    {
        var b = i.Bounds;
        double by = Math.Min(1, Math.Min(width / b.Width, height / b.Height));
        i = by < 1 ? i.Scaled(by, default) : i;
        return i.Moved(-i.Bounds.X, -i.Bounds.Y);
    }

    /// <summary>A space for a picture, as high as that is.</summary>
    public static Space Around(SpaceItem picture, double room)
    {
        picture = Fitted(picture, Math.Min(UsualWidth, room), MostHeight);
        return new Space { Height = Math.Max(LeastHeight, Math.Ceiling(picture.Bounds.Height)), Width = Math.Min(room, picture.Bounds.Right), Items = [picture] };
    }

    /// <summary>With one more picture: beside what is there when there is room, else below it.</summary>
    public Space Adding(SpaceItem picture, double room)
    {
        if (Items.Count == 0)
        {
            var only = Fitted(picture, Math.Min(UsualWidth, room), MostHeight);
            return this with { Items = [only], Height = Math.Max(Height, Math.Ceiling(only.Bounds.Height)), Width = Math.Max(Width, only.Bounds.Right) };
        }
        var last = Items[^1].Bounds;
        double left = Items.Where(i => i.Bounds.Bottom > last.Top + 1 && i.Bounds.Top < last.Bottom - 1).Max(i => i.Bounds.Right) + Gap, top = Math.Clamp(last.Top, 0, Height);
        double high = Math.Max(last.Height, Math.Min(120, Height - top));
        var beside = Fitted(picture, Math.Min(UsualWidth, Math.Max(1, room - left)), high);
        // Not so small that nothing can be seen of it
        if (left < room && beside.Bounds.Width >= Math.Min(picture.Bounds.Width, 110)) return Put(beside.Moved(left, top));
        return Put(Fitted(picture, Math.Min(UsualWidth, room), MostHeight).Moved(0, Math.Max(0, Items.Max(i => i.Bounds.Bottom)) + Gap));

        Space Put(SpaceItem i) => this with { Items = [.. Items, i], Height = Math.Max(Height, Math.Ceiling(i.Bounds.Bottom)), Width = Math.Max(Width, i.Bounds.Right) };
    }

    // ---- As it is kept ------------------------------------------------------------------------------------------------

    public static string N(double value) => Math.Round(value, 2).ToString(CultureInfo.InvariantCulture);

    public string Xml()
    {
        var text = new StringBuilder();
        using (var w = XmlWriter.Create(text, new XmlWriterSettings { OmitXmlDeclaration = true, NewLineHandling = NewLineHandling.Entitize })) Write(w);
        return text.ToString();
    }

    internal void Write(XmlWriter w)
    {
        w.WriteStartElement("sp");
        w.WriteAttributeString("h", N(Height));
        if (Width > 0) w.WriteAttributeString("w", N(Width));
        if (Fill != null) w.WriteAttributeString("c", Fill);
        foreach (var i in Items)
        {
            // Named like the other pictures of a note, for whoever looks up which ones it needs
            w.WriteStartElement(i.Kind == SpaceKind.Picture ? "img" : "sh");
            if (i.Kind == SpaceKind.Picture) w.WriteAttributeString("id", i.Id); else w.WriteAttributeString("k", i.Kind.ToString());
            void Put(string name, double value, double usual = 0) { if (value != usual) w.WriteAttributeString(name, Math.Round(value, name[0] == 'u' ? 5 : 2).ToString(CultureInfo.InvariantCulture)); }
            Put("x", i.X); Put("y", i.Y); Put("w", i.Width); Put("h", i.Height); Put("a", i.Angle);
            if (i.FlipX) w.WriteAttributeString("fx", "1");
            if (i.FlipY) w.WriteAttributeString("fy", "1");
            Put("ul", i.Crop.Left); Put("ut", i.Crop.Top); Put("ur", i.Crop.Right); Put("ub", i.Crop.Bottom);
            if (i.Color != null) w.WriteAttributeString("c", i.Color);
            if (i.Fill != null) w.WriteAttributeString("f", i.Fill);
            Put("t", i.Thick); Put("o", i.Opacity, 1); Put("z", i.Size);
            if (i.Bold) w.WriteAttributeString("b", "1");
            if (i.Italic) w.WriteAttributeString("i", "1");
            if (i.Align != ParaAlign.Left) w.WriteAttributeString("al", i.Align.ToString());
            if (i.Points.Length > 0) w.WriteAttributeString("p", i.Points);
            if (i.Text.Length > 0) w.WriteString(DocXml.Clean(i.Text));
            w.WriteEndElement();
        }
        w.WriteEndElement();
    }

    public static Space Read(string? xml)
    {
        if (string.IsNullOrEmpty(xml)) return new Space();
        try { return Read(XElement.Parse(xml, LoadOptions.PreserveWhitespace)); }
        catch (XmlException) { return new Space(); }
    }

    internal static Space Read(XElement e)
    {
        static double Number(XElement e, string name, double usual = 0) =>
            double.TryParse((string?)e.Attribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : usual;
        static bool Is(XElement e, string name) => (string?)e.Attribute(name) == "1";
        var items = new List<SpaceItem>();
        foreach (var i in e.Elements())
        {
            var kind = SpaceKind.Picture;
            if (i.Name.LocalName != "img" && (i.Name.LocalName != "sh" || !Enum.TryParse((string?)i.Attribute("k"), out kind) || !Enum.IsDefined(kind) || kind == SpaceKind.Picture)) continue;
            items.Add(new SpaceItem
            {
                Kind = kind, Id = (string?)i.Attribute("id") ?? "", X = Number(i, "x"), Y = Number(i, "y"), Width = Number(i, "w"), Height = Number(i, "h"), Angle = Number(i, "a"), FlipX = Is(i, "fx"), FlipY = Is(i, "fy"),
                Crop = new Crop(Number(i, "ul"), Number(i, "ut"), Number(i, "ur"), Number(i, "ub")), Color = (string?)i.Attribute("c"), Fill = (string?)i.Attribute("f"), Thick = Number(i, "t"), Opacity = Number(i, "o", 1),
                Size = Number(i, "z"), Bold = Is(i, "b"), Italic = Is(i, "i"), Align = Enum.TryParse<ParaAlign>((string?)i.Attribute("al"), out var align) && Enum.IsDefined(align) ? align : ParaAlign.Left,
                Points = (string?)i.Attribute("p") ?? "", Text = i.Value,
            }.Sound());
        }
        return new Space
        {
            Height = Math.Clamp(Number(e, "h", UsualHeight), LeastHeight, MostHeight), Width = Math.Clamp(Number(e, "w"), 0, SpaceItem.Most), Fill = NoteColor.Parse((string?)e.Attribute("c")) != null ? (string?)e.Attribute("c") : null,
            Items = items,
        };
    }
}

/// <summary>A place in a note for pictures, as wide as the note.</summary>
public sealed class SpaceBlock : NoteBlock
{
    public Space Space { get; set; } = new();
}
