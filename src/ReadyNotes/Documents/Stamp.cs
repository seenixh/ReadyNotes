using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ReadyNotes.Documents;

/// <summary>
/// A sticker on a note, over its text, as it is kept with the note. Stamped on a word it goes along with that word;
/// stamped where nothing is written it stays beside its line. A picture that was detached from its picture space is one too.
/// </summary>
public sealed record Stamp
{
    public const double Least = 10, Most = 2000;

    public string Id { get; init; } = Sticky.NewId();
    /// <summary>Which sticker it is: a name out of <see cref="Stickers"/>.</summary>
    public string Name { get; init; } = "";
    /// <summary>Of a detached picture: first the picture itself, upright, and then what lies on it, like blurred spots and arrows. A sticker has none.</summary>
    public IReadOnlyList<SpaceItem> Pieces { get; init; } = [];
    public bool IsPicture => Pieces.Count > 0;
    /// <summary>What its text boxes say.</summary>
    public IEnumerable<string> Texts => Pieces.Where(p => p.Kind == SpaceKind.Text && p.Text.Trim().Length > 0).OrderBy(p => p.Y).ThenBy(p => p.X).Select(p => p.Text);
    /// <summary>Whether <see cref="X"/> counts from the word it is on. Else it counts from the left edge of the text.</summary>
    public bool ByWord { get; init; }
    /// <summary>Its upper left corner and its size before it is turned, in 1/96 inch at a zoom of 100%.</summary>
    public double X { get; init; }
    /// <summary>How far below the top of its word or line.</summary>
    public double Below { get; init; }
    public double Width { get; init; }
    public double Height { get; init; }
    /// <summary>How far it is turned to the right about its middle, in degrees.</summary>
    public double Angle { get; init; }
    public bool FlipX { get; init; }
    public bool FlipY { get; init; }
    /// <summary>1 can't be seen through.</summary>
    public double Opacity { get; init; } = 1;
    /// <summary>The word or line: the number of the paragraph, and how many characters into it.</summary>
    public int Paragraph { get; init; }
    public int At { get; init; }

    /// <summary>As it can be shown, whatever a file says.</summary>
    public Stamp Sound()
    {
        // A picture keeps its shape
        double by = IsPicture && Math.Max(Width, Height) > Most ? Most / Math.Max(Width, Height) : 1;
        return (this with { Width = Width * by, Height = Height * by }).InBounds();
    }

    private Stamp InBounds() => this with
    {
        Id = Id.Length > 0 ? Id : Sticky.NewId(), X = Math.Clamp(X, -100_000, 100_000), Below = Math.Clamp(Below, -100_000, 100_000),
        Width = Math.Clamp(Width, Least, Most), Height = Math.Clamp(Height, Least, Most), Angle = SpaceItem.Norm(Angle), Opacity = Opacity is > 0 and < 1 ? Math.Max(0.05, Opacity) : 1,
        Paragraph = Math.Max(0, Paragraph), At = Math.Max(0, At),
    };

    /// <summary>A picture out of a picture space, with what lies on it. Where it goes is still to be said.</summary>
    public static Stamp Of(SpaceItem picture, IEnumerable<SpaceItem> on)
    {
        var upright = picture with { X = 0, Y = 0, Angle = 0, FlipX = false, FlipY = false, Opacity = 1 };
        return new Stamp
        {
            Pieces = [upright, .. on.Select(p => p.Along(picture, upright))], Width = picture.Width, Height = picture.Height,
            Angle = picture.Angle, FlipX = picture.FlipX, FlipY = picture.FlipY, Opacity = picture.Opacity,
        };
    }

    /// <summary>It as a piece like those in picture spaces, in this box. Of a picture without what lies on it.</summary>
    public SpaceItem In(Rect box) => IsPicture ? Pieces[0] with { X = box.X, Y = box.Y, Width = box.Width, Height = box.Height, Angle = Angle, FlipX = FlipX, FlipY = FlipY, Opacity = Opacity } : new() { Kind = SpaceKind.Sticker, Text = Name, X = box.X, Y = box.Y, Width = box.Width, Height = box.Height, Angle = Angle, FlipX = FlipX, FlipY = FlipY, Opacity = Opacity };

    /// <summary>The same with what lies on it.</summary>
    public IReadOnlyList<SpaceItem> All(Rect box) => In(box) is var it && IsPicture ? [it, .. Pieces.Skip(1).Select(p => p.Along(Pieces[0], it))] : [it];

    private Rect Own => new(0, 0, Width, Height);

    // What lies on a picture can stand out from it, and lines are wider than their way
    private static Rect Seen(SpaceItem i) => i.Bounds is var b && i.Thick > 0 && !i.Hides ? Rect.Inflate(b, i.IsLine ? Math.Max(9, i.Thick * 3.4) / 2 : i.Thick / 2, i.IsLine ? Math.Max(9, i.Thick * 3.4) / 2 : i.Thick / 2) : b;

    /// <summary>It as a picture space that is just as large as it, and where that goes, seen from its own upper left corner.</summary>
    public (Space Space, Rect Box) AsSpace()
    {
        var all = All(Own);
        var box = all.Select(Seen).Aggregate(Rect.Union);
        return (new Space { Height = box.Height, Width = box.Width, Items = [.. all.Select(i => i.Moved(-box.X, -box.Y))] }, box);
    }

    private static readonly SpaceArt Art = new(_ => null, Brushes.Black, new FontFamily("Segoe UI"));

    /// <param name="art">Draws the picture, when it is one.</param>
    public void Draw(DrawingContext d, Rect box, SpaceArt? art = null)
    {
        if (!IsPicture) { Art.Draw(d, new Space { Items = [In(box)] }); return; }
        // At its own size, however large the note is shown: a blurred spot is as strong then
        d.PushTransform(new MatrixTransform(box.Width / Width, 0, 0, box.Height / Height, box.X, box.Y));
        (art ?? Art).Draw(d, new Space { Items = All(Own) });
        d.Pop();
    }

    /// <summary>It as a picture that can be seen through around it, for programs that don't know stickers, and where that goes from its upper left corner.</summary>
    /// <param name="images">Where a picture comes from. What is blurred on it can't be made sharp again in the flat one.</param>
    public (BitmapSource Picture, Rect Box) Flat(double fine = 3, INoteImages? images = null, string font = "Segoe UI")
    {
        if (IsPicture && images != null) return AsSpace() is var (space, whole) ? (SpaceArt.Flat(space, images, whole.Width, edges: false, fine, font), whole) : default;
        var box = In(new Rect(0, 0, Width, Height)).Bounds;
        fine = Math.Min(fine, 3000 / Math.Max(box.Width, box.Height));
        var visual = new DrawingVisual();
        using (var d = visual.RenderOpen())
        {
            d.PushTransform(new MatrixTransform(fine, 0, 0, fine, -box.X * fine, -box.Y * fine));
            Draw(d, new Rect(0, 0, Width, Height));
        }
        var picture = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(box.Width * fine)), Math.Max(1, (int)Math.Ceiling(box.Height * fine)), 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        picture.Freeze();
        return (picture, box);
    }

    /// <summary>
    /// The note with its stickers in the text, each at the word or line it belongs to, for what writes the note elsewhere.
    /// The note itself stays as it is.
    /// </summary>
    public static NoteDoc IntoText(NoteDoc doc)
    {
        if (doc.Stamps.Count == 0) return doc;
        var paras = NoteDoc.Paras(doc.Blocks).ToList();
        List<NoteBlock> blocks = doc.Blocks;
        if (paras.Count == 0) { paras.Add(new Para()); blocks = [.. blocks, paras[0]]; }
        var with = doc.Stamps.GroupBy(s => Math.Min(s.Paragraph, paras.Count - 1)).ToDictionary(g => paras[g.Key], g => With(paras[g.Key], g));
        var all = new NoteDoc(Copy(blocks)) { Page = doc.Page };
        all.Stickies.AddRange(doc.Stickies);
        return all;

        List<NoteBlock> Copy(List<NoteBlock> blocks) => [.. blocks.Select(b =>
        {
            switch (b)
            {
                case Para p: return with.GetValueOrDefault(p, p);
                case ListBlock l:
                    var list = new ListBlock { Marker = l.Marker, Start = l.Start };
                    list.Items.AddRange(l.Items.Select(Copy));
                    return list;
                case TableBlock t:
                    return t.With(Copy);
                default: return b;
            }
        })];
    }

    /// <summary>The note with its detached pictures in picture spaces below their lines, for files in which nothing can lie over the text. Stickers stay as they are.</summary>
    public static NoteDoc PicturesIntoSpaces(NoteDoc doc)
    {
        var left = doc.Stamps.Where(s => s.IsPicture).OrderBy(s => s.Paragraph).ThenBy(s => s.Below).ToList();
        if (left.Count == 0) return doc;
        var all = new NoteDoc { Page = doc.Page };
        all.Stickies.AddRange(doc.Stickies);
        all.Stamps.AddRange(doc.Stamps.Where(s => !s.IsPicture));
        int count = 0;
        foreach (var block in doc.Blocks)
        {
            all.Blocks.Add(block);
            count += NoteDoc.Paras([block]).Count();
            Put(s => s.Paragraph < count);
        }
        Put(_ => true);
        return all;

        void Put(Func<Stamp, bool> here)
        {
            all.Blocks.AddRange(left.Where(here).Select(s => new SpaceBlock { Space = s.AsSpace().Space }));
            left.RemoveAll(s => here(s));
        }
    }

    private static Para With(Para p, IEnumerable<Stamp> stamps)
    {
        var made = new Para { Kind = p.Kind, Align = p.Align, Indent = p.Indent, Mark = p.Mark };
        var left = new Queue<Stamp>(stamps.OrderBy(s => s.At)); // those at one place stay in their order: the last one lies on top
        int at = 0;
        foreach (var inline in p.Inlines)
        {
            if (inline is not TextInline t) { Put(at); made.Inlines.Add(inline); at++; continue; }
            int from = 0;
            while (left.Count > 0 && left.Peek().At < at + t.Text.Length)
            {
                int cut = Math.Max(from, left.Peek().At - at);
                if (cut > from) made.Inlines.Add(new TextInline { Text = t.Text[from..cut], Format = t.Format, Link = t.Link });
                made.Inlines.Add(new StampInline { Stamp = left.Dequeue() });
                from = cut;
            }
            made.Inlines.Add(from == 0 ? t : new TextInline { Text = t.Text[from..], Format = t.Format, Link = t.Link });
            at += t.Text.Length;
        }
        Put(int.MaxValue);
        return made;

        void Put(int upTo) { while (left.Count > 0 && left.Peek().At <= upTo) made.Inlines.Add(new StampInline { Stamp = left.Dequeue() }); }
    }
}

/// <summary>Where a sticker belongs in the text. Only in a note that is on its way to paper or a file: see <see cref="Stamp.IntoText"/>.</summary>
public sealed class StampInline : NoteInline
{
    public required Stamp Stamp { get; init; }
}
