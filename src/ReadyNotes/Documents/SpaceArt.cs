using System.Globalization;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ReadyNotes.Core;

namespace ReadyNotes.Documents;

/// <summary>Draws a picture space: in the editor, and as one flat picture for paper, files and other programs.</summary>
public sealed class SpaceArt(Func<string, BitmapSource?> pictures, Brush ink, FontFamily font)
{
    /// <summary>The room above and below what lies in the space. While it is worked in, lines go through the middle of it.</summary>
    public const double Edge = 9;
    /// <summary>Between the edge of a text box and its words.</summary>
    public const double PadX = 7, PadY = 4;

    private readonly Dictionary<int, (SpaceItem[] Below, string? Fill, Color Ink, BitmapSource Image, Rect At)> _blurred = [];

    /// <summary>The words of this one aren't drawn, because they are being written.</summary>
    public int Silent { get; set; } = -1;

    private string? _ground;

    public void Draw(DrawingContext d, Space space) { _ground = space.Fill; Draw(d, space, space.Items.Count); }

    // A blurred spot has everything below it blurred in it, and what is below is left out there. So nothing sharp shines through.
    private void Draw(DrawingContext d, Space space, int count)
    {
        int from = 0;
        for (int k = count - 1; k >= 0; k--)
        {
            if (!space.Items[k].Hides) continue;
            var spot = Turned(new RectangleGeometry(space.Items[k].Box), space.Items[k]);
            var (image, at) = Blurred(space, k);
            d.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(-1e5, -1e5, 2e5, 2e5)), spot));
            Draw(d, space, k);
            d.Pop();
            if (image != null)
            {
                // A little over its edge, or a fine line of what is below shows around it
                var over = space.Items[k].Box;
                over.Inflate(0.6, 0.6);
                d.PushClip(Turned(new RectangleGeometry(over), space.Items[k]));
                d.DrawImage(image, at);
                d.Pop();
            }
            from = k + 1;
            break;
        }
        for (int i = from; i < count; i++) One(d, space.Items[i], i != Silent);
    }

    private static Geometry Turned(Geometry g, SpaceItem i)
    {
        if (i.Angle != 0) g.Transform = new RotateTransform(i.Angle, i.Middle.X, i.Middle.Y);
        return g;
    }

    /// <summary>The outline of a shape in its box, before it is turned.</summary>
    public static Geometry Shape(SpaceKind kind, Rect r)
    {
        static Geometry Around(params Point[] points)
        {
            var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(points[0], true, true); c.PolyLineTo(points.Skip(1).ToList(), true, true); }
            return g;
        }
        switch (kind)
        {
            case SpaceKind.Oval: return new EllipseGeometry(r);
            case SpaceKind.Round: double corner = Math.Min(16, Math.Min(r.Width, r.Height) / 4); return new RectangleGeometry(r, corner, corner);
            case SpaceKind.Triangle: return Around(new(r.X + r.Width / 2, r.Y), r.BottomRight, r.BottomLeft);
            case SpaceKind.Diamond: return Around(new(r.X + r.Width / 2, r.Y), new(r.Right, r.Y + r.Height / 2), new(r.X + r.Width / 2, r.Bottom), new(r.X, r.Y + r.Height / 2));
            case SpaceKind.Star:
                // The points of a star on a circle, spread so that it fills its box
                var star = Enumerable.Range(0, 10).Select(n => (Math.Sin(n * Math.PI / 5) * (n % 2 == 0 ? 1 : 0.4), -Math.Cos(n * Math.PI / 5) * (n % 2 == 0 ? 1 : 0.4))).ToList();
                double left = star.Min(p => p.Item1), top = star.Min(p => p.Item2), wide = star.Max(p => p.Item1) - left, high = star.Max(p => p.Item2) - top;
                return Around([.. star.Select(p => new Point(r.X + (p.Item1 - left) / wide * r.Width, r.Y + (p.Item2 - top) / high * r.Height))]);
            case SpaceKind.Bubble:
                double tail = r.Height * 0.24, body = r.Bottom - tail, c = Math.Min(14, Math.Min(r.Width, body - r.Y) / 4);
                var b = new StreamGeometry();
                using (var g = b.Open())
                {
                    void Corner(double x, double y) => g.ArcTo(new Point(x, y), new Size(c, c), 0, false, SweepDirection.Clockwise, true, true);
                    void To(double x, double y) => g.LineTo(new Point(x, y), true, true);
                    g.BeginFigure(new Point(r.X + c, r.Y), true, true);
                    To(r.Right - c, r.Y); Corner(r.Right, r.Y + c);
                    To(r.Right, body - c); Corner(r.Right - c, body);
                    To(r.X + r.Width * 0.42, body); To(r.X + r.Width * 0.14, r.Bottom); To(r.X + r.Width * 0.22, body);
                    To(r.X + c, body); Corner(r.X, body - c);
                    To(r.X, r.Y + c); Corner(r.X + c, r.Y);
                }
                return b;
            default: return new RectangleGeometry(r);
        }
    }

    /// <summary>The way of a pen, smoothed.</summary>
    public static Geometry Way(SpaceItem i)
    {
        var points = i.Path().Select(p => new Point(i.X + p.X * i.Width, i.Y + p.Y * i.Height)).ToList();
        var g = new StreamGeometry();
        if (points.Count == 0) return g;
        using var c = g.Open();
        c.BeginFigure(points[0], false, false);
        if (points.Count == 1) c.LineTo(points[0] + new Vector(0.1, 0), true, true);
        for (int n = 1; n < points.Count - 1; n++) c.QuadraticBezierTo(points[n], new Point((points[n].X + points[n + 1].X) / 2, (points[n].Y + points[n + 1].Y) / 2), true, true);
        if (points.Count > 1) c.LineTo(points[^1], true, true);
        return g;
    }

    private static Pen? Line(SpaceItem i)
    {
        if (i.Thick <= 0 || NoteColor.Brush(i.Color) is not { } color) return null;
        return new Pen(color, i.Thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = i.Kind is SpaceKind.Box or SpaceKind.Picture ? PenLineJoin.Miter : PenLineJoin.Round };
    }

    private void One(DrawingContext d, SpaceItem i, bool words)
    {
        int pops = 0;
        if (i.Opacity < 1) { d.PushOpacity(i.Opacity); pops++; }
        if (!i.IsLine && i.Angle != 0) { d.PushTransform(new RotateTransform(i.Angle, i.Middle.X, i.Middle.Y)); pops++; }
        if (i.FlipX || i.FlipY) { d.PushTransform(new ScaleTransform(i.FlipX ? -1 : 1, i.FlipY ? -1 : 1, i.Middle.X, i.Middle.Y)); pops++; }
        var box = i.Box;
        switch (i.Kind)
        {
            case SpaceKind.Picture:
                if (pictures(i.Id) is { } picture)
                {
                    if (i.Crop.IsNone) d.DrawImage(picture, box);
                    else { d.PushClip(new RectangleGeometry(box)); d.DrawImage(picture, Whole(i)); d.Pop(); }
                }
                else
                {
                    d.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x20, 0x80, 0x80, 0x80)), new Pen(Brushes.Gray, 1) { DashStyle = DashStyles.Dash }, box);
                    var missing = Words("Picture missing", 9, false, true, Brushes.Gray, box.Width);
                    d.DrawText(missing, new Point(box.X + 6, box.Y + 4));
                }
                if (Line(i) is { } frame) d.DrawRectangle(null, frame, box);
                break;
            case SpaceKind.Line or SpaceKind.Arrow or SpaceKind.Arrows:
                if (Line(i) is not { } pen) break;
                Point from = new(i.X, i.Y), to = new(i.X + i.Width, i.Y + i.Height);
                var way = to - from;
                if (way.Length < 0.5) break;
                double head = Math.Min(Math.Max(9, i.Thick * 3.4), way.Length * (i.Kind == SpaceKind.Arrows ? 0.45 : 0.9));
                var one = way / way.Length;
                var side = new Vector(-one.Y, one.X);
                void Head(Point tip, Vector dir)
                {
                    var g = new StreamGeometry();
                    using (var c = g.Open()) { c.BeginFigure(tip, true, true); c.LineTo(tip - dir * head + side * head * 0.48, false, false); c.LineTo(tip - dir * head * 0.8, false, false); c.LineTo(tip - dir * head - side * head * 0.48, false, false); }
                    d.DrawGeometry(pen.Brush, null, g);
                }
                // The line ends inside its head, or its round end would stand out at the tip
                Point a = i.Kind == SpaceKind.Arrows ? from + one * head * 0.8 : from, z = i.Kind == SpaceKind.Line ? to : to - one * head * 0.8;
                if (i.Kind != SpaceKind.Line) { pen.EndLineCap = PenLineCap.Flat; Head(to, one); }
                if (i.Kind == SpaceKind.Arrows) { pen.StartLineCap = PenLineCap.Flat; Head(from, -one); }
                if ((z - a) * one > 0) d.DrawLine(pen, a, z);
                break;
            case SpaceKind.Pen or SpaceKind.Marker:
                d.DrawGeometry(null, Line(i), Way(i));
                break;
            case SpaceKind.Text:
                if (NoteColor.Brush(i.Fill) is { } paper || i.Thick > 0) d.DrawRectangle(NoteColor.Brush(i.Fill), i.Thick > 0 ? new Pen(NoteColor.Brush(i.Color) ?? ink, i.Thick) : null, box);
                if (words && i.Text.Length > 0) d.DrawText(Words(i, InkOf(i, _ground)), new Point(box.X + PadX, box.Y + PadY));
                break;
            case SpaceKind.Step:
                var back = NoteColor.Parse(i.Color) ?? Colors.Firebrick;
                double r = Math.Min(box.Width, box.Height) / 2;
                d.DrawEllipse(new SolidColorBrush(back), new Pen(Brushes.White, Math.Max(1, r * 0.09)), i.Middle, r, r);
                var number = Words(i.Text, r * (i.Text.Length > 2 ? 0.72 : i.Text.Length > 1 ? 0.9 : 1.1) / NoteLook.PxPerPt, true, false, Light(back) ? Brushes.Black : Brushes.White, 0);
                d.DrawText(number, new Point(i.Middle.X - number.Width / 2, i.Middle.Y - number.Height / 2));
                break;
            case SpaceKind.Sticker:
                if (Stickers.Of(i.Text) is { } sticker) sticker.Draw(d, box);
                else d.DrawRectangle(null, new Pen(Brushes.Gray, 1) { DashStyle = DashStyles.Dash }, box); // one from a later version
                break;
            default:
                d.DrawGeometry(NoteColor.Brush(i.Fill), Line(i), Shape(i.Kind, box));
                break;
        }
        for (; pops > 0; pops--) d.Pop();
    }

    /// <summary>Words that have no color of their own are black or white where there is a color behind them, whichever can be read there.</summary>
    /// <param name="ground">The color of the space.</param>
    public Brush InkOf(SpaceItem i, string? ground) =>
        NoteColor.Brush(i.Color) ?? ((NoteColor.Parse(i.Fill) is { A: > 127 } own ? own : NoteColor.Parse(ground)) is { A: > 127 } paper ? Light(paper) ? Brushes.Black : Brushes.White : ink);

    public static bool Light(Color c) => 0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 150;

    /// <summary>Where the whole picture would be of which this shows a part.</summary>
    public static Rect Whole(SpaceItem i)
    {
        double width = i.Width / i.Crop.Across, height = i.Height / i.Crop.Down;
        return new Rect(i.X - i.Crop.Left * width, i.Y - i.Crop.Top * height, width, height);
    }

    private FormattedText Words(SpaceItem i, Brush brush) => Words(i.Text, i.Size, i.Bold, i.Italic, brush, i.Width - 2 * PadX, i.Align);

    private FormattedText Words(string text, double size, bool bold, bool italic, Brush brush, double width, ParaAlign align = ParaAlign.Left)
    {
        var made = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(font, italic ? FontStyles.Italic : FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal),
            Math.Max(1, size * NoteLook.PxPerPt), brush, 1) { TextAlignment = DocBuilder.Align(align) };
        if (width > 0) made.MaxTextWidth = Math.Max(4, width);
        return made;
    }

    /// <summary>How high a text box has to be for its words.</summary>
    public double HeightFor(SpaceItem i) => Math.Ceiling(Words(i with { Text = i.Text.Length == 0 ? "A" : i.Text.EndsWith('\n') ? i.Text + "A" : i.Text }, Brushes.Black).Height + 2 * PadY);

    // ---- Blurring -----------------------------------------------------------------------------------------------------

    private (BitmapSource? Image, Rect At) Blurred(Space space, int index)
    {
        var i = space.Items[index];
        var below = space.Items.Take(index + 1).ToArray();
        var color = (ink as SolidColorBrush)?.Color ?? Colors.Black;
        if (_blurred.TryGetValue(index, out var known) && known.Fill == space.Fill && known.Ink == color && known.Below.SequenceEqual(below)) return (known.Image, known.At);

        double strength = Math.Max(2, i.Thick), more = i.Kind == SpaceKind.Blur ? strength * 2.5 : 0;
        var at = i.Bounds;
        at.Inflate(more + 1, more + 1);
        at = new Rect(Math.Floor(at.X), Math.Floor(at.Y), Math.Ceiling(at.Width) + 1, Math.Ceiling(at.Height) + 1);
        double fine = Math.Min(1, Math.Sqrt(3_000_000 / (at.Width * at.Height)));
        int width = Math.Max(1, (int)Math.Round(at.Width * fine)), height = Math.Max(1, (int)Math.Round(at.Height * fine));
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.LowQuality);
        using (var d = visual.RenderOpen())
        {
            d.PushTransform(new MatrixTransform(fine, 0, 0, fine, -at.X * fine, -at.Y * fine));
            if (NoteColor.Brush(space.Fill) is { } fill) d.DrawRectangle(fill, null, at);
            Draw(d, space, index);
            d.Pop();
        }
        var seen = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        seen.Render(visual);
        var pixels = new byte[width * height * 4];
        seen.CopyPixels(pixels, width * 4, 0);
        if (i.Kind == SpaceKind.Blur) Blur(pixels, width, height, Math.Max(1, (int)Math.Round(strength * fine)));
        else Mosaic(pixels, width, height, Math.Max(3, (int)Math.Round(strength * 1.6 * fine)));
        var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
        image.Freeze();
        _blurred[index] = (below, space.Fill, color, image, at);
        return (image, at);
    }

    // Three times the average of what is around each dot comes close to a real blur
    private static void Blur(byte[] p, int width, int height, int radius)
    {
        var other = new byte[p.Length];
        for (int n = 0; n < 3; n++)
        {
            Average(p, other, width, height, 4, width * 4, radius);
            Average(other, p, height, width, width * 4, 4, radius);
        }
    }

    private static void Average(byte[] from, byte[] to, int length, int lines, int step, int next, int radius)
    {
        int size = 2 * radius + 1;
        for (int line = 0; line < lines; line++)
            for (int c = 0; c < 4; c++)
            {
                int start = line * next + c, sum = 0;
                int At(int i) => from[start + Math.Clamp(i, 0, length - 1) * step];
                for (int i = -radius; i <= radius; i++) sum += At(i);
                for (int i = 0; i < length; i++)
                {
                    to[start + i * step] = (byte)(sum / size);
                    sum += At(i + radius + 1) - At(i - radius);
                }
            }
    }

    private static void Mosaic(byte[] p, int width, int height, int block)
    {
        for (int top = 0; top < height; top += block)
            for (int left = 0; left < width; left += block)
            {
                int right = Math.Min(width, left + block), bottom = Math.Min(height, top + block), count = (right - left) * (bottom - top);
                for (int c = 0; c < 4; c++)
                {
                    int sum = 0;
                    for (int y = top; y < bottom; y++) for (int x = left; x < right; x++) sum += p[(y * width + x) * 4 + c];
                    byte mean = (byte)(sum / count);
                    for (int y = top; y < bottom; y++) for (int x = left; x < right; x++) p[(y * width + x) * 4 + c] = mean;
                }
            }
    }

    // ---- As one picture -----------------------------------------------------------------------------------------------

    /// <summary>Reads a picture for drawing. Very large ones are read smaller: more can't be seen, and takes a lot of memory.</summary>
    public static BitmapSource? Load(byte[]? data, int most = 3000)
    {
        if (data == null) return null;
        try
        {
            var frame = BitmapFrame.Create(new MemoryStream(data), BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            var picture = new BitmapImage();
            picture.BeginInit();
            picture.CacheOption = BitmapCacheOption.OnLoad;
            if (frame.PixelWidth > most && frame.PixelWidth >= frame.PixelHeight) picture.DecodePixelWidth = most;
            else if (frame.PixelHeight > most) picture.DecodePixelHeight = most;
            picture.StreamSource = new MemoryStream(data);
            picture.EndInit();
            picture.Freeze();
            return picture;
        }
        catch (Exception e) when (e is NotSupportedException or IOException or FileFormatException or ArgumentException or InvalidOperationException or OverflowException or System.Runtime.InteropServices.COMException)
        {
            Log.Warn("A picture in a note couldn't be shown", e);
            return null;
        }
    }

    /// <summary>How large the flat picture of a space is on paper.</summary>
    /// <param name="edges">With the room above and below it.</param>
    public static Size SizeOf(Space space, double width, bool edges)
    {
        double scale = Math.Min(1, width / Math.Max(1, space.Width));
        return new Size(width, space.Height * scale + (edges ? 2 * Edge : 0));
    }

    /// <summary>
    /// The space as one picture, as it looks on white paper: what is blurred in it can't be made sharp again. See-through
    /// where nothing is.
    /// </summary>
    /// <param name="edges">With the room above and below it.</param>
    /// <param name="fine">Dots of the picture for each one on the screen.</param>
    public static BitmapSource Flat(Space space, INoteImages images, double width, bool edges, double fine, string font = "Segoe UI")
    {
        BitmapSource Make()
        {
            var size = SizeOf(space, width, edges);
            double scale = Math.Min(1, width / Math.Max(1, space.Width)), dots = Math.Min(fine, Math.Min(Math.Sqrt(24e6 / (size.Width * size.Height)), 9000 / Math.Max(size.Width, size.Height)));
            var read = new Dictionary<string, BitmapSource?>();
            var art = new SpaceArt(id => read.TryGetValue(id, out var known) ? known : read[id] = Load(images.Get(id)), Brushes.Black, NoteStyles.Font(font));
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (var d = visual.RenderOpen())
            {
                d.PushTransform(new ScaleTransform(dots, dots));
                double edge = edges ? Edge : 0;
                Ground(d, space, new Rect(size), edge / 2, onPaper: true);
                d.PushClip(new RectangleGeometry(new Rect(0, edge / 2, size.Width, size.Height - edge)));
                d.PushTransform(new MatrixTransform(scale, 0, 0, scale, 0, edge));
                art.Draw(d, space);
                d.Pop(); d.Pop(); d.Pop();
            }
            var made = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(size.Width * dots)), Math.Max(1, (int)Math.Ceiling(size.Height * dots)), 96, 96, PixelFormats.Pbgra32);
            made.Render(visual);
            made.Freeze();
            return made;
        }
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA) return Make();
        // Backups are made on a thread that Windows doesn't let draw
        BitmapSource? flat = null;
        Exception? problem = null;
        var thread = new Thread(() =>
        {
            try { flat = Make(); } catch (Exception e) { problem = e; }
            System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();
        }) { IsBackground = true, Name = "Picture" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return flat ?? throw new InvalidOperationException("A picture space couldn't be drawn", problem);
    }

    /// <summary>The color of a space, up to so far from its upper and lower edge.</summary>
    public static void Ground(DrawingContext d, Space space, Rect all, double away, bool onPaper = false)
    {
        if (NoteColor.Brush(onPaper ? NoteColor.OnPaper(space.Fill) : space.Fill) is { } fill && all.Height > 2 * away) d.DrawRectangle(fill, null, new Rect(all.X, all.Y + away, all.Width, all.Height - 2 * away));
    }

    // ---- For files and other programs -----------------------------------------------------------------------------------

    private sealed class Made(INoteImages others) : INoteImages
    {
        private readonly Dictionary<string, byte[]> _made = [];
        public byte[]? Get(string id) => _made.TryGetValue(id, out var data) ? data : others.Get(id);
        public string Add(byte[] data)
        {
            var id = Convert.ToHexStringLower(SHA256.HashData(data))[..32];
            _made[id] = data;
            return id;
        }
    }

    public static bool HasSpaces(IEnumerable<NoteBlock> blocks) => blocks.Any(b => b switch
    {
        SpaceBlock => true, ListBlock l => l.Items.Any(HasSpaces), TableBlock t => t.Rows.Any(r => r.Any(c => HasSpaces(c.Blocks))), _ => false,
    });

    /// <summary>The note with an ordinary picture in the place of each picture space, for what knows only those.</summary>
    /// <param name="full">How wide the text is there, when the spaces are to go over all of it. Without it they are as wide as what is in them.</param>
    public static (NoteDoc Doc, INoteImages Images) Flatten(NoteDoc doc, INoteImages images, double? full = null, string font = "Segoe UI")
    {
        if (!HasSpaces(doc.Blocks)) return (doc, images);
        var all = new Made(images);
        List<NoteBlock> Flat(List<NoteBlock> blocks, bool top)
        {
            var made = new List<NoteBlock>();
            foreach (var block in blocks)
                switch (block)
                {
                    case SpaceBlock s:
                        if (s.Space.Items.Count == 0 && s.Space.Fill == null) break;
                        bool wide = top && full != null || s.Space.Items.Count == 0;
                        double width = wide ? full ?? 640 : Math.Clamp(s.Space.Reach, 8, full ?? 900);
                        var one = new Para();
                        one.Inlines.Add(new ImageInline { Id = all.Add(DocReader.Png(SpaceArt.Flat(s.Space, all, width, wide, 2, font))), Width = Math.Round(width, 1) });
                        made.Add(one);
                        break;
                    case ListBlock l when HasSpaces([l]):
                        var list = new ListBlock { Marker = l.Marker, Start = l.Start };
                        foreach (var item in l.Items) list.Items.Add(Flat(item, false));
                        made.Add(list);
                        break;
                    case TableBlock t when HasSpaces([t]):
                        made.Add(t.With(b => Flat(b, false)));
                        break;
                    default: made.Add(block); break;
                }
            return made;
        }
        var flat = new NoteDoc(Flat(doc.Blocks, true)) { Page = doc.Page };
        flat.Stickies.AddRange(doc.Stickies);
        return (flat, all);
    }
}
