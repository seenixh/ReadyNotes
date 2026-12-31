using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ReadyNotes.Core;

namespace ReadyNotes.Documents;

/// <summary>Turns a note into the document the editor shows, or the one that goes on paper.</summary>
public sealed class DocBuilder(INoteImages images, NoteLook look, bool forPrint = false)
{
    /// <summary>On paper: how much room there is for text, which picture spaces go over.</summary>
    public Size Sheet { get; init; } = new(640, 900);
    /// <summary>On paper: how fine picture spaces are drawn; 0 only leaves room for them.</summary>
    public double Fine { get; init; } = 3;
    private int _deep; // in lists and cells

    /// <summary>On paper: the stickers, each with the piece of text it is before, or the paragraph when it is at its end.</summary>
    public List<(Stamp Stamp, TextElement At)> Stamps { get; } = [];

    public FlowDocument Build(NoteDoc doc)
    {
        var flow = new FlowDocument();
        NoteStyles.Apply(flow, look, forPrint);
        flow.Resources[typeof(Image)] = PictureStyle();
        if (!forPrint) flow.Resources[Editing.SpaceView.PicturesKey] = images;
        flow.Blocks.AddRange(Blocks(doc.Blocks));
        if (flow.Blocks.Count == 0) flow.Blocks.Add(new Paragraph());
        return flow;
    }

    public List<Block> Blocks(IEnumerable<NoteBlock> blocks)
    {
        var list = new List<Block>();
        foreach (var block in blocks)
            switch (block)
            {
                case Para p: list.Add(Paragraph(p)); break;
                case ListBlock l when l.Items.Count > 0:
                    var flowList = new List { MarkerStyle = Marker(l.Marker) };
                    if (l.Start != 1 && l.Start > 0) flowList.StartIndex = l.Start;
                    _deep++;
                    foreach (var item in l.Items)
                    {
                        var li = new ListItem();
                        li.Blocks.AddRange(Blocks(item));
                        if (li.Blocks.Count == 0) li.Blocks.Add(new Paragraph());
                        flowList.ListItems.Add(li);
                    }
                    _deep--;
                    list.Add(flowList);
                    break;
                case TableBlock t when t.Rows.Count > 0:
                    _deep++;
                    list.Add(Table(t));
                    _deep--;
                    break;
                case SpaceBlock s: list.Add(PictureSpace(s.Space)); break;
            }
        return list;
    }

    private BlockUIContainer PictureSpace(Space space)
    {
        if (!forPrint)
        {
            var block = new BlockUIContainer(new Grid());
            NoteStyles.SetSpace(block, space.Xml());
            return block;
        }
        double width = _deep == 0 ? Sheet.Width : Math.Clamp(space.Reach, 40, Sheet.Width);
        var size = SpaceArt.SizeOf(space, width, true);
        double part = Math.Min(1, Sheet.Height / size.Height);
        return new BlockUIContainer(new Image
        {
            Width = size.Width * part, Height = size.Height * part, Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Left,
            Source = Fine > 0 ? SpaceArt.Flat(space, images, width, true, Fine, look.Font) : null,
        });
    }

    private Table Table(TableBlock t)
    {
        var table = new Table();
        var places = TablePlaces.Of(t);
        var group = new TableRowGroup();
        foreach (var row in places.GroupBy(p => p.Row))
        {
            var tr = new TableRow();
            NoteStyles.SetRowHeight(tr, t.HeightOf(row.Key));
            foreach (var place in row)
            {
                var td = new TableCell();
                if (place.Columns > 1) td.ColumnSpan = place.Columns;
                // Rows that have no cell of their own aren't made, so nothing reaches into them either
                int down = Enumerable.Range(place.Row, place.Rows).Count(r => t.Rows[r].Count > 0);
                if (down > 1) td.RowSpan = down;
                NoteStyles.SetFill(td, forPrint ? NoteColor.OnPaper(place.Cell.Fill) : place.Cell.Fill);
                NoteStyles.SetCellAlign(td, place.Cell.Align);
                td.Blocks.AddRange(Blocks(place.Cell.Blocks));
                if (td.Blocks.Count == 0) td.Blocks.Add(new Paragraph());
                tr.Cells.Add(td);
            }
            group.Rows.Add(tr);
        }
        if (group.Rows.Count == 0) group.Rows.Add(new TableRow { Cells = { new TableCell(new Paragraph()) } });
        table.RowGroups.Add(group);
        int columns = Math.Max(1, places.Select(p => p.Right).DefaultIfEmpty().Max());
        NoteStyles.SetColumnWidths(table, TableBlock.WriteWidths(t.Widths?.Count == columns ? t.Widths : Enumerable.Repeat(1.0, columns)));
        NoteStyles.SetTableShare(table, t.Share);
        NoteStyles.SetTableLook(table, t.Look);
        NoteStyles.Dress(table, forPrint);
        return table;
    }

    private Paragraph Paragraph(Para p)
    {
        var flow = new Paragraph();
        if (DocXml.KindName(p.Kind) is { } kind) NoteStyles.SetKind(flow, kind);
        if (p.Mark != null) NoteStyles.SetLineMark(flow, p.Mark);
        if (p.Align != ParaAlign.Left) flow.TextAlignment = Align(p.Align);
        if (p.Indent > 0) flow.Margin = new Thickness(p.Indent * NoteLook.PxPerPt, 0, 0, 3);
        flow.Inlines.AddRange(Inlines(p, flow));
        return flow;
    }

    /// <param name="into">The paragraph they are for, on paper.</param>
    public List<Inline> Inlines(Para p, Paragraph? into = null)
    {
        var list = new List<Inline>();
        Hyperlink? link = null;
        string? target = null;
        List<Stamp>? at = null;
        foreach (var inline in p.Inlines)
        {
            Inline made;
            string? to = null;
            switch (inline)
            {
                case TextInline { Text.Length: > 0 } t: made = Run(t, p.Kind); to = forPrint && NoteLink.IdOf(t.Link) != null ? null : t.Link; break;
                case BreakInline: made = new LineBreak(); break;
                case ImageInline m: made = Picture(m); break;
                case StampInline s: at ??= []; at.Add(s.Stamp); continue;
                default: continue;
            }
            if (at != null) { foreach (var stamp in at) Stamps.Add((stamp, made)); at = null; }
            if (to == null) { link = null; target = null; list.Add(made); continue; }
            if (link == null || target != to)
            {
                link = new Hyperlink { ToolTip = NoteLink.TipFor(to) };
                if (LinkUri(to) is { } uri) link.NavigateUri = uri;
                target = to;
                list.Add(link);
            }
            link.Inlines.Add(made);
        }
        // At the end of the line, or on an empty one
        if (at != null && into != null) foreach (var stamp in at) Stamps.Add((stamp, into));
        return list;
    }

    public static Uri? LinkUri(string to) => Uri.TryCreate(to, UriKind.Absolute, out var uri) ? uri : null;

    private Run Run(TextInline t, ParaKind kind)
    {
        var run = new Run(t.Text);
        var f = t.Format;
        bool heading = kind is ParaKind.Heading1 or ParaKind.Heading2 or ParaKind.Heading3;
        if (f.Bold && !heading) run.FontWeight = FontWeights.Bold;
        else if (!f.Bold && heading || f.NotBold) run.FontWeight = FontWeights.Normal;
        if (f.Italic) run.FontStyle = FontStyles.Italic;
        else if (f.NotItalic) run.FontStyle = FontStyles.Normal;
        if (f.Underline || f.Strike)
        {
            var lines = new TextDecorationCollection();
            if (f.Underline) lines.Add(TextDecorations.Underline);
            if (f.Strike) lines.Add(TextDecorations.Strikethrough);
            run.TextDecorations = lines;
        }
        if (f.Font != null) run.FontFamily = NoteStyles.Font(f.Font);
        double size = f.Size > 0 ? f.Size : look.SizeOf(kind);
        if (f.Script != 0)
        {
            run.BaselineAlignment = f.Script > 0 ? BaselineAlignment.Superscript : BaselineAlignment.Subscript;
            run.FontSize = size * NoteStyles.SmallScript * NoteLook.PxPerPt;
        }
        else if (f.Size > 0) run.FontSize = size * NoteLook.PxPerPt;
        if (NoteColor.Brush(f.Color) is { } color) run.Foreground = color;
        if (NoteColor.Brush(f.Highlight) is { } back) run.Background = back;
        return run;
    }

    public Inline Picture(ImageInline m)
    {
        var source = Load(m.Id);
        if (source == null) return new Run("[picture missing]") { FontStyle = FontStyles.Italic };
        double width = m.Width > 0 ? m.Width : Math.Min(source.Width, 640);
        var image = new Image { Tag = m.Id, Width = width, Stretch = Stretch.Uniform, Margin = new Thickness(0, 2, 0, 2) };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return new InlineUIContainer(image) { BaselineAlignment = BaselineAlignment.Bottom };
    }

    // A picture carries only its id, and gets its contents through the document's style. When one is deleted, the text box
    // keeps it as XAML to undo that, which can't hold the contents: this way it comes back whole.
    private Style PictureStyle()
    {
        var style = new Style(typeof(Image));
        style.Setters.Add(new Setter(Image.SourceProperty, new Binding(nameof(Image.Tag)) { RelativeSource = RelativeSource.Self, Converter = new Contents(this) }));
        return style;
    }

    private sealed class Contents(DocBuilder builder) : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value is string id ? builder.Load(id) : null;
        public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
    }

    private BitmapSource? Load(string id)
    {
        try
        {
            var bytes = images.Get(id);
            if (bytes == null) return null;
            var picture = new BitmapImage();
            picture.BeginInit();
            picture.CacheOption = BitmapCacheOption.OnLoad;
            picture.StreamSource = new MemoryStream(bytes);
            picture.EndInit();
            picture.Freeze();
            return picture;
        }
        catch (Exception e) when (e is NotSupportedException or IOException or FileFormatException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Log.Warn("A picture in a note couldn't be shown", e);
            return null;
        }
    }

    public static TextAlignment Align(ParaAlign a) => a switch
    {
        ParaAlign.Center => TextAlignment.Center, ParaAlign.Right => TextAlignment.Right, ParaAlign.Justify => TextAlignment.Justify, _ => TextAlignment.Left,
    };

    private static TextMarkerStyle Marker(ListMarker m) => m switch
    {
        ListMarker.Circle => TextMarkerStyle.Circle, ListMarker.Square => TextMarkerStyle.Square, ListMarker.Decimal => TextMarkerStyle.Decimal,
        ListMarker.LowerLatin => TextMarkerStyle.LowerLatin, ListMarker.UpperLatin => TextMarkerStyle.UpperLatin,
        ListMarker.LowerRoman => TextMarkerStyle.LowerRoman, ListMarker.UpperRoman => TextMarkerStyle.UpperRoman, ListMarker.None => TextMarkerStyle.None, _ => TextMarkerStyle.Disc,
    };
}

/// <summary>Colors as notes keep them: #RRGGBB, or #AARRGGBB where they are see-through.</summary>
public static class NoteColor
{
    // Also asked by the thread that lays out pages
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SolidColorBrush> Brushes = [];

    /// <summary>The usual text colors of the themes: text that has one of them follows the theme.</summary>
    public static readonly Color LightInk = Color.FromRgb(0x1C, 0x1C, 0x1E), DarkInk = Color.FromRgb(0xE4, 0xE4, 0xE7);

    /// <summary>The inks of the themes from an old letter: brown, sepia, burgundy and blue-black.</summary>
    public static readonly Color LetterInk = Color.FromRgb(0x36, 0x1F, 0x10), SepiaInk = Color.FromRgb(0x38, 0x2F, 0x26), WaxInk = Color.FromRgb(0x3B, 0x2B, 0x2B), QuillInk = Color.FromRgb(0x25, 0x2F, 0x3C);

    public static bool IsThemeInk(Color c) => c == LightInk || c == DarkInk || c == LetterInk || c == SepiaInk || c == WaxInk || c == QuillInk;

    public static SolidColorBrush? Brush(string? color)
    {
        if (color == null || Parse(color) is not { } c) return null;
        if (Brushes.TryGetValue(color, out var brush)) return brush;
        brush = new SolidColorBrush(c);
        brush.Freeze();
        return Brushes[color] = brush;
    }

    public static Color? Parse(string? text)
    {
        if (text == null || text.Length is not (7 or 9) || text[0] != '#') return null;
        if (!uint.TryParse(text.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out var v)) return null;
        return Color.FromArgb(text.Length == 9 ? (byte)(v >> 24) : (byte)255, (byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    public static string Text(Color c) => c.A == 255 ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>As it looks on white paper: #RRGGBB.</summary>
    public static string? OnPaper(string? text)
    {
        if (Parse(text) is not { } c) return null;
        byte Mix(byte v) => (byte)Math.Round((v * c.A + 255.0 * (255 - c.A)) / 255);
        return $"#{Mix(c.R):X2}{Mix(c.G):X2}{Mix(c.B):X2}";
    }

    /// <summary>
    /// Text pasted from elsewhere often says "black" or "nearly white" only because its page was light or dark. Those
    /// colors are left out, so the text follows this app's theme and can always be read.
    /// </summary>
    public static bool IsPlainInk(Color c)
    {
        int max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B));
        return c.A == 0 || max - min <= 28 && (max < 110 || min > 170);
    }

    /// <summary>The see-through color that looks like this one on white, but no stronger than words on it can bear in any theme.</summary>
    public static Color SeeThrough(Color c)
    {
        if (c.A < 255) return c;
        int least = Math.Min(c.R, Math.Min(c.G, c.B));
        double part = Math.Max(1, 255 - least) / 255.0;
        byte Pure(byte v) => (byte)Math.Clamp(Math.Round((v - 255 * (1 - part)) / part), 0, 255);
        return Color.FromArgb((byte)Math.Round(Math.Min(part, 0.45) * 255), Pure(c.R), Pure(c.G), Pure(c.B));
    }

    public static bool IsPlainPaper(Color c)
    {
        int max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B));
        return c.A < 16 || max - min <= 18;
    }
}
