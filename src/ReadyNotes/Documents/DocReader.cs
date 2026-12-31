using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ReadyNotes.Documents;

/// <summary>Reads a note back out of the editor's document: all of it, or the part between two places in it.</summary>
public sealed class DocReader
{
    private readonly NoteLook _look;
    private readonly TextPointer? _from, _to;
    private readonly TextRange? _range;
    // For documents that came from elsewhere (rich text pasted or opened): plain ink and paper colors are left out
    private readonly bool _foreign;
    private readonly INoteImages? _images;
    // The marks as the editor has them; without these, as they are written on the paragraphs
    private readonly IReadOnlyDictionary<Paragraph, List<LineMark>>? _marks;

    private DocReader(NoteLook look, TextRange? range, INoteImages? images, IReadOnlyDictionary<Paragraph, List<LineMark>>? marks = null) => (_look, _range, _from, _to, _images, _foreign, _marks) = (look, range, range?.Start, range?.End, images, images != null, marks);

    public static NoteDoc Read(FlowDocument doc, NoteLook look, IReadOnlyDictionary<Paragraph, List<LineMark>>? marks = null) => new(new DocReader(look, null, null, marks).Blocks(doc.Blocks));

    public static NoteDoc Read(TextRange range, FlowDocument doc, NoteLook look, IReadOnlyDictionary<Paragraph, List<LineMark>>? marks = null) =>
        new(new DocReader(look, range, null, marks).Blocks(CellAround(range)?.Blocks ?? doc.Blocks));

    // Words out of one cell are only words, without a table around them
    private static TableCell? CellAround(TextRange range)
    {
        for (DependencyObject? e = range.Start.Parent; e is TextElement t; e = t.Parent)
            if (t is TableCell cell) return range.End.CompareTo(cell.ContentStart) >= 0 && range.End.CompareTo(cell.ContentEnd) <= 0 ? cell : null;
        return null;
    }

    // Of a table only the cells that are selected, which can be some of the columns
    private bool IsPicked(TableCell cell) => _range == null || IsSelected(_range, cell);

    /// <summary>Whether a selection over several cells takes in this one. It may begin a little inside of the first cell of a row, and end at the start of the one after the last.</summary>
    public static bool IsSelected(TextRange range, TableCell cell) => range.Contains(cell.ContentEnd);

    /// <summary>A document made from rich text: its pictures are taken into the store.</summary>
    public static NoteDoc ReadForeign(FlowDocument doc, NoteLook look, INoteImages images) => new(new DocReader(look, null, images).Blocks(doc.Blocks));

    private bool IsOutside(TextElement e) => _from != null && (e.ElementEnd.CompareTo(_from) <= 0 || e.ElementStart.CompareTo(_to!) >= 0);

    private IEnumerable<NoteBlock> Blocks(BlockCollection blocks)
    {
        foreach (var block in blocks)
        {
            if (IsOutside(block)) continue;
            switch (block)
            {
                case Paragraph p: yield return Para(p); break;
                case Section s: foreach (var inner in Blocks(s.Blocks)) yield return inner; break;
                case List l:
                    var list = new ListBlock { Marker = Marker(l.MarkerStyle), Start = l.StartIndex };
                    int number = l.StartIndex;
                    foreach (var item in l.ListItems)
                    {
                        if (IsOutside(item)) { number++; continue; }
                        if (list.Items.Count == 0) list.Start = number;
                        list.Items.Add(Blocks(item.Blocks).ToList());
                    }
                    if (list.Items.Count > 0) yield return list;
                    break;
                case Table t:
                    if (Table(t) is { } table) yield return table;
                    break;
                case BlockUIContainer space when NoteStyles.GetSpace(space) is { } xml: yield return new SpaceBlock { Space = Space.Read(xml) }; break;
                case BlockUIContainer { Child: Image image }:
                    if (Picture(image) is { } picture) { var alone = new Para(); alone.Inlines.Add(picture); yield return alone; }
                    break;
            }
        }
    }

    private TableBlock? Table(Table t)
    {
        var table = new TableBlock { Look = NoteStyles.GetTableLook(t), Share = NoteStyles.GetTableShare(t) };
        var rows = t.RowGroups.SelectMany(g => g.Rows).ToList();
        var places = TablePlaces.Of(rows.Select(r => (IEnumerable<TableCell>)r.Cells).ToList(), c => (c.RowSpan, c.ColumnSpan));
        var picked = places.Where(p => IsPicked(p.Cell)).ToList();
        if (picked.Count == 0) return null;
        var heights = picked.Select(p => p.Row).Distinct().Select(r => NoteStyles.GetRowHeight(rows[r])).ToList();
        if (heights.Any(h => h > 0)) table.Heights = heights;
        foreach (var row in picked.GroupBy(p => p.Row))
            table.Rows.Add(row.Select(p =>
            {
                var cell = new TableCellBlock { ColumnSpan = p.Columns, RowSpan = p.Rows, Fill = FillOf(p.Cell), Align = NoteStyles.GetCellAlign(p.Cell) };
                cell.Blocks.AddRange(Blocks(p.Cell.Blocks));
                return cell;
            }).ToList());
        if (TableBlock.ReadWidths(NoteStyles.GetColumnWidths(t)) is { } widths && widths.Count == places.Max(p => p.Right))
        {
            if (picked.Count < places.Count)
            {
                double all = widths.Sum();
                widths = widths.Where((_, i) => picked.Any(p => p.InColumn(i))).ToList();
                // Of a table that doesn't take all the room the columns stay as wide as they are
                if (table.Share < 1) table.Share = Math.Max(TableBlock.SmallestShare, table.Share * widths.Sum() / all);
            }
            if (widths.Any(w => Math.Abs(w - widths[0]) > 0.0005 * widths[0])) table.Widths = widths;
        }
        return table;
    }

    private string? FillOf(TableCell cell)
    {
        if (!_foreign) return NoteStyles.FillOf(cell);
        return (cell.Background as SolidColorBrush)?.Color is { } paper && !NoteColor.IsPlainPaper(paper) ? NoteColor.Text(NoteColor.SeeThrough(paper)) : null;
    }

    private Para Para(Paragraph p)
    {
        var kind = DocXml.KindOf(NoteStyles.GetKind(p));
        var para = new Para { Kind = kind, Align = Align(p.TextAlignment), Mark = MarksOf(p) };
        if (p.ReadLocalValue(Block.MarginProperty) is Thickness { Left: > 0 } margin) para.Indent = Math.Round(margin.Left / NoteLook.PxPerPt, 2);
        Inlines(p.Inlines, para, null);
        // Something typed on a line that was a divider makes it ordinary text
        if (kind == ParaKind.Rule && para.Inlines.Count > 0) para.Kind = ParaKind.Text;
        return para;
    }

    private string? MarksOf(Paragraph p)
    {
        if (_marks == null) return NoteStyles.GetLineMark(p);
        if (!_marks.TryGetValue(p, out var marks)) return null;
        if (_from == null) return LineMark.Write(marks);
        // Only those in the part that is read, counted from where it starts
        int from = _from.Paragraph == p ? Places.OffsetOf(p, _from) : 0, to = _to!.Paragraph == p ? Places.OffsetOf(p, _to) : int.MaxValue;
        return LineMark.Write(marks.Where(m => m.At >= from && m.At <= to).Select(m => m with { At = m.At - from }));
    }

    private void Inlines(InlineCollection inlines, Para para, string? link)
    {
        foreach (var inline in inlines)
        {
            if (IsOutside(inline)) continue;
            switch (inline)
            {
                case Run run:
                    var text = Text(run);
                    if (text.Length > 0) para.Add(text, Format(run, para, link != null), link);
                    break;
                case LineBreak: para.Inlines.Add(new BreakInline()); break;
                case Hyperlink h: Inlines(h.Inlines, para, h.NavigateUri?.OriginalString ?? link); break;
                case Span s: Inlines(s.Inlines, para, link); break;
                case InlineUIContainer { Child: Image image }: if (Picture(image) is { } picture) para.Inlines.Add(picture); break;
            }
        }
    }

    private string Text(Run run)
    {
        if (_from == null) return run.Text;
        var from = run.ContentStart.CompareTo(_from) < 0 ? _from : run.ContentStart;
        var to = run.ContentEnd.CompareTo(_to!) > 0 ? _to! : run.ContentEnd;
        if (from.CompareTo(to) >= 0) return "";
        var text = from.GetTextInRun(LogicalDirection.Forward);
        return text[..Math.Min(text.Length, from.GetOffsetToPosition(to))];
    }

    private ImageInline? Picture(Image image)
    {
        var id = image.Tag as string;
        if (id == null && _images != null && image.Source is BitmapSource source) id = _images.Add(Png(source));
        return id == null ? null : new ImageInline { Id = id, Width = double.IsNaN(image.Width) ? 0 : Math.Round(image.Width, 1) };
    }

    public static byte[] Png(BitmapSource source)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var data = new MemoryStream();
        encoder.Save(data);
        return data.ToArray();
    }

    private TextFormat Format(Run run, Para para, bool isLink)
    {
        int script = run.BaselineAlignment switch { BaselineAlignment.Superscript or BaselineAlignment.TextTop or BaselineAlignment.Top => 1, BaselineAlignment.Subscript => -1, _ => 0 };
        bool underline = false, strike = false;
        for (DependencyObject? e = run; e is Inline inline && e is not Hyperlink; e = inline.Parent)
            if (inline.ReadLocalValue(Inline.TextDecorationsProperty) is TextDecorationCollection lines)
                foreach (var line in lines)
                {
                    if (line.Location == TextDecorationLocation.Underline) underline = true;
                    else if (line.Location == TextDecorationLocation.Strikethrough) strike = true;
                }

        string? font = Local(run, TextElement.FontFamilyProperty) is FontFamily family ? NoteStyles.NameOf(family) : null;
        if (font != null && string.Equals(font, _look.FontOf(para.Kind), StringComparison.OrdinalIgnoreCase)) font = null;

        double size = 0;
        if (Local(run, TextElement.FontSizeProperty) is double px)
        {
            size = Math.Round(px / NoteLook.PxPerPt / (script != 0 ? NoteStyles.SmallScript : 1), 1);
            if (Math.Abs(size - _look.SizeOf(para.Kind)) < 0.06) size = 0;
        }

        Color? ink = Local(run, TextElement.ForegroundProperty) is SolidColorBrush f ? f.Color : null;
        Color? paper = Local(run, TextElement.BackgroundProperty) is SolidColorBrush b ? b.Color : null;
        if (ink is { } own && NoteColor.Parse(_look.Color) == own) ink = null;
        if (ink is { } i && (i.A == 0 || NoteColor.IsThemeInk(i) || _foreign && (NoteColor.IsPlainInk(i) || isLink))) ink = null;
        if (paper is { } q && (q.A == 0 || _foreign && NoteColor.IsPlainPaper(q))) paper = null;

        // Where text is bold of itself, only what was made so counts as bold, and what was made ordinary is kept too
        bool bold = run.FontWeight.ToOpenTypeWeight() >= 600, italic = run.FontStyle != FontStyles.Normal;
        // (In a heading bold is always written down.)
        bool usuallyBold = _look.Bold && para.Kind is (ParaKind.Text or ParaKind.Quote), usuallyItalic = _look.Italic && para.Kind != ParaKind.Code;
        return new TextFormat
        {
            Bold = bold && (!usuallyBold || IsSet(run, TextElement.FontWeightProperty)),
            Italic = italic && (!usuallyItalic || IsSet(run, TextElement.FontStyleProperty)),
            NotBold = usuallyBold && !bold,
            NotItalic = usuallyItalic && !italic,
            Underline = underline,
            Strike = strike,
            Script = script,
            Font = font,
            Size = size,
            Color = ink is { } c ? NoteColor.Text(c) : null,
            Highlight = paper is { } h ? NoteColor.Text(h) : null,
        };
    }

    private static bool IsSet(Run run, DependencyProperty property)
    {
        for (DependencyObject? e = run; e is Inline inline; e = inline.Parent) if (inline.ReadLocalValue(property) != DependencyProperty.UnsetValue) return true;
        return false;
    }

    // The value set on the text itself or on something around it, not one that comes from a style or the note's own look
    private static object? Local(Run run, DependencyProperty property)
    {
        for (DependencyObject? e = run; e is TextElement element; e = element.Parent)
        {
            if (property == TextElement.BackgroundProperty && element is not Inline) return null;
            var value = element.ReadLocalValue(property);
            if (value is FontFamily or double or Brush) return value;
        }
        return null;
    }

    public static ParaAlign Align(TextAlignment a) => a switch
    {
        TextAlignment.Center => ParaAlign.Center, TextAlignment.Right => ParaAlign.Right, TextAlignment.Justify => ParaAlign.Justify, _ => ParaAlign.Left,
    };

    private static ListMarker Marker(TextMarkerStyle m) => m switch
    {
        TextMarkerStyle.Circle => ListMarker.Circle, TextMarkerStyle.Square or TextMarkerStyle.Box => ListMarker.Square, TextMarkerStyle.Decimal => ListMarker.Decimal,
        TextMarkerStyle.LowerLatin => ListMarker.LowerLatin, TextMarkerStyle.UpperLatin => ListMarker.UpperLatin,
        TextMarkerStyle.LowerRoman => ListMarker.LowerRoman, TextMarkerStyle.UpperRoman => ListMarker.UpperRoman, TextMarkerStyle.None => ListMarker.None, _ => ListMarker.Disc,
    };
}
