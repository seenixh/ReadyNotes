using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ReadyNotes.Core;
using ReadyNotes.Documents;

namespace ReadyNotes.Services;

/// <summary>
/// Writes the pages of a note as a PDF file. It takes what each page draws, letters with the parts of the fonts they need,
/// lines, shading and pictures, and writes the same for a PDF. So a PDF looks like the page on paper, its text can be
/// searched and copied, and links work. It needs no printer.
/// </summary>
public sealed class PdfWriter
{
    private readonly MemoryStream _file = new();
    private readonly List<long> _at = [0]; // where each object starts; the first is none
    private readonly INoteImages _images;
    private readonly Dictionary<GlyphTypeface, Face> _faces = [];
    private readonly Dictionary<object, (int Object, string Name)?> _pictures = [];
    private readonly Dictionary<int, string> _states = []; // how see-through, in percent: the name of the state
    private readonly StringBuilder _page = new();
    private double _opacity = 1;

    /// <summary>A font, and what of it is used.</summary>
    private sealed class Face(GlyphTypeface font, string name, int number)
    {
        public GlyphTypeface Font { get; } = font;
        public string Name { get; } = name;
        public int Object { get; } = number;
        public bool Embeds { get; init; }
        /// <summary>The glyphs, with the letters they stand for.</summary>
        public SortedDictionary<ushort, string> Used { get; } = new() { [0] = "" };
        public int Width(ushort glyph) => (int)Math.Round(Font.AdvanceWidths[glyph] * 1000);
    }

    private PdfWriter(INoteImages images) => _images = images;

    public static byte[] Write(NoteDoc doc, string title, NoteLook look, INoteImages images, PageSetup page)
    {
        var pages = new NotePages(doc, title, look, images, page, page.Sheet, new PrintSetup(Title: false));
        if (pages.PageCount == 1 && page.Footer.Length == 0) pages = new NotePages(doc, title, look, images, page, page.Sheet, new PrintSetup(Title: false, Numbers: false)); // one page needs no number
        return new PdfWriter(images).Write(pages, title);
    }

    private byte[] Write(NotePages pages, string title)
    {
        Raw("%PDF-1.7\n%\u00E2\u00E3\u00CF\u00D3\n");
        int catalog = Reserve(), tree = Reserve(), resources = Reserve();
        var size = pages.PageSize;
        string box = $"[0 0 {N(size.Width * 0.75)} {N(size.Height * 0.75)}]";
        var kids = new List<int>();
        for (int i = 0; i < pages.PageCount; i++)
        {
            using var page = pages.GetPage(i);
            _page.Clear();
            _page.Append($"0.75 0 0 -0.75 0 {N(size.Height * 0.75)} cm\n"); // from here on as windows count: from the upper left corner
            Draw(page.Visual, Matrix.Identity);
            int contents = Stream("", Encoding.Latin1.GetBytes(_page.ToString()));
            var links = pages.LinksOn(i).Select(l => Object($"<</Type/Annot/Subtype/Link/Border[0 0 0]/Rect[{N(l.Box.Left * 0.75)} {N((size.Height - l.Box.Bottom) * 0.75)} {N(l.Box.Right * 0.75)} {N((size.Height - l.Box.Top) * 0.75)}]/A<</S/URI/URI({Escaped(l.To.AbsoluteUri)})>>>>")).ToList();
            kids.Add(Object($"<</Type/Page/Parent {tree} 0 R/MediaBox{box}/Resources {resources} 0 R/Contents {contents} 0 R{(links.Count > 0 ? $"/Annots[{string.Join(' ', links.Select(l => $"{l} 0 R"))}]" : "")}>>"));
        }
        foreach (var face in _faces.Values.Where(f => f.Embeds)) WriteFont(face);
        var fonts = string.Concat(_faces.Values.Where(f => f.Embeds).Select(f => $"/{f.Name} {f.Object} 0 R"));
        var pictures = string.Concat(_pictures.Values.Where(p => p != null).Select(p => $"/{p!.Value.Name} {p.Value.Object} 0 R"));
        var states = string.Concat(_states.Select(s => $"/{s.Value}<</ca {N(s.Key / 100.0)}/CA {N(s.Key / 100.0)}>>"));
        Object($"<</Font<<{fonts}>>/XObject<<{pictures}>>/ExtGState<<{states}>>>>", resources);
        Object($"<</Type/Pages/Count {kids.Count}/Kids[{string.Join(' ', kids.Select(k => $"{k} 0 R"))}]>>", tree);
        Object($"<</Type/Catalog/Pages {tree} 0 R/ViewerPreferences<</DisplayDocTitle true>>>>", catalog);
        int about = Object($"<</Title{Words(title)}/Producer{Words("Ready Notes " + Log.Version)}>>");

        long start = _file.Position;
        var table = new StringBuilder($"xref\n0 {_at.Count}\n0000000000 65535 f \n");
        foreach (long at in _at.Skip(1)) table.Append(CultureInfo.InvariantCulture, $"{at:0000000000} 00000 n \n");
        Raw($"{table}trailer\n<</Size {_at.Count}/Root {catalog} 0 R/Info {about} 0 R>>\nstartxref\n{start}\n%%EOF\n");
        return _file.ToArray();
    }

    // ---- Objects of the file --------------------------------------------------------------------------------------------

    private void Raw(string text) => _file.Write(Encoding.Latin1.GetBytes(text));
    private int Reserve() { _at.Add(0); return _at.Count - 1; }

    private int Object(string contents, int number = 0)
    {
        if (number == 0) number = Reserve();
        _at[number] = _file.Position;
        Raw($"{number} 0 obj\n{contents}\nendobj\n");
        return number;
    }

    private int Stream(string about, byte[] data, bool packed = false)
    {
        if (!packed)
        {
            using var small = new MemoryStream();
            using (var z = new ZLibStream(small, CompressionLevel.Optimal, leaveOpen: true)) z.Write(data);
            (data, about) = (small.ToArray(), about + "/Filter/FlateDecode");
        }
        int number = Reserve();
        _at[number] = _file.Position;
        Raw($"{number} 0 obj\n<<{about}/Length {data.Length}>>\nstream\n");
        _file.Write(data);
        Raw("\nendstream\nendobj\n");
        return number;
    }

    private static string N(double value) => double.IsFinite(value) ? Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture) : "0";
    private static string Escaped(string text) => text.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
    private static string Hex(string text) => Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text));
    private static string Words(string text) => $"<FEFF{Hex(text)}>";

    // ---- What a page draws ----------------------------------------------------------------------------------------------

    private void Draw(Visual visual, Matrix _)
    {
        if (visual is UIElement { Visibility: not Visibility.Visible }) return;
        var transform = VisualTreeHelper.GetTransform(visual)?.Value ?? Matrix.Identity;
        var offset = VisualTreeHelper.GetOffset(visual);
        transform.Translate(offset.X, offset.Y);
        double opacity = _opacity, own = VisualTreeHelper.GetOpacity(visual);
        if (own <= 0) return;
        _opacity *= own;
        Inside(transform, VisualTreeHelper.GetClip(visual), () =>
        {
            if (VisualTreeHelper.GetDrawing(visual) is { } drawing) Draw(drawing, (visual as System.Windows.Controls.Image)?.Tag as string);
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(visual); i++) if (VisualTreeHelper.GetChild(visual, i) is Visual child) Draw(child, _);
        });
        _opacity = opacity;
    }

    private void Inside(Matrix transform, Geometry? clip, Action draw)
    {
        bool plain = transform.IsIdentity && clip == null;
        if (!plain) _page.Append("q ");
        if (!transform.IsIdentity) _page.Append($"{Of(transform)} cm\n");
        if (clip != null) _page.Append(Outline(clip, out bool evenOdd)).Append(evenOdd ? "W* n\n" : "W n\n");
        draw();
        if (!plain) _page.Append("Q\n");
    }

    private static string Of(Matrix m) => $"{N(m.M11)} {N(m.M12)} {N(m.M21)} {N(m.M22)} {N(m.OffsetX)} {N(m.OffsetY)}";

    private void Draw(Drawing drawing, string? picture)
    {
        switch (drawing)
        {
            case DrawingGroup group:
                double opacity = _opacity;
                _opacity *= group.Opacity;
                Inside(group.Transform?.Value ?? Matrix.Identity, group.ClipGeometry, () => { foreach (var one in group.Children) Draw(one, picture); });
                _opacity = opacity;
                break;
            case GlyphRunDrawing { GlyphRun: { } run } letters: Letters(run, letters.ForegroundBrush); break;
            case GeometryDrawing { Geometry: { } geometry } shape: Shape(geometry, shape.Brush, shape.Pen); break;
            case ImageDrawing { ImageSource: BitmapSource source } image: Picture(source, image.Rect, picture); break;
        }
    }

    // The color of a brush; false when nothing would be seen
    private bool Ink(Brush? brush, bool line)
    {
        Color color;
        switch (brush)
        {
            case SolidColorBrush solid: color = solid.Color; break;
            case GradientBrush { GradientStops.Count: > 0 } gradient: color = gradient.GradientStops[0].Color; break;
            default: return false;
        }
        double seen = color.A / 255.0 * brush.Opacity * _opacity;
        if (seen < 0.004) return false;
        _page.Append($"/{State(seen)} gs {N(color.R / 255.0)} {N(color.G / 255.0)} {N(color.B / 255.0)} {(line ? "RG" : "rg")}\n");
        return true;
    }

    private string State(double seen)
    {
        int percent = (int)Math.Round(seen * 100);
        if (!_states.TryGetValue(percent, out var name)) _states[percent] = name = $"G{percent}";
        return name;
    }

    private void Shape(Geometry geometry, Brush? brush, Pen? pen)
    {
        var path = Outline(geometry, out bool evenOdd);
        if (path.Length == 0) return;
        if (brush != null)
        {
            _page.Append("q ");
            if (Ink(brush, false)) _page.Append(path).Append(evenOdd ? "f*\n" : "f\n");
            _page.Append("Q\n");
        }
        if (pen is not { Brush: not null, Thickness: > 0 }) return;
        _page.Append("q ");
        if (Ink(pen.Brush, true))
        {
            _page.Append($"{N(pen.Thickness)} w {(pen.StartLineCap switch { PenLineCap.Round => 1, PenLineCap.Square => 2, _ => 0 })} J {(pen.LineJoin switch { PenLineJoin.Round => 1, PenLineJoin.Bevel => 2, _ => 0 })} j ");
            if (pen.DashStyle?.Dashes is { Count: > 0 } dashes) _page.Append($"[{string.Join(' ', dashes.Select(d => N(d * pen.Thickness)))}] {N(pen.DashStyle.Offset * pen.Thickness)} d ");
            _page.Append(path).Append("S\n");
        }
        _page.Append("Q\n");
    }

    private static string Outline(Geometry geometry, out bool evenOdd)
    {
        var path = geometry as PathGeometry ?? PathGeometry.CreateFromGeometry(geometry);
        if (path.Figures.Any(f => f.Segments.Any(s => s is ArcSegment))) path = path.GetFlattenedPathGeometry(0.02, ToleranceType.Absolute);
        evenOdd = path.FillRule == FillRule.EvenOdd;
        var by = path.Transform?.Value ?? Matrix.Identity;
        var text = new StringBuilder();
        string P(Point p) { p = by.Transform(p); return $"{N(p.X)} {N(p.Y)} "; }
        foreach (var figure in path.Figures)
        {
            var at = figure.StartPoint;
            text.Append(P(at)).Append("m ");
            void Line(Point to) { text.Append(P(to)).Append("l "); at = to; }
            void Curve(Point a, Point b, Point to) { text.Append(P(a)).Append(P(b)).Append(P(to)).Append("c "); at = to; }
            void Quadratic(Point a, Point to) => Curve(at + (a - at) * 2 / 3, to + (a - to) * 2 / 3, to);
            foreach (var segment in figure.Segments)
                switch (segment)
                {
                    case LineSegment s: Line(s.Point); break;
                    case PolyLineSegment s: foreach (var p in s.Points) Line(p); break;
                    case BezierSegment s: Curve(s.Point1, s.Point2, s.Point3); break;
                    case PolyBezierSegment s: for (int i = 0; i + 2 < s.Points.Count; i += 3) Curve(s.Points[i], s.Points[i + 1], s.Points[i + 2]); break;
                    case QuadraticBezierSegment s: Quadratic(s.Point1, s.Point2); break;
                    case PolyQuadraticBezierSegment s: for (int i = 0; i + 1 < s.Points.Count; i += 2) Quadratic(s.Points[i], s.Points[i + 1]); break;
                }
            if (figure.IsClosed) text.Append("h ");
        }
        return text.ToString();
    }

    // ---- Letters --------------------------------------------------------------------------------------------------------

    private void Letters(GlyphRun run, Brush brush)
    {
        if (run.GlyphIndices.Count == 0 || run.FontRenderingEmSize <= 0) return;
        var face = FaceOf(run.GlyphTypeface);
        if (!face.Embeds) { if (run.BuildGeometry() is { } drawn && !drawn.IsEmpty()) Shape(drawn, brush, null); return; }
        double size = run.FontRenderingEmSize;
        bool backwards = run.BidiLevel % 2 == 1, italic = (run.GlyphTypeface.StyleSimulations & StyleSimulations.ItalicSimulation) != 0, bold = (run.GlyphTypeface.StyleSimulations & StyleSimulations.BoldSimulation) != 0;
        for (int i = 0; i < run.GlyphIndices.Count; i++) if (LettersOf(run, i) is { Length: > 0 } said && !(face.Used.TryGetValue(run.GlyphIndices[i], out var before) && before.Length > 0)) face.Used[run.GlyphIndices[i]] = said;
        _page.Append("q ");
        if (Ink(brush, false))
        {
            if (bold) { Ink(brush, true); _page.Append($"2 Tr {N(size / 30)} w "); }
            _page.Append($"BT /{face.Name} {N(size)} Tf ");
            double x = run.BaselineOrigin.X, pen = double.NaN, line = double.NaN;
            bool open = false;
            for (int i = 0; i < run.GlyphIndices.Count; i++)
            {
                ushort glyph = run.GlyphIndices[i];
                face.Used.TryAdd(glyph, "");
                double advance = run.AdvanceWidths[i];
                var moved = run.GlyphOffsets is { Count: > 0 } offsets ? offsets[i] : default;
                double at = (backwards ? x - advance - moved.X : x + moved.X), y = run.BaselineOrigin.Y - moved.Y;
                if (y != line || double.IsNaN(pen))
                {
                    if (open) _page.Append(">] TJ ");
                    _page.Append($"1 0 {(italic ? "0.3420" : "0")} -1 {N(at)} {N(y)} Tm [<");
                    (open, line) = (true, y);
                }
                else if (Math.Abs(at - pen) > size * 0.0006) _page.Append($"> {N((pen - at) / size * 1000)} <");
                else at = pen;
                _page.Append(glyph.ToString("X4", CultureInfo.InvariantCulture));
                pen = at + face.Width(glyph) * size / 1000;
                x += backwards ? -advance : advance;
            }
            if (open) _page.Append(">] TJ ");
            _page.Append("ET\n");
        }
        _page.Append("Q\n");
    }

    // What the letters are that this glyph is drawn for: only at the first glyph of a cluster
    private static string LettersOf(GlyphRun run, int glyph)
    {
        if (run.Characters is not { Count: > 0 } letters) return "";
        if (run.ClusterMap is not { Count: > 0 } map) return glyph < letters.Count ? letters[glyph].ToString() : "";
        int from = map.IndexOf((ushort)glyph);
        if (from < 0) return "";
        int to = from;
        while (to < map.Count && map[to] == glyph) to++;
        return new string(letters.Skip(from).Take(to - from).ToArray());
    }

    private Face FaceOf(GlyphTypeface font)
    {
        if (_faces.TryGetValue(font, out var face)) return face;
        // Fonts of another make, or that may not be put in files, are drawn as shapes
        bool embeds = false;
        try
        {
            embeds = font.EmbeddingRights is not (FontEmbeddingRight.RestrictedLicense or FontEmbeddingRight.InstallableButWithBitmapsOnly or FontEmbeddingRight.EditableButWithBitmapsOnly or FontEmbeddingRight.PreviewAndPrintButWithBitmapsOnly)
                && font.ComputeSubset(new ushort[] { 0 }) is [0, 1, 0, 0, ..] some && Encoding.ASCII.GetString(some, 0, Math.Min(some.Length, 400)).Contains("glyf");
        }
        catch (Exception e) when (e is NotSupportedException or IOException or FileFormatException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException) { Log.Warn("A font can't be put in the PDF; its letters are drawn", e); }
        return _faces[font] = new Face(font, $"F{_faces.Count + 1}", embeds ? Reserve() : 0) { Embeds = embeds };
    }

    private void WriteFont(Face face)
    {
        var font = face.Font;
        var data = font.ComputeSubset(face.Used.Keys.ToList());
        var plain = new string((font.Win32FamilyNames.Values.FirstOrDefault(n => n.All(c => c < 128)) ?? "Font").Where(char.IsAsciiLetterOrDigit).ToArray());
        var tag = new string(face.Name[1..].PadLeft(6, '0').Select(c => (char)('A' + c - '0')).ToArray()); // six letters say that it is a part of the font
        var name = $"{tag}+{(plain.Length > 0 ? plain : "Font")}{(font.Weight.ToOpenTypeWeight() >= 600 ? "-Bold" : "")}{(font.Style != FontStyles.Normal ? "-Italic" : "")}";
        int file = Stream($"/Length1 {data.Length}", data);
        int up = (int)Math.Round(font.Baseline * 1000), down = (int)Math.Round((font.Height - font.Baseline) * 1000);
        int about = Object($"<</Type/FontDescriptor/FontName/{name}/Flags 4/FontBBox[-500 {-down} 2000 {up}]/ItalicAngle {(font.Style != FontStyles.Normal ? -12 : 0)}/Ascent {up}/Descent {-down}/CapHeight {N(font.CapsHeight * 1000)}/StemV {(font.Weight.ToOpenTypeWeight() >= 600 ? 140 : 80)}/FontFile2 {file} 0 R>>");
        var widths = string.Join(' ', face.Used.Keys.Select(g => $"{g}[{face.Width(g)}]"));
        int letters = Object($"<</Type/Font/Subtype/CIDFontType2/BaseFont/{name}/CIDSystemInfo<</Registry(Adobe)/Ordering(Identity)/Supplement 0>>/FontDescriptor {about} 0 R/CIDToGIDMap/Identity/DW 1000/W[{widths}]>>");
        // So that the text can be searched and copied
        var map = new StringBuilder("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CIDSystemInfo <</Registry (Adobe) /Ordering (UCS) /Supplement 0>> def\n/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n");
        foreach (var some in face.Used.Where(u => u.Value.Length > 0).Chunk(100))
        {
            map.Append($"{some.Length} beginbfchar\n");
            foreach (var (glyph, text) in some) map.Append($"<{glyph:X4}> <{Hex(text)}>\n");
            map.Append("endbfchar\n");
        }
        map.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");
        int unicode = Stream("", Encoding.ASCII.GetBytes(map.ToString()));
        Object($"<</Type/Font/Subtype/Type0/BaseFont/{name}/Encoding/Identity-H/DescendantFonts[{letters} 0 R]/ToUnicode {unicode} 0 R>>", face.Object);
    }

    // ---- Pictures -------------------------------------------------------------------------------------------------------

    private void Picture(BitmapSource source, Rect at, string? id)
    {
        if (at.IsEmpty || at.Width <= 0 || at.Height <= 0) return;
        object key = id ?? (object)source;
        if (!_pictures.TryGetValue(key, out var known)) _pictures[key] = known = Keep(source, id);
        if (known is not { } picture) return;
        _page.Append($"q /{State(_opacity)} gs {N(at.Width)} 0 0 {N(-at.Height)} {N(at.X)} {N(at.Bottom)} cm /{picture.Name} Do Q\n");
    }

    private (int, string)? Keep(BitmapSource source, string? id)
    {
        var name = $"I{_pictures.Count + 1}";
        int width = source.PixelWidth, height = source.PixelHeight;
        if (width <= 0 || height <= 0) return null;
        string About(string colors) => $"/Type/XObject/Subtype/Image/Width {width}/Height {height}/ColorSpace/{colors}/BitsPerComponent 8";
        // A photo goes in as it is
        if (id != null && _images.Get(id) is [0xFF, 0xD8, ..] photo && (source.Format == PixelFormats.Bgr24 || source.Format == PixelFormats.Bgr32 || source.Format == PixelFormats.Gray8) && ColorsOf(photo) is { } colors)
            return (Stream($"{About(colors == 1 ? "DeviceGray" : "DeviceRGB")}/Filter/DCTDecode", photo, packed: true), name);

        var pixels = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var row = new byte[width * 4];
        var (rgb, alpha) = (new byte[height * (width * 3 + 1)], new byte[height * (width + 1)]);
        bool seeThrough = false;
        byte[] above = new byte[width * 3], now = new byte[width * 3];
        for (int y = 0; y < height; y++)
        {
            pixels.CopyPixels(new Int32Rect(0, y, width, 1), row, row.Length, 0);
            int into = y * (width * 3 + 1), mask = y * (width + 1);
            for (int x = 0; x < width; x++)
            {
                (now[x * 3], now[x * 3 + 1], now[x * 3 + 2]) = (row[x * 4 + 2], row[x * 4 + 1], row[x * 4]);
                alpha[mask + 1 + x] = row[x * 4 + 3];
                seeThrough |= row[x * 4 + 3] != 255;
            }
            // Only how each row differs from the one above it: that packs better
            rgb[into] = 2;
            for (int x = 0; x < now.Length; x++) rgb[into + 1 + x] = (byte)(now[x] - above[x]);
            (above, now) = (now, above);
        }
        string By(int count) => $"/DecodeParms<</Predictor 15/Colors {count}/BitsPerComponent 8/Columns {width}>>";
        int see = seeThrough ? Stream(About("DeviceGray") + By(1), alpha) : 0;
        return (Stream(About("DeviceRGB") + By(3) + (see > 0 ? $"/SMask {see} 0 R" : ""), rgb), name);
    }

    // How many colors a JPEG mixes; null for kinds that a PDF reader may not know
    private static int? ColorsOf(byte[] jpeg)
    {
        for (int i = 2; i + 9 < jpeg.Length && jpeg[i] == 0xFF;)
        {
            int kind = jpeg[i + 1], length = jpeg[i + 2] << 8 | jpeg[i + 3];
            if (kind is 0xC0 or 0xC1 or 0xC2) return jpeg[i + 4] == 8 && jpeg[i + 9] is 1 or 3 ? jpeg[i + 9] : null;
            i += 2 + length;
        }
        return null;
    }
}
