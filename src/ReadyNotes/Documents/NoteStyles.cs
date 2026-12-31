using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace ReadyNotes.Documents;

/// <summary>How text looks that wasn't given a look of its own. Without a color it has the theme's.</summary>
public sealed record NoteLook(string Font, double Size, bool Bold = false, bool Italic = false, string? Color = null)
{
    public const double PxPerPt = 96.0 / 72.0;
    public static readonly NoteLook Default = new("Segoe UI", 11);

    public double SizeOf(ParaKind kind) => kind switch
    {
        ParaKind.Heading1 => Math.Round(Size * 1.8, 1),
        ParaKind.Heading2 => Math.Round(Size * 1.45, 1),
        ParaKind.Heading3 => Math.Round(Size * 1.2, 1),
        ParaKind.Code => Math.Round(Size * 0.95, 1),
        _ => Size,
    };

    public string FontOf(ParaKind kind) => kind == ParaKind.Code ? TextFormat.CodeFont : Font;
}

/// <summary>
/// How headings, quotes and code look. A paragraph only carries its kind; the look comes from a style, so it
/// changes at once with the theme and the font, and is different on paper.
/// </summary>
public static class NoteStyles
{
    public const double SmallScript = 0.7;

    /// <summary>What kind of paragraph it is, by <see cref="DocXml.KindName"/>. A property that affects the layout, because only those can be undone.</summary>
    public static readonly DependencyProperty KindProperty = DependencyProperty.RegisterAttached("Kind", typeof(string), typeof(NoteStyles),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static string? GetKind(DependencyObject p) => (string?)p.GetValue(KindProperty);
    public static void SetKind(DependencyObject p, string? kind) { if (kind == null) p.ClearValue(KindProperty); else p.SetValue(KindProperty, kind); }

    /// <summary>The marks beside a paragraph's rows, as <see cref="LineMark"/> writes them.</summary>
    public static readonly DependencyProperty LineMarkProperty = DependencyProperty.RegisterAttached("LineMark", typeof(string), typeof(NoteStyles),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static string? GetLineMark(DependencyObject line) => (string?)line.GetValue(LineMarkProperty);
    public static void SetLineMark(DependencyObject line, string? mark) { if (mark == null) line.ClearValue(LineMarkProperty); else line.SetValue(LineMarkProperty, mark); }

    /// <summary>On the first line of what came from a post-it: which one, so that undoing it can put the post-it back.</summary>
    public static readonly DependencyProperty TakenInProperty = DependencyProperty.RegisterAttached("TakenIn", typeof(string), typeof(NoteStyles),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>How the lines of a table look; null is the usual look. <see cref="Dress"/> draws them.</summary>
    public static readonly DependencyProperty TableLookProperty = DependencyProperty.RegisterAttached("TableLook", typeof(TableLook), typeof(NoteStyles),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static TableLook GetTableLook(DependencyObject table) => (TableLook?)table.GetValue(TableLookProperty) ?? TableLook.Usual;
    public static void SetTableLook(DependencyObject table, TableLook look) { if (look == TableLook.Usual) table.ClearValue(TableLookProperty); else table.SetValue(TableLookProperty, look); }

    /// <summary>What a picture space shows, as <see cref="Space.Xml"/> writes it. On the block around it, because only what is there can be undone.</summary>
    public static readonly DependencyProperty SpaceProperty = DependencyProperty.RegisterAttached("Space", typeof(string), typeof(NoteStyles),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure, (d, _) => Editing.SpaceView.In(d as BlockUIContainer)?.Changed()));

    public static string? GetSpace(DependencyObject block) => (string?)block.GetValue(SpaceProperty);
    public static void SetSpace(DependencyObject block, string space) => block.SetValue(SpaceProperty, space);

    /// <summary>The widths of a table's columns, as <see cref="TableBlock.WriteWidths"/> writes them. The columns themselves can't be undone, so they follow this.</summary>
    public static readonly DependencyProperty ColumnWidthsProperty = DependencyProperty.RegisterAttached("ColumnWidths", typeof(string), typeof(NoteStyles),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure, (d, _) => SizeColumns(d as Table)));

    /// <summary>How much of the room across a table takes, up to 1 for all of it. The editor and the pages leave the rest free with the table's margin.</summary>
    public static readonly DependencyProperty TableShareProperty = DependencyProperty.RegisterAttached("TableShare", typeof(double), typeof(NoteStyles),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static double GetTableShare(DependencyObject table) => (double)table.GetValue(TableShareProperty);
    public static void SetTableShare(DependencyObject table, double share) => Set(table, TableShareProperty, share > 0.9995 ? null : Math.Round(Math.Max(TableBlock.SmallestShare, share), 4));

    /// <summary>How high a row is at least; 0 is as high as what is in it. <see cref="Editing.CellRoom"/> makes it so high.</summary>
    public static readonly DependencyProperty RowHeightProperty = DependencyProperty.RegisterAttached("RowHeight", typeof(double), typeof(NoteStyles),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static double GetRowHeight(DependencyObject row) => (double)row.GetValue(RowHeightProperty);
    public static void SetRowHeight(DependencyObject row, double height) => Set(row, RowHeightProperty, height > 0 ? Math.Round(Math.Min(height, TableBlock.HighestRow), 2) : null);

    /// <summary>Under this name a document has the room around its tables. The editor makes it larger at the right when the page is wider than the window.</summary>
    public const string AroundTablesKey = "Note.AroundTables";
    public static readonly Thickness AroundTables = new(0, 4, 0, 8);

    /// <summary>Under this name a document has the room inside its centered and right-aligned paragraphs of a kind. The editor makes it larger at the right when the page is wider than the window.</summary>
    public static string InsideKey(ParaKind kind) => kind switch { ParaKind.Quote => "Note.InsideQuote", ParaKind.Code => "Note.InsideCode", _ => "Note.Inside" };

    /// <summary>The room inside a paragraph, with more of it at the right.</summary>
    public static Thickness Inside(ParaKind kind, double beside = 0) => kind switch { ParaKind.Quote => new(12, 2, beside, 2), ParaKind.Code => new(12, 9, 12 + beside, 9), _ => new(0, 0, beside, 0) };

    /// <summary>The kinds of paragraphs whose room inside differs.</summary>
    public static readonly ParaKind[] InsideKinds = [ParaKind.Text, ParaKind.Quote, ParaKind.Code];

    public static string? GetColumnWidths(DependencyObject table) => (string?)table.GetValue(ColumnWidthsProperty);
    public static void SetColumnWidths(DependencyObject table, string widths) => table.SetValue(ColumnWidthsProperty, widths);

    /// <summary>Gives a table's columns the widths that are written on it.</summary>
    public static void SizeColumns(Table? table) { if (table != null && TableBlock.ReadWidths(GetColumnWidths(table)) is { } widths) SizeColumns(table, widths); }

    /// <summary>Shows columns of these widths, without writing them on the table.</summary>
    public static void SizeColumns(Table table, IReadOnlyList<double> widths)
    {
        while (table.Columns.Count > widths.Count) table.Columns.RemoveAt(table.Columns.Count - 1);
        while (table.Columns.Count < widths.Count) table.Columns.Add(new TableColumn());
        // Windows gets lost with large numbers here
        double most = widths.DefaultIfEmpty(1).Max();
        for (int i = 0; i < widths.Count; i++) if (new GridLength(widths[i] / most, GridUnitType.Star) is var width && table.Columns[i].Width != width) table.Columns[i].Width = width;
    }

    /// <summary>
    /// Gives a table and its cells the borders its look asks for. A cell draws the lines left of it and above it, and the
    /// table those at its right and lower edge. So each line is drawn once, and rows can come and go without a cell
    /// having to look different.
    /// </summary>
    public static void Dress(Table table, bool forPrint = false)
    {
        var look = GetTableLook(table);
        bool usual = look.Width == 1 && look.Lines == TableLines.All;
        double across = look.Lines is TableLines.All or TableLines.Rows ? look.Width : 0, down = look.Lines is TableLines.All or TableLines.Columns ? look.Width : 0;
        var ink = NoteColor.Brush(forPrint ? NoteColor.OnPaper(look.Color) : look.Color);
        Set(table, Block.BorderThicknessProperty, usual ? null : look.Lines == TableLines.Outside ? new Thickness(look.Width) : new Thickness(0, 0, down, across));
        Set(table, Block.BorderBrushProperty, ink);

        var places = TablePlaces.Of(table.RowGroups.SelectMany(g => g.Rows).Select(r => (IEnumerable<TableCell>)r.Cells).ToList(), c => (c.RowSpan, c.ColumnSpan));
        // Only where a row is too short, a cell has no other one beside it that would draw the line
        int columns = places.Select(p => p.Right).DefaultIfEmpty().Max(), rows = places.Select(p => p.Below).DefaultIfEmpty().Max();
        var taken = places.Sum(p => p.Rows * p.Columns) == rows * columns ? null : places.SelectMany(p => Enumerable.Range(p.Row, p.Rows).SelectMany(r => Enumerable.Range(p.Column, p.Columns).Select(c => (r, c)))).ToHashSet();
        foreach (var p in places)
        {
            bool openRight = taken != null && p.Right < columns && !taken.Contains((p.Row, p.Right)), openBelow = taken != null && p.Below < rows && !taken.Contains((p.Below, p.Column));
            Set(p.Cell, TableCell.BorderThicknessProperty, usual ? null : new Thickness(down, across, openRight ? down : 0, openBelow ? across : 0));
            Set(p.Cell, TableCell.BorderBrushProperty, ink);
        }
    }

    /// <summary>For rich text, where each cell has all its lines itself and the table has none: programs that read it draw those between two cells once.</summary>
    public static void DressEachCell(Table table)
    {
        // Columns that differ need their widths in inches there: together those of a page, or as much of it as they take
        double share = GetTableShare(table);
        if (TableBlock.ReadWidths(GetColumnWidths(table)) is { } widths && (share < 1 || widths.Any(w => w != widths[0])))
            for (int i = 0; i < Math.Min(widths.Count, table.Columns.Count); i++) table.Columns[i].Width = new GridLength(Math.Round(6.5 * 96 * share * widths[i] / widths.Sum()));
        var look = GetTableLook(table);
        if (look == TableLook.Usual) return;
        var places = TablePlaces.Of(table.RowGroups.SelectMany(g => g.Rows).Select(r => (IEnumerable<TableCell>)r.Cells).ToList(), c => (c.RowSpan, c.ColumnSpan));
        int columns = places.Max(p => p.Right), rows = places.Max(p => p.Below);
        foreach (var p in places)
        {
            double Line(TableLines with, bool atEdge) => look.Lines == TableLines.All || look.Lines == with || look.Lines == TableLines.Outside && atEdge ? look.Width : 0;
            p.Cell.BorderThickness = new Thickness(Line(TableLines.Columns, p.Column == 0), Line(TableLines.Rows, p.Row == 0), Line(TableLines.Columns, p.Right == columns), Line(TableLines.Rows, p.Below == rows));
        }
        table.BorderThickness = new Thickness(0);
    }

    // Without a value of its own the style decides, which knows the theme
    private static void Set(DependencyObject on, DependencyProperty property, object? value)
    {
        var old = on.ReadLocalValue(property);
        if (value == null) { if (old != DependencyProperty.UnsetValue) on.ClearValue(property); }
        else if (!value.Equals(old)) on.SetValue(property, value);
    }

    /// <summary>Where in its cell the text is. <see cref="Editing.CellRoom"/> puts it there.</summary>
    public static readonly DependencyProperty CellAlignProperty = DependencyProperty.RegisterAttached("CellAlign", typeof(CellAlign), typeof(NoteStyles),
        new FrameworkPropertyMetadata(CellAlign.Top, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static CellAlign GetCellAlign(DependencyObject cell) => (CellAlign)cell.GetValue(CellAlignProperty);
    public static void SetCellAlign(DependencyObject cell, CellAlign align) => Set(cell, CellAlignProperty, align == CellAlign.Top ? null : align);

    // Under this name a cell has the room around its text, when that isn't the usual one. In its resources, because it isn't something to undo.
    private const string InCellsKey = "Note.InCells";
    public static readonly Thickness InCells = new(7, 4, 7, 3);

    public static bool HasMoreRoom(TableCell cell) => cell.Resources.Contains(InCellsKey);

    /// <summary>Gives a cell this much more room above and below its text than usual. Says whether that is new.</summary>
    public static bool SetMoreRoom(TableCell cell, double above, double below)
    {
        if (above <= 0 && below <= 0)
        {
            if (!HasMoreRoom(cell)) return false;
            cell.Resources.Remove(InCellsKey);
            return true;
        }
        var room = InCells with { Top = InCells.Top + Math.Max(0, above), Bottom = InCells.Bottom + Math.Max(0, below) };
        if (room.Equals(cell.Resources[InCellsKey])) return false;
        cell.Resources[InCellsKey] = room;
        return true;
    }

    /// <summary>The color behind a cell, or null.</summary>
    public static string? FillOf(TableCell cell) => cell.ReadLocalValue(TextElement.BackgroundProperty) is SolidColorBrush { Color.A: > 0 } brush ? NoteColor.Text(brush.Color) : null;

    public static void SetFill(TableCell cell, string? color) => Set(cell, TextElement.BackgroundProperty, NoteColor.Brush(color));

    /// <summary>A font for notes. Boxes to tick come from one symbol font: Windows would take the empty and the ticked one from two that don't match.</summary>
    public static FontFamily Font(string name) => new(name + ", Segoe UI Symbol");

    /// <summary>The name of a font made by <see cref="Font"/>, or of any other.</summary>
    public static string NameOf(FontFamily family) => family.Source.Split(',')[0].Trim();

    public static void Apply(FlowDocument doc, NoteLook look, bool forPrint)
    {
        doc.FontFamily = Font(look.Font);
        doc.FontSize = look.Size * NoteLook.PxPerPt;
        doc.FontWeight = look.Bold ? FontWeights.Bold : FontWeights.Normal;
        doc.FontStyle = look.Italic ? FontStyles.Italic : FontStyles.Normal;
        doc.TextAlignment = TextAlignment.Left;
        doc.PagePadding = new Thickness(0);
        doc.IsOptimalParagraphEnabled = false;
        doc.IsHyphenationEnabled = false;
        if (NoteColor.Brush(look.Color) is { } color) doc.Foreground = color;
        else if (forPrint) doc.Foreground = Brushes.Black;
        else doc.SetResourceReference(FlowDocument.ForegroundProperty, "Note.Text");
        doc.Resources[typeof(Paragraph)] = ParagraphStyle(look, forPrint);
        doc.Resources[typeof(List)] = ListStyle(look);
        doc.Resources[typeof(Hyperlink)] = LinkStyle(forPrint);
        doc.Resources[AroundTablesKey] = AroundTables;
        foreach (var kind in InsideKinds) doc.Resources[InsideKey(kind)] = Inside(kind);
        doc.Resources[typeof(Table)] = TableStyle(forPrint);
        doc.Resources[typeof(TableCell)] = CellStyle(forPrint);
        var around = new Style(typeof(BlockUIContainer));
        around.Setters.Add(new Setter(Block.MarginProperty, new Thickness(0, 2, 0, 5)));
        doc.Resources[typeof(BlockUIContainer)] = around;
        if (forPrint) return;
        var space = new Style(typeof(Editing.SpaceView));
        foreach (var (property, key) in new[] { (Editing.SpaceView.InkProperty, "Note.Text"), (Editing.SpaceView.LineProperty, "Note.Rule"), (Editing.SpaceView.AccentProperty, "App.Accent") })
            space.Setters.Add(new Setter(property, new DynamicResourceExtension(key)));
        doc.Resources[typeof(Editing.SpaceView)] = space;
    }

    private static Style ParagraphStyle(NoteLook look, bool forPrint)
    {
        var style = new Style(typeof(Paragraph));
        style.Setters.Add(new Setter(Block.MarginProperty, new Thickness(0, 0, 0, 3)));

        Trigger On(ParaKind kind, params Setter[] setters)
        {
            var t = new Trigger { Property = KindProperty, Value = DocXml.KindName(kind) };
            foreach (var s in setters) t.Setters.Add(s);
            style.Triggers.Add(t);
            return t;
        }
        foreach (var (kind, above) in new[] { (ParaKind.Heading1, 14.0), (ParaKind.Heading2, 12.0), (ParaKind.Heading3, 10.0) })
            On(kind,
                new Setter(TextElement.FontSizeProperty, look.SizeOf(kind) * NoteLook.PxPerPt),
                new Setter(TextElement.FontWeightProperty, FontWeights.SemiBold),
                new Setter(Block.MarginProperty, new Thickness(0, above, 0, 5)),
                new Setter(Paragraph.KeepWithNextProperty, true));
        On(ParaKind.Quote,
            new Setter(Block.PaddingProperty, Inside(ParaKind.Quote)),
            new Setter(Block.MarginProperty, new Thickness(4, 0, 0, 0)),
            new Setter(Block.BorderThicknessProperty, new Thickness(3, 0, 0, 0)),
            Brush(Block.BorderBrushProperty, "Note.QuoteBar", Color.FromRgb(0xBB, 0xBB, 0xBB), forPrint),
            Brush(TextElement.ForegroundProperty, "Note.QuoteText", Color.FromRgb(0x44, 0x44, 0x44), forPrint));
        On(ParaKind.Code,
            new Setter(TextElement.FontFamilyProperty, Font(TextFormat.CodeFont)),
            new Setter(TextElement.FontSizeProperty, look.SizeOf(ParaKind.Code) * NoteLook.PxPerPt),
            new Setter(TextElement.FontWeightProperty, FontWeights.Normal),
            new Setter(TextElement.FontStyleProperty, FontStyles.Normal),
            new Setter(Block.PaddingProperty, Inside(ParaKind.Code)),
            new Setter(Block.MarginProperty, new Thickness(0, 5, 0, 8)),
            new Setter(Block.BorderThicknessProperty, new Thickness(1)),
            Brush(Block.BorderBrushProperty, "Note.CodeBorder", Color.FromRgb(0xD5, 0xD5, 0xD5), forPrint),
            Brush(TextElement.BackgroundProperty, "Note.CodeBack", Color.FromRgb(0xF6, 0xF6, 0xF6), forPrint));
        On(ParaKind.Rule,
            new Setter(TextElement.FontSizeProperty, 5.0),
            new Setter(Block.MarginProperty, new Thickness(0, 2, 0, 9)),
            new Setter(Block.BorderThicknessProperty, new Thickness(0, 0, 0, 1)),
            Brush(Block.BorderBrushProperty, "Note.Rule", Color.FromRgb(0x99, 0x99, 0x99), forPrint));
        if (forPrint) return style;
        foreach (var align in new[] { TextAlignment.Center, TextAlignment.Right })
            foreach (var kind in InsideKinds)
            {
                var t = new MultiTrigger();
                t.Conditions.Add(new Condition(Block.TextAlignmentProperty, align));
                if (kind != ParaKind.Text) t.Conditions.Add(new Condition(KindProperty, DocXml.KindName(kind)));
                t.Setters.Add(new Setter(Block.PaddingProperty, new DynamicResourceExtension(InsideKey(kind))));
                style.Triggers.Add(t);
            }
        return style;
    }

    private static Style ListStyle(NoteLook look)
    {
        var style = new Style(typeof(List));
        style.Setters.Add(new Setter(Block.MarginProperty, new Thickness(0, 0, 0, 3)));
        style.Setters.Add(new Setter(Block.PaddingProperty, new Thickness(Math.Round(look.Size * 2.4), 0, 0, 0)));
        return style;
    }

    private static Style LinkStyle(bool forPrint)
    {
        var style = new Style(typeof(Hyperlink));
        style.Setters.Add(new Setter(Inline.TextDecorationsProperty, TextDecorations.Underline));
        style.Setters.Add(Brush(TextElement.ForegroundProperty, "Note.Link", Color.FromRgb(0x0B, 0x57, 0xB0), forPrint));
        return style;
    }

    private static Style TableStyle(bool forPrint)
    {
        var style = new Style(typeof(Table));
        style.Setters.Add(new Setter(Table.CellSpacingProperty, 0.0));
        style.Setters.Add(new Setter(Block.MarginProperty, forPrint ? AroundTables : new DynamicResourceExtension(AroundTablesKey)));
        style.Setters.Add(new Setter(Block.BorderThicknessProperty, new Thickness(0.5)));
        style.Setters.Add(Brush(Block.BorderBrushProperty, "Note.TableLine", Color.FromRgb(0x99, 0x99, 0x99), forPrint));
        return style;
    }

    // The usual thin lines: half a line on each side, and the cell beside it, or the table, draws the other half. See Dress for others.
    private static Style CellStyle(bool forPrint)
    {
        var style = new Style(typeof(TableCell));
        // A table in a cell has the width of the cell, and so has text that is centered there
        style.Resources[AroundTablesKey] = AroundTables;
        style.Resources[InCellsKey] = InCells;
        foreach (var kind in InsideKinds) style.Resources[InsideKey(kind)] = Inside(kind);
        style.Setters.Add(new Setter(TableCell.PaddingProperty, new DynamicResourceExtension(InCellsKey)));
        style.Setters.Add(new Setter(TableCell.BorderThicknessProperty, new Thickness(0.5)));
        style.Setters.Add(Brush(TableCell.BorderBrushProperty, "Note.TableLine", Color.FromRgb(0x99, 0x99, 0x99), forPrint));
        return style;
    }

    private static Setter Brush(DependencyProperty property, string key, Color onPaper, bool forPrint)
    {
        if (!forPrint) return new Setter(property, new DynamicResourceExtension(key));
        var brush = new SolidColorBrush(onPaper);
        brush.Freeze();
        return new Setter(property, brush);
    }
}
