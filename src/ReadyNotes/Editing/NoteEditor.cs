using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ReadyNotes.Core;
using ReadyNotes.Documents;
using ReadyNotes.Services;

namespace ReadyNotes.Editing;

/// <summary>Where a note is written: Windows' rich text box, with what a note needs on top.</summary>
public sealed partial class NoteEditor : RichTextBox
{
    /// <summary>The app's own form on the clipboard: everything a note can hold, exactly.</summary>
    public const string ClipboardFormat = "ReadyNotes.Note";

    public static readonly DependencyProperty ZoomProperty = DependencyProperty.Register(nameof(Zoom), typeof(double), typeof(NoteEditor),
        new PropertyMetadata(1.0, (d, _) => ((NoteEditor)d).ZoomChanged()));

    private readonly INoteImages _images;
    private NoteLook _look;
    private bool _wrap = true;
    private bool _measuring;
    private double _widest;
    private readonly List<(Paragraph Line, double Width)> _aligned = []; // centered and right-aligned ones, as long as lines don't wrap

    public NoteEditor(INoteImages images, NoteLook look)
    {
        _images = images;
        _look = look;
        AcceptsTab = true;
        AcceptsReturn = true;
        IsDocumentEnabled = true;
        IsInactiveSelectionHighlightEnabled = true;
        UndoLimit = 2000;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        SetResourceReference(StyleProperty, typeof(NoteEditor));
        DataObject.AddPastingHandler(this, OnPaste);
        DataObject.AddCopyingHandler(this, OnCopy);
        AddHandler(Hyperlink.RequestNavigateEvent, new System.Windows.Navigation.RequestNavigateEventHandler((_, e) => { Follow(e.Uri?.OriginalString, false); e.Handled = true; }));
        AddHandler(ToolTipOpeningEvent, new ToolTipEventHandler(NameLink));
        AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) => { StayWithSpaces(e); FitSpaces(); if (Math.Abs(e.ViewportWidthChange) > 0.01) { CellsChanged(); Numbers?.LayoutChanged(); } Found?.InvalidateVisual(); Numbers?.InvalidateVisual(); Sheets?.InvalidateVisual(); if (IsSizing) ShowGuide(); }));
        SizeChanged += (_, _) => { FitSpaces(); Found?.InvalidateVisual(); Numbers?.LayoutChanged(); Sheets?.InvalidateVisual(); };
        SizeChanged += (_, _) => CellsChanged();
        LayoutUpdated += (_, _) => SettleCells();
    }

    public FindLayer? Found { get; private set; }
    public LineGutter? Numbers { get; private set; }
    public double Zoom { get => (double)GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }
    public NoteLook Look => _look;
    /// <summary>Whether "# ", "- " and the like turn into formatting.</summary>
    public bool FormatAsTyped { get; set; } = true;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        Found = GetTemplateChild("PART_Find") as FindLayer;
        if (Found != null) Found.Editor = this;
        Sheets = GetTemplateChild("PART_Sheets") as SheetLayer;
        if (Sheets != null) Sheets.Editor = this;
        Sizes = GetTemplateChild("PART_Sizes") as SizeLayer;
        if (Sizes != null) Sizes.Editor = this;
        Numbers = GetTemplateChild("PART_Lines") as LineGutter;
        if (Numbers != null) { Numbers.Visibility = _numbered ? Visibility.Visible : Visibility.Collapsed; Numbers.IsVisibleChanged += (_, _) => Numbers.TextChanged(null); Numbers.Editor = this; }
        Document.PagePadding = Margins; // the text box has just set one of its own
    }

    // ---- Contents -----------------------------------------------------------------------------------------------------

    private int _loads;

    /// <summary>Contents are being put in. Windows can tell the window something in the middle of that, such as that it isn't the active one any more; nothing is to be read out then.</summary>
    public bool IsLoading => _loads > 0;

    public void Load(NoteDoc doc)
    {
        EndSizing(false);
        _loads++;
        try
        {
            _ownPage = doc.Page;
            Document = new DocBuilder(_images, _look).Build(doc);
            LoadStickies(doc);
            LoadStamps(doc);
            CellsCome(doc);
            ForgetMarks();
            Dress();
        }
        finally { _loads--; }
    }

    /// <summary>Puts in contents that go with another look.</summary>
    public void Load(NoteDoc doc, NoteLook look)
    {
        _look = look;
        Load(doc);
    }

    public NoteDoc Read()
    {
        var doc = DocReader.Read(Document, _look, MarkMap());
        doc.Page = _ownPage;
        ReadStickies(doc);
        ReadStamps(doc);
        return doc;
    }

    /// <summary>The selection, or everything when nothing is selected.</summary>
    public NoteDoc ReadSelection() => Selection.IsEmpty ? Read() : DocReader.Read(Selection, Document, _look, MarkMap());

    public void SetLook(NoteLook look)
    {
        if (look == _look) return;
        // What is there is read with the look it was made with
        var doc = Read();
        int caret = CaretOffset;
        double scroll = VerticalOffset;
        _loads++;
        try
        {
            Load(doc, look);
            CaretOffset = caret;
            ScrollToVerticalOffset(scroll);
        }
        finally { _loads--; }
    }

    private void Dress()
    {
        NoteStyles.Apply(Document, _look, forPrint: false);
        Document.PagePadding = Margins;
        ApplyWrap();
        Numbers?.InvalidateMeasure();
        Numbers?.TextChanged(null);
        PagesChanged();
    }

    public int CaretOffset
    {
        get => Document.ContentStart.GetOffsetToPosition(CaretPosition);
        set
        {
            var at = Document.ContentStart.GetPositionAtOffset(Math.Max(0, value)) ?? Document.ContentEnd;
            CaretPosition = at.GetInsertionPosition(LogicalDirection.Forward) ?? at;
        }
    }

    // ---- Wrapping and zoom --------------------------------------------------------------------------------------------

    public bool Wrap
    {
        get => _wrap;
        set { _wrap = value; ApplyWrap(); }
    }

    private void ApplyWrap()
    {
        Document.PageWidth = _paged ? Page.Sheet.Width : double.NaN;
        if (Unwrapped) MeasureWidth(); else FitToWindow();
        FitSpaces();
        CellsChanged();
        Numbers?.LayoutChanged();
    }

    protected override void OnTextChanged(TextChangedEventArgs e)
    {
        if (!_showingSize) EndSizing(false); // the line that is dragged may be gone
        FollowSwaps(e.UndoAction);
        if (e.UndoAction is UndoAction.Undo or UndoAction.Redo) foreach (var _ in Spaces) { } // those that came back are filled again
        KeepMarks(e.UndoAction);
        CellsTouched(e);
        if (_stampsTurned) { _stampsTurned = false; StampsChanged?.Invoke(); }
        base.OnTextChanged(e);
        Numbers?.TextChanged(e.Changes);
        PagesChanged();
        if (Unwrapped && !_measuring)
        {
            _measuring = true;
            Dispatcher.BeginInvoke(() => { _measuring = false; _caretMoved = false; if (Unwrapped) MeasureWidth(); if (_caretMoved) FollowCaret(); }, DispatcherPriority.Background);
        }
    }

    // A sheet of paper has its own width, so there every line wraps
    private bool Unwrapped => !_wrap && !_paged;

    // Without wrapping the page is as wide as the longest line. Picture spaces and tables are not: they keep to what the
    // window shows, so in a table lines wrap all the same
    private void MeasureWidth()
    {
        double widest = 0;
        _aligned.Clear();
        foreach (var p in AllParagraphs())
        {
            if (InCell(p)) continue;
            double inset = p.Margin.Left;
            for (DependencyObject? e = p; e is TextElement t; e = t.Parent) if (t is ListItem) inset += _look.Size * 2.4 + 6;
            double longest = LongestLine(p) + inset;
            widest = Math.Max(widest, longest);
            if (IsAligned(p)) _aligned.Add((p, longest));
        }
        _widest = widest;
        SetWidth();
    }

    // How wide a paragraph is when none of its lines wraps
    private static double LongestLine(Paragraph p)
    {
        double line = 0, longest = 0;
        foreach (var inline in Flat(p.Inlines))
            switch (inline)
            {
                case LineBreak: longest = Math.Max(longest, line); line = 0; break;
                case InlineUIContainer { Child: Image image }: line += double.IsNaN(image.Width) ? 0 : image.Width; break;
                case Run { Text.Length: > 0 } r:
                    var text = r.Text.Replace("\t", "        ");
                    line += new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(r.FontFamily, r.FontStyle, r.FontWeight, r.FontStretch), r.FontSize, Brushes.Black, 1).WidthIncludingTrailingWhitespace;
                    break;
            }
        return Math.Max(longest, line);
    }

    private void SetWidth()
    {
        double width = Math.Min(900_000, Math.Max(Window, _widest + Document.PagePadding.Left + Document.PagePadding.Right + 60));
        if (double.IsNaN(Document.PageWidth) || Math.Abs(Document.PageWidth - width) > 1) Document.PageWidth = width;
        FitToWindow();
    }

    private static bool IsAligned(Paragraph p) => p.TextAlignment is TextAlignment.Center or TextAlignment.Right;

    // What the page is wider than the window goes beside the tables, and beside text that is centered or at the right, or
    // that would be out of sight. It is written in the document's style and not on the tables and paragraphs: so it isn't
    // something to undo, and those that are added or come back have it too
    private void FitToWindow()
    {
        double page = Document.PageWidth - Document.PagePadding.Left - Document.PagePadding.Right, room = SpaceRoom;
        double beyond = Unwrapped && Window > 0 ? Math.Round(Math.Max(0, page - room), 1) : 0;
        if (Document.Resources[NoteStyles.AroundTablesKey] is not Thickness around || around.Right != beyond) _unfitted = true;
        Put(Document.Resources, NoteStyles.AroundTablesKey, NoteStyles.AroundTables with { Right = beyond });
        foreach (var kind in NoteStyles.InsideKinds) Put(Document.Resources, NoteStyles.InsideKey(kind), NoteStyles.Inside(kind, beyond));

        // A line that is longer than the window begins at the left like the others, and goes on. It has a room of its own for that
        foreach (var (p, width) in Unwrapped ? _aligned : [.. AllParagraphs().Where(IsAligned).Select(p => (p, 0.0))])
        {
            var (kind, key) = (KindOf(p), NoteStyles.InsideKey(KindOf(p)));
            bool longer = beyond > 0 && width > room - 12, was = p.Resources.Contains(key);
            if (longer) Put(p.Resources, key, NoteStyles.Inside(kind, Math.Round(Math.Clamp(page - width - 60, 0, beyond), 1)));
            else if (was) p.Resources.Remove(key);
            if (longer != was && p == CaretPosition.Paragraph) _caretMoved = true;
        }

        static void Put(ResourceDictionary into, string key, Thickness room) { if (!room.Equals(into[key])) into[key] = room; }
    }

    private bool _caretMoved; // the line that is written in went elsewhere, because it is longer than the window now or not any more

    // The window goes sideways to where the caret is now: all the way back when it can be seen there
    private void FollowCaret()
    {
        UpdateLayout();
        if (CaretPosition.GetCharacterRect(LogicalDirection.Forward) is not { IsEmpty: false } at || !(ViewportWidth > 0)) return;
        double x = (at.X - NumbersWidth) / Zoom + HorizontalOffset, room = ViewportWidth - 12;
        double to = x <= room ? 0 : x < HorizontalOffset || x > HorizontalOffset + room ? x - room + 30 : HorizontalOffset;
        if (to != HorizontalOffset) ScrollToHorizontalOffset(to);
    }

    internal static bool InCell(TextElement? on)
    {
        for (DependencyObject? e = on; e is TextElement t; e = t.Parent) if (t is TableCell) return true;
        return false;
    }

    // What the window has for the text. The same with and without a scroll bar, or one could come and go forever
    private double Window => ActualWidth > 0 ? (ActualWidth - 20 - (_numbered && Numbers != null ? Numbers.ActualWidth : 0)) / Zoom : 0;

    private void ZoomChanged()
    {
        if (Unwrapped) MeasureWidth();
        FitSpaces();
        CellsChanged();
        Numbers?.InvalidateMeasure();
        Numbers?.LayoutChanged();
        Dispatcher.BeginInvoke(() => { Found?.InvalidateVisual(); Numbers?.InvalidateVisual(); Sheets?.InvalidateVisual(); }, DispatcherPriority.Loaded);
    }

    // ---- Paragraphs ---------------------------------------------------------------------------------------------------

    public IEnumerable<Paragraph> AllParagraphs() => Places.Paragraphs(Document.Blocks);

    private static IEnumerable<Inline> Flat(IEnumerable<Inline> inlines) => Places.Flat(inlines);

    private List<Paragraph> SelectedParagraphs()
    {
        var list = AllParagraphs().Where(p => p.ContentEnd.CompareTo(Selection.Start) >= 0 && p.ContentStart.CompareTo(Selection.End) <= 0).ToList();
        // A selection that ends right before a paragraph doesn't mean that one
        if (list.Count > 1 && !Selection.IsEmpty && list[^1].ContentStart.CompareTo(Selection.End) == 0) list.RemoveAt(list.Count - 1);
        if (list.Count > 1 && !Selection.IsEmpty && list[^1].ContentStart.GetInsertionPosition(LogicalDirection.Forward).CompareTo(Selection.End) == 0) list.RemoveAt(list.Count - 1);
        return list;
    }

    private static ParaKind KindOf(Paragraph p) => DocXml.KindOf(NoteStyles.GetKind(p));

    public ParaKind KindHere => CaretPosition.Paragraph is { } p ? KindOf(p) : ParaKind.Text;

    public void SetKind(ParaKind kind)
    {
        if (IsReadOnly) return;
        BeginChange();
        try
        {
            var paragraphs = SelectedParagraphs();
            if (kind == ParaKind.Code) { MakeCode(paragraphs); return; }
            foreach (var p in paragraphs)
            {
                if (KindOf(p) == ParaKind.Code) { SplitCode(p, kind); continue; }
                Mark(p, kind);
            }
        }
        finally { EndChange(); }
    }

    private static void Mark(Paragraph p, ParaKind kind)
    {
        bool wasHeading = KindOf(p) is ParaKind.Heading1 or ParaKind.Heading2 or ParaKind.Heading3, heading = kind is ParaKind.Heading1 or ParaKind.Heading2 or ParaKind.Heading3;
        NoteStyles.SetKind(p, DocXml.KindName(kind));
        p.ClearValue(Block.MarginProperty);
        if (!heading && !wasHeading) return;
        foreach (var run in Flat(p.Inlines).OfType<Run>().ToList())
        {
            run.ClearValue(TextElement.FontSizeProperty);
            run.ClearValue(TextElement.FontWeightProperty);
        }
    }

    // Lines of code are one paragraph, so they share one box
    private void MakeCode(List<Paragraph> paragraphs)
    {
        if (paragraphs.Count == 0) return;
        if (paragraphs.All(p => KindOf(p) == ParaKind.Code)) { foreach (var p in paragraphs) SplitCode(p, ParaKind.Text); return; }
        var first = paragraphs[0];
        var text = string.Join("\n", paragraphs.Select(p => PlainText.Text(ParaOf(p))));
        var (map, marks, length) = (MarkMap(), new List<LineMark>(), 0);
        foreach (var p in paragraphs)
        {
            marks.AddRange((map.GetValueOrDefault(p) ?? []).Select(m => m with { At = m.At + length }));
            length += PlainText.Text(ParaOf(p)).Length + 1;
        }
        foreach (var p in paragraphs.Skip(1)) RemoveBlock(p);
        first.Inlines.Clear();
        Mark(first, ParaKind.Code);
        AddLines(first, text);
        PutMarks(first, marks);
        CaretPosition = first.ContentEnd;
        KeepLineAfter(first);
    }

    private static void AddLines(Paragraph p, string text)
    {
        var lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0) p.Inlines.Add(new LineBreak());
            if (lines[i].Length > 0) p.Inlines.Add(new Run(lines[i]));
        }
    }

    private void SplitCode(Paragraph p, ParaKind kind)
    {
        var lines = PlainText.Text(ParaOf(p)).Split('\n');
        var marks = MarkMap().GetValueOrDefault(p) ?? [];
        Block last = p;
        int from = lines[0].Length + 1;
        foreach (var line in lines.Skip(1))
        {
            var next = new Paragraph();
            if (line.Length > 0) next.Inlines.Add(new Run(line));
            Mark(next, kind);
            p.SiblingBlocks.InsertAfter(last, next);
            PutMarks(next, marks.Where(m => m.At >= from && m.At <= from + line.Length).Select(m => m with { At = m.At - from }));
            from += line.Length + 1;
            last = next;
        }
        p.Inlines.Clear();
        if (lines[0].Length > 0) p.Inlines.Add(new Run(lines[0]));
        Mark(p, kind);
        if (marks.Count > 0) PutMarks(p, marks.Where(m => m.At <= lines[0].Length));
        CaretPosition = p.ContentStart;
    }

    private Para ParaOf(Paragraph p) => (Para)DocReader.Read(new TextRange(p.ContentStart, p.ContentEnd), Document, _look).Blocks.Aggregate(new Para(), (all, b) => { foreach (var one in NoteDoc.Paras([b])) all.Inlines.AddRange(one.Inlines); return all; });

    // A box or table at the very end leaves nowhere to go on writing
    private static void KeepLineAfter(Block block)
    {
        if (block.NextBlock == null) block.SiblingBlocks.InsertAfter(block, new Paragraph());
    }

    private static void RemoveBlock(Block b)
    {
        var parent = b.Parent;
        b.SiblingBlocks.Remove(b);
        // A list item or list that is empty now goes too
        while (parent is ListItem { Blocks.Count: 0 } item)
        {
            var list = item.List;
            list.ListItems.Remove(item);
            if (list.ListItems.Count > 0) break;
            parent = list.Parent;
            list.SiblingBlocks.Remove(list);
        }
    }

    // ---- Formatting ---------------------------------------------------------------------------------------------------

    /// <summary>The look of the text at the caret or of the selection; null where it says little about the note: in a heading, code or a mix.</summary>
    public NoteLook? LookHere
    {
        get
        {
            var s = Selection;
            if (s.Start.Paragraph is not { } p || KindOf(p) is not (ParaKind.Text or ParaKind.Quote)) return null;
            if (s.GetPropertyValue(TextElement.FontFamilyProperty) is not FontFamily font || s.GetPropertyValue(TextElement.FontSizeProperty) is not double size
                || s.GetPropertyValue(TextElement.FontWeightProperty) is not FontWeight weight || s.GetPropertyValue(TextElement.FontStyleProperty) is not FontStyle style || s.GetPropertyValue(TextElement.ForegroundProperty) is not SolidColorBrush ink) return null;
            if (s.GetPropertyValue(Inline.BaselineAlignmentProperty) is BaselineAlignment.Superscript or BaselineAlignment.Subscript || LinkAt(s.Start) != null) return null;
            var plain = new[] { "Note.Text", "Note.QuoteText" }.Any(k => (TryFindResource(k) as SolidColorBrush)?.Color == ink.Color);
            return new NoteLook(NoteStyles.NameOf(font), Math.Round(size / NoteLook.PxPerPt, 1), weight.ToOpenTypeWeight() >= 600, style != FontStyles.Normal && KindOf(p) != ParaKind.Quote, plain ? null : NoteColor.Text(ink.Color));
        }
    }

    public bool IsUnderlined => Has(TextDecorationLocation.Underline);
    public bool IsStruck => Has(TextDecorationLocation.Strikethrough);

    private bool Has(TextDecorationLocation line) => Selection.GetPropertyValue(Inline.TextDecorationsProperty) is TextDecorationCollection all && all.Any(d => d.Location == line);

    public void ToggleStrike()
    {
        var lines = new TextDecorationCollection();
        if (IsUnderlined) lines.Add(TextDecorations.Underline);
        if (!IsStruck) lines.Add(TextDecorations.Strikethrough);
        Selection.ApplyPropertyValue(Inline.TextDecorationsProperty, lines);
    }

    public void ToggleUnderline()
    {
        var lines = new TextDecorationCollection();
        if (!IsUnderlined) lines.Add(TextDecorations.Underline);
        if (IsStruck) lines.Add(TextDecorations.Strikethrough);
        Selection.ApplyPropertyValue(Inline.TextDecorationsProperty, lines);
    }

    public void ToggleScript(bool above)
    {
        var want = above ? BaselineAlignment.Superscript : BaselineAlignment.Subscript;
        bool on = Selection.GetPropertyValue(Inline.BaselineAlignmentProperty) is BaselineAlignment now && now == want;
        bool any = Selection.GetPropertyValue(Inline.BaselineAlignmentProperty) is BaselineAlignment.Superscript or BaselineAlignment.Subscript;
        BeginChange();
        double size = Selection.GetPropertyValue(TextElement.FontSizeProperty) is double s ? s / (any ? NoteStyles.SmallScript : 1) : _look.Size * NoteLook.PxPerPt;
        Selection.ApplyPropertyValue(Inline.BaselineAlignmentProperty, on ? BaselineAlignment.Baseline : want);
        Selection.ApplyPropertyValue(TextElement.FontSizeProperty, on ? size : size * NoteStyles.SmallScript);
        EndChange();
    }

    public void ToggleCodeText()
    {
        bool on = Selection.GetPropertyValue(TextElement.FontFamilyProperty) is FontFamily f && TextFormat.IsCodeFont(NoteStyles.NameOf(f));
        Selection.ApplyPropertyValue(TextElement.FontFamilyProperty, NoteStyles.Font(on ? _look.Font : TextFormat.CodeFont));
    }

    /// <summary>Colors the text; null gives it back the theme's own color.</summary>
    public void SetInk(string? color)
    {
        var plain = (TryFindResource("Note.Text") as SolidColorBrush)?.Color ?? NoteColor.LightInk;
        BeginChange();
        Selection.ApplyPropertyValue(TextElement.ForegroundProperty, NoteColor.Brush(color) ?? new SolidColorBrush(plain));
        // Now each piece of the selection is a run of its own, and the color can be taken off it
        if (color == null)
            foreach (var run in AllParagraphs().SelectMany(p => Flat(p.Inlines)).OfType<Run>().Where(r => r.ContentStart.CompareTo(Selection.Start) >= 0 && r.ContentEnd.CompareTo(Selection.End) <= 0).ToList())
                run.ClearValue(TextElement.ForegroundProperty);
        EndChange();
    }

    public void SetHighlight(string? color) => Selection.ApplyPropertyValue(TextElement.BackgroundProperty, NoteColor.Brush(color));

    public void ClearFormatting()
    {
        // Marks aren't formatting, though for the text box they are
        var marks = AllParagraphs().Select(p => (Paragraph: p, Marks: NoteStyles.GetLineMark(p))).Where(p => p.Marks != null).ToList();
        BeginChange();
        foreach (var p in SelectedParagraphs().Where(p => KindOf(p) != ParaKind.Code))
        {
            if (KindOf(p) != ParaKind.Text) Mark(p, ParaKind.Text);
            p.ClearValue(Block.TextAlignmentProperty);
            p.ClearValue(Block.MarginProperty);
        }
        if (Selection.IsEmpty && CaretPosition.Paragraph is { } here) new TextRange(here.ContentStart, here.ContentEnd).ClearAllProperties();
        else Selection.ClearAllProperties();
        foreach (var (p, text) in marks) if (NoteStyles.GetLineMark(p) != text) NoteStyles.SetLineMark(p, text);
        EndChange();
    }

    /// <summary>Puts a box to tick in front of the selected lines, or takes the boxes away.</summary>
    public void ToggleChecklist()
    {
        BeginChange();
        var lines = SelectedParagraphs().Where(p => KindOf(p) != ParaKind.Code).ToList();
        bool all = lines.Count > 0 && lines.All(p => BoxOf(p) != null);
        foreach (var p in lines)
        {
            var box = BoxOf(p);
            if (all) box!.Text = "";
            else if (box == null) p.ContentStart.GetInsertionPosition(LogicalDirection.Forward).InsertTextInRun(PlainText.Unchecked + " ");
        }
        EndChange();
    }

    // The box at the start of a paragraph, with the space after it
    private static TextRange? BoxOf(Paragraph p)
    {
        var start = p.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
        var text = start.GetTextInRun(LogicalDirection.Forward);
        if (text.Length == 0 || text[0] is not (PlainText.Checked or PlainText.Unchecked)) return null;
        return new TextRange(start, start.GetPositionAtOffset(text.Length > 1 && text[1] == ' ' ? 2 : 1));
    }

    private static string TextBefore(Paragraph p, TextPointer caret) => new TextRange(p.ContentStart, caret).Text;

    // ---- Keys ---------------------------------------------------------------------------------------------------------

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        HideHint();
        base.OnPreviewKeyDown(e);
        if (e.Handled || IsReadOnly) return;
        if (IsSizing)
        {
            // Esc puts the line of a table back; nothing is typed while the mouse has it
            if (e.Key == Key.Escape) EndSizing(false);
            e.Handled = true;
            return;
        }
        var mods = Keyboard.Modifiers;
        if (e.Key == Key.Enter && mods is ModifierKeys.None or ModifierKeys.Control) e.Handled = Enter(mods == ModifierKeys.Control);
        else if (e.Key == Key.Back && mods == ModifierKeys.None) e.Handled = Back();
        else if (e.Key == Key.Delete && mods == ModifierKeys.None) e.Handled = DeleteBreak();
        else if (e.Key == Key.Space && mods == ModifierKeys.None) e.Handled = Space();
        else if (e.Key == Key.Tab && mods == ModifierKeys.None) e.Handled = TabInTable();
    }

    /// <summary>Enter; true when it was dealt with here.</summary>
    public bool Enter(bool leave)
    {
        if (Selection.Start.Paragraph is not { } p || NoteStyles.GetLineMark(p) == null) return EnterHere(leave);
        // Each mark stays with its words: before them, Enter only makes room above
        Marks();
        BeginChange();
        try
        {
            if (!EnterHere(leave)) { if (leave) return false; EditingCommands.EnterParagraphBreak.Execute(null, this); }
            DropCopiedMarks();
        }
        finally { EndChange(); }
        return true;
    }

    private bool EnterHere(bool leave)
    {
        if (!Selection.IsEmpty || CaretPosition.Paragraph is not { } p) return false;
        var kind = KindOf(p);
        var before = TextBefore(p, CaretPosition);
        bool atEnd = new TextRange(CaretPosition, p.ContentEnd).IsEmpty;

        if (kind == ParaKind.Code)
        {
            // Ctrl+Enter, or Enter on a second empty line at the end, goes on below the box
            bool empty = atEnd && Flat(p.Inlines).LastOrDefault(i => i is not Run { Text.Length: 0 }) is LineBreak;
            BeginChange();
            try
            {
                if (!leave && !empty) { EditingCommands.EnterLineBreak.Execute(null, this); return true; }
                if (empty && Flat(p.Inlines).Last(i => i is LineBreak) is { } extra) extra.SiblingInlines.Remove(extra);
                var next = new Paragraph();
                p.SiblingBlocks.InsertAfter(p, next);
                CaretPosition = next.ContentStart;
            }
            finally { EndChange(); }
            return true;
        }
        if (leave) return false;

        if (FormatAsTyped && kind == ParaKind.Text && atEnd && before.StartsWith("```", StringComparison.Ordinal) && before.Skip(3).All(char.IsLetterOrDigit))
        {
            BeginChange();
            p.Inlines.Clear();
            Mark(p, ParaKind.Code);
            KeepLineAfter(p);
            CaretPosition = p.ContentStart;
            EndChange();
            return true;
        }
        if (FormatAsTyped && kind == ParaKind.Text && atEnd && before is "---" or "***")
        {
            BeginChange();
            p.Inlines.Clear();
            Mark(p, ParaKind.Rule);
            var next = new Paragraph();
            p.SiblingBlocks.InsertAfter(p, next);
            CaretPosition = next.ContentStart;
            EndChange();
            return true;
        }
        if (BoxOf(p) is { } box && before.Length >= box.Text.Length)
        {
            BeginChange();
            if (PlainText.Text(ParaOf(p)).Trim().Length <= 1) box.Text = ""; // Enter on an empty box ends the list
            else
            {
                EditingCommands.EnterParagraphBreak.Execute(null, this);
                if (CaretPosition.Paragraph is { } next)
                {
                    var start = next.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
                    start.InsertTextInRun(PlainText.Unchecked + " ");
                    CaretPosition = next.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetPositionAtOffset(2) ?? next.ContentEnd;
                }
            }
            EndChange();
            return true;
        }
        if (kind == ParaKind.Text) return false;

        BeginChange();
        if (kind == ParaKind.Quote && before.Length == 0 && atEnd) Mark(p, ParaKind.Text); // Enter on an empty line ends the quote
        else
        {
            EditingCommands.EnterParagraphBreak.Execute(null, this);
            if (CaretPosition.Paragraph is { } next)
            {
                if (kind == ParaKind.Quote) Mark(next, ParaKind.Quote);
                else if (before.Length == 0 && !atEnd && next.PreviousBlock is Paragraph above) { Mark(above, ParaKind.Text); Mark(next, kind); } // room above a heading
                else Mark(next, atEnd ? ParaKind.Text : kind);
            }
        }
        EndChange();
        return true;
    }

    /// <summary>Backspace at the start of a heading, quote or box first makes it ordinary text.</summary>
    public bool Back()
    {
        if (DeletesBeside(back: true)) return true;
        if (!Selection.IsEmpty || CaretPosition.Paragraph is not { } p) return false;
        if (TextBefore(p, CaretPosition).Length > 0) return false;
        if (KindOf(p) == ParaKind.Text)
        {
            // A divider above goes as a whole
            if (p.PreviousBlock is Paragraph rule && KindOf(rule) == ParaKind.Rule) { BeginChange(); rule.SiblingBlocks.Remove(rule); EndChange(); return true; }
            if (NoteStyles.GetLineMark(p) == null) return false;
            Join(EditingCommands.Backspace);
            return true;
        }
        BeginChange();
        if (KindOf(p) == ParaKind.Code) SplitCode(p, ParaKind.Text); else Mark(p, ParaKind.Text);
        EndChange();
        return true;
    }

    /// <summary>Delete at the end of a line, when the next one is marked: joined to this one it keeps its marks.</summary>
    public bool DeleteBreak()
    {
        if (DeletesBeside(back: false)) return true;
        if (!Selection.IsEmpty || CaretPosition.Paragraph is not { } p || p.NextBlock is not Paragraph next || NoteStyles.GetLineMark(next) == null || !new TextRange(CaretPosition, p.ContentEnd).IsEmpty) return false;
        Join(EditingCommands.Delete);
        return true;
    }

    private static readonly Regex NumberStart = new(@"^\d{1,3}[.)]$", RegexOptions.Compiled);

    /// <summary>A space after "#", "-", "1.", "[]" or ">" at the start of a line turns it into what that means in Markdown.</summary>
    public bool Space()
    {
        if (!FormatAsTyped || !Selection.IsEmpty || CaretPosition.Paragraph is not { } p || KindOf(p) != ParaKind.Text) return false;
        var before = TextBefore(p, CaretPosition);
        if (before.Length is 0 or > 4) return false;
        bool inList = p.Parent is ListItem;
        ParaKind? kind = before switch { "#" => ParaKind.Heading1, "##" => ParaKind.Heading2, "###" => ParaKind.Heading3, ">" => ParaKind.Quote, _ => null };
        bool bullet = before is "-" or "*", number = NumberStart.IsMatch(before);
        var box = before switch { "[]" or "[ ]" => PlainText.Unchecked, "[x]" or "[X]" => PlainText.Checked, _ => '\0' };
        if (kind == null && box == '\0' && !((bullet || number) && !inList) || kind != null && inList) return false;
        BeginChange();
        try
        {
            new TextRange(p.ContentStart, CaretPosition).Text = box == '\0' ? "" : box + " ";
            if (box != '\0') CaretPosition = p.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetPositionAtOffset(2) ?? p.ContentEnd;
            else if (kind is { } k) Mark(p, k);
            else if (bullet) EditingCommands.ToggleBullets.Execute(null, this);
            else
            {
                EditingCommands.ToggleNumbering.Execute(null, this);
                if (int.TryParse(before[..^1], out int start) && start > 1 && CaretPosition.Paragraph?.Parent is ListItem { List: { } list }) list.StartIndex = start;
            }
        }
        finally { EndChange(); }
        return true;
    }

    // ---- Mouse --------------------------------------------------------------------------------------------------------

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Control && PressLine(e.GetPosition(this), e.ClickCount, Keyboard.Modifiers == ModifierKeys.Control))
        {
            if (IsSizing) CaptureMouse();
            _pressed = null;
            e.Handled = true;
            return;
        }
        if (!IsReadOnly && e.ClickCount == 1 && Keyboard.Modifiers == ModifierKeys.None && BoxAt(e.GetPosition(this)) is { } box)
        {
            Tick(box);
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control && AddressAt(e.GetPosition(this)) is { } address)
        {
            Follow(address, true);
            e.Handled = true;
            return;
        }
        // A link to a note opens when the button is let go of at the same place: otherwise text is being selected. (Where nothing can be written, Windows itself sees to it.)
        _pressed = !IsReadOnly && e.ClickCount == 1 && Keyboard.Modifiers == ModifierKeys.None && NoteAt(e.GetPosition(this)) is { } id ? (id, e.GetPosition(this)) : null;
        base.OnPreviewMouseLeftButtonDown(e);
    }

    private (string Id, Point At)? _pressed;

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (IsSizing)
        {
            DragLine(e.GetPosition(this));
            EndSizing(true);
            e.Handled = true;
            return;
        }
        base.OnPreviewMouseLeftButtonUp(e);
        var (pressed, at) = (_pressed, e.GetPosition(this));
        _pressed = null;
        // The text box is done with the click first
        if (pressed is { } p && Math.Abs(at.X - p.At.X) < 4 && Math.Abs(at.Y - p.At.Y) < 4) Dispatcher.BeginInvoke(() => Follow(NoteLink.To(p.Id), false), DispatcherPriority.Input);
    }

    private string? NoteAt(Point point) => GetPositionFromPoint(point, false) is { } at && LinkAt(at) is { NavigateUri: { } uri } ? NoteLink.IdOf(uri.OriginalString) : null;

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        if (IsSizing)
        {
            if (e.LeftButton == MouseButtonState.Pressed) DragLine(e.GetPosition(this)); else EndSizing(true);
            e.Handled = true;
            return;
        }
        base.OnPreviewMouseMove(e);
        if (e.LeftButton != MouseButtonState.Released) return;
        var at = e.GetPosition(this);
        var line = TableLineAt(at);
        HintAt(line);
        Cursor = IsReadOnly ? null : line != null ? line.IsColumn ? Cursors.SizeWE : Cursors.SizeNS : BoxAt(at) != null || NoteAt(at) != null ? Cursors.Hand : null;
    }

    // Something else took the mouse, such as another program that came to the front
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (!IsMouseCaptured) EndSizing(false);
    }

    private TextRange? BoxAt(Point point)
    {
        if (GetPositionFromPoint(point, false)?.Paragraph is not { } p || KindOf(p) == ParaKind.Code || BoxOf(p) is not { } box) return null;
        var left = box.Start.GetCharacterRect(LogicalDirection.Forward);
        var right = box.Start.GetPositionAtOffset(1).GetCharacterRect(LogicalDirection.Backward);
        return !left.IsEmpty && !right.IsEmpty && point.X >= left.X - 2 && point.X <= right.X + 2 && point.Y >= left.Y && point.Y <= left.Bottom ? box : null;
    }

    private void Tick(TextRange box)
    {
        var one = new TextRange(box.Start, box.Start.GetPositionAtOffset(1));
        BeginChange();
        one.Text = (one.Text == PlainText.Checked.ToString() ? PlainText.Unchecked : PlainText.Checked).ToString();
        EndChange();
    }

    // ---- Links --------------------------------------------------------------------------------------------------------

    private static readonly Regex Address = new(@"(?:https?://|www\.)[^\s<>""]+[^\s<>"".,;:!?)\]'*_]", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public Hyperlink? LinkAt(TextPointer? at)
    {
        for (DependencyObject? e = at?.Parent; e is TextElement t; e = t.Parent) if (t is Hyperlink h) return h;
        return null;
    }

    /// <summary>The web address written at this point, whether it is a link or only text.</summary>
    public string? AddressAt(Point point)
    {
        if (GetPositionFromPoint(point, false) is not { } at) return null;
        if (LinkAt(at) is { NavigateUri: { } uri }) return uri.OriginalString;
        if (at.Paragraph is not { } p) return null;
        int index = TextBefore(p, at).Length;
        var match = Address.Matches(new TextRange(p.ContentStart, p.ContentEnd).Text).FirstOrDefault(m => m.Index <= index && index <= m.Index + m.Length);
        return match == null ? null : match.Value.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + match.Value : match.Value;
    }

    /// <summary>A link to another note was clicked: which one, and whether it is to come beside this one.</summary>
    public event Action<string, bool>? NoteWanted;
    /// <summary>"[[" was typed, for a link to another note.</summary>
    public event Action<NoteEditor>? NoteLinkTyped;
    /// <summary>What the note with this id is called now.</summary>
    public Func<string, string?>? NameOfNote { get; set; }

    /// <summary>Goes where a link leads: to another note, or to the web.</summary>
    public void Follow(string? address, bool beside)
    {
        if (NoteLink.IdOf(address) is { } id) NoteWanted?.Invoke(id, beside); else OpenLink(address);
    }

    // The note may have another name by now
    private void NameLink(object sender, ToolTipEventArgs e)
    {
        for (var o = e.OriginalSource as DependencyObject; o is TextElement t; o = t.Parent)
            if (t is Hyperlink { NavigateUri: { } uri } link && NoteLink.IdOf(uri.OriginalString) is { } id) link.ToolTip = (NameOfNote == null ? "" : NameOfNote(id) is { } name ? name + "\n" : "This note was deleted\n") + NoteLink.TipFor(uri.OriginalString);
    }

    protected override void OnTextInput(TextCompositionEventArgs e)
    {
        base.OnTextInput(e);
        if (e.Text == "[" && FormatAsTyped && !IsReadOnly && NoteLinkTyped != null)
            // The text box puts in what was typed a moment later
            Dispatcher.BeginInvoke(() => { if (Selection.IsEmpty && KindHere != ParaKind.Code && CaretPosition.GetTextInRun(LogicalDirection.Backward).EndsWith("[[", StringComparison.Ordinal)) NoteLinkTyped?.Invoke(this); }, DispatcherPriority.ContextIdle);
    }

    /// <summary>Selects what was typed right before the caret, to put something in its place.</summary>
    public void SelectTyped(string text)
    {
        if (CaretPosition.GetTextInRun(LogicalDirection.Backward).EndsWith(text, StringComparison.Ordinal) && CaretPosition.GetPositionAtOffset(-text.Length) is { } start) Selection.Select(start, CaretPosition);
    }

    /// <summary>Opens a web or mail address with the program Windows has for it, and nothing else.</summary>
    public static void OpenLink(string? address)
    {
        if (address == null || !Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https" or "mailto")) return;
        try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { Log.Warn("A link couldn't be opened", e); }
    }

    /// <summary>Makes the selection a link, or puts a new one at the caret. Null takes the link away.</summary>
    public void SetLink(string? address, string? text = null)
    {
        BeginChange();
        try
        {
            if (LinkAt(Selection.Start) is { } old)
            {
                if (address != null)
                {
                    old.NavigateUri = DocBuilder.LinkUri(address);
                    old.ToolTip = NoteLink.TipFor(address);
                    if (!string.IsNullOrEmpty(text) && text != new TextRange(old.ContentStart, old.ContentEnd).Text) { old.Inlines.Clear(); old.Inlines.Add(new Run(text)); }
                    return;
                }
                while (old.Inlines.FirstInline is { } inner) { old.Inlines.Remove(inner); old.SiblingInlines.InsertBefore(old, inner); }
                old.SiblingInlines.Remove(old);
                return;
            }
            if (address == null) return;
            var words = !string.IsNullOrEmpty(text) ? text : Selection.IsEmpty ? address : Selection.Text.Replace("\r\n", " ");
            var para = new Para();
            para.Add(words, default, address);
            Insert(new NoteDoc([para]));
        }
        finally { EndChange(); }
    }

    // ---- Clipboard ----------------------------------------------------------------------------------------------------

    private void OnCopy(object sender, DataObjectCopyingEventArgs e)
    {
        if (Selection.IsEmpty) return;
        try
        {
            var doc = Selected();
            e.DataObject.SetData(ClipboardFormat, DocXml.Write(doc));
            var (flat, images) = SpaceArt.Flatten(doc, _images, font: _look.Font);
            e.DataObject.SetData(DataFormats.Html, HtmlWriter.ForClipboard(HtmlWriter.Fragment(flat, images)));
            e.DataObject.SetData(DataFormats.UnicodeText, PlainText.Write(doc, "\r\n"));
        }
        catch (Exception x) { Log.Warn("The selection was copied without the app's own form", x); }
    }

    // Words out of the middle of a heading are only words
    private NoteDoc Selected()
    {
        var doc = DocReader.Read(Selection, Document, _look, MarkMap());
        if (doc.Blocks is [Para { Kind: not ParaKind.Text } p] && Selection.Start.Paragraph is { } here && !(TextBefore(here, Selection.Start).Length == 0 && new TextRange(Selection.End, here.ContentEnd).IsEmpty))
        {
            if (p.IsHeading) foreach (var t in p.Inlines.OfType<TextInline>()) t.Format = t.Format with { Bold = false };
            p.Kind = ParaKind.Text;
        }
        return doc;
    }

    private void OnPaste(object sender, DataObjectPastingEventArgs e)
    {
        e.CancelCommand();
        if (!IsReadOnly) Paste(e.SourceDataObject);
    }

    /// <summary>Puts in what another program (or this one) copied, in the best form it has.</summary>
    public void Paste(IDataObject data)
    {
        try
        {
            var text = Try(() => data.GetData(DataFormats.UnicodeText, true) as string);
            if (KindHere == ParaKind.Code && text != null) { InsertText(text); return; }
            if (Try(() => data.GetData(ClipboardFormat) as string) is { Length: > 0 } own) { Insert(DocXml.Read(own)); return; }
            if (Try(() => data.GetData(DataFormats.Html) as string) is { Length: > 0 } html && HtmlParser.Parse(html, _images) is { Blocks.Count: > 0 } page) { Insert(page); return; }
            if (Try(() => data.GetData(DataFormats.Rtf) as string) is { Length: > 0 } rtf && FromRtf(rtf) is { Blocks.Count: > 0 } rich) { Insert(rich); return; }
            if (ImageIn(data) is { } picture) { InsertImage(picture); return; }
            if (!string.IsNullOrEmpty(text)) InsertText(text);
        }
        catch (Exception x)
        {
            Log.Error("Pasting went wrong", x);
            if (Try(() => data.GetData(DataFormats.UnicodeText, true) as string) is { Length: > 0 } text) Selection.Text = text;
        }
    }

    // Another program may answer with an error, or not at all
    private static T? Try<T>(Func<T?> get) where T : class
    {
        try { return get(); }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or OutOfMemoryException or IOException or ArgumentException or NotSupportedException or System.Runtime.InteropServices.ExternalException) { return null; }
    }

    private NoteDoc? FromRtf(string rtf)
    {
        try { return Exporter.FromRtf(System.Text.Encoding.Latin1.GetBytes(rtf), _look, _images); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.Windows.Markup.XamlParseException) { return null; }
    }

    public static byte[]? ImageIn(IDataObject data)
    {
        if (Try(() => data.GetData("PNG") as MemoryStream) is { Length: > 0 } png) return png.ToArray();
        if (Try(() => data.GetData(DataFormats.Bitmap, true) as BitmapSource) is { } bitmap)
            return DocReader.Png(new FormatConvertedBitmap(bitmap, PixelFormats.Bgr32, null, 0)); // old programs leave the see-through part empty
        return null;
    }

    public void PasteText()
    {
        if (!IsReadOnly && Try(() => Clipboard.GetText(TextDataFormat.UnicodeText)) is { Length: > 0 } text) InsertText(text);
    }

    public void PasteMarkdown()
    {
        if (!IsReadOnly && Try(() => Clipboard.GetText(TextDataFormat.UnicodeText)) is { Length: > 0 } text) Insert(MarkdownParser.Parse(text));
    }

    /// <summary>Puts in plain text, which takes on the look of the text around it.</summary>
    public void InsertText(string text)
    {
        text = DocXml.Clean(text.Replace("\r\n", "\n").Replace('\r', '\n'));
        bool splits = text.Contains('\n') && Marks().Count > 0;
        BeginChange();
        try
        {
            if (!Selection.IsEmpty) Selection.Text = "";
            LineAtCaret();
            var lines = text.Split('\n');
            bool code = KindHere == ParaKind.Code;
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                {
                    if (code) CaretPosition = CaretPosition.InsertLineBreak();
                    else CaretPosition = CaretPosition.InsertParagraphBreak();
                }
                if (lines[i].Length == 0) continue;
                var at = CaretPosition.GetInsertionPosition(LogicalDirection.Backward) ?? CaretPosition;
                Selection.Select(at, at);
                Selection.Text = lines[i];
                CaretPosition = Selection.End;
            }
            if (splits) DropCopiedMarks();
        }
        finally { EndChange(); }
    }

    /// <summary>Puts a picture in the note, in a space of its own.</summary>
    public void InsertImage(byte[] data) => InsertPictures([data]);

    /// <summary>Puts a piece of a note in place of the selection, as one step to undo.</summary>
    public void Insert(NoteDoc doc)
    {
        if (doc.Blocks.Count == 0) return;
        // A copy of a marked line doesn't take the mark from the line itself; one that was cut brings it along
        var before = Marks().Select(m => m.Name).ToHashSet();
        foreach (var p in NoteDoc.Paras(doc.Blocks).Where(p => p.Mark != null))
        {
            var come = LineMark.Read(p.Mark).Where(m => !before.Contains(m.Name)).ToList();
            foreach (var m in come) _places.Remove(m.Name);
            if (come.Count > 0) _mayHaveMarks = true;
            p.Mark = LineMark.Write(come);
        }
        CellsCome(doc);
        var builder = new DocBuilder(_images, _look);
        BeginChange();
        try
        {
            if (!Selection.IsEmpty) Selection.Text = "";
            if (LineAtCaret() is not { } here)
            {
                here = new Paragraph();
                if (Document.Blocks.LastBlock is { } end) Document.Blocks.InsertAfter(end, here); else Document.Blocks.Add(here);
                CaretPosition = here.ContentStart;
            }
            bool empty = KindOf(here) == ParaKind.Text && here.Inlines.All(i => i is Run { Text.Length: 0 });

            // Words within a line go into the line
            if (doc.Blocks is [Para only] && (only.Kind == ParaKind.Text || !empty && only.Kind is not (ParaKind.Code or ParaKind.Rule)))
            {
                int at = Places.OffsetOf(here, CaretPosition);
                InsertInlines(builder.Inlines(only));
                if (only.Mark != null) NoteStyles.SetLineMark(here, LineMark.Write(LineMark.Read(NoteStyles.GetLineMark(here)).Concat(LineMark.Read(only.Mark).Select(m => m with { At = m.At + at }))));
                return;
            }

            var blocks = doc.Blocks.ToList();
            TextPointer? tail = null;
            Block last = here;
            bool atEnd = new TextRange(CaretPosition, here.ContentEnd).IsEmpty;
            if (!empty)
            {
                bool atStart = TextBefore(here, CaretPosition).Length == 0;
                if (!atEnd)
                {
                    tail = CaretPosition.InsertParagraphBreak();
                    if (tail.Paragraph is { } second) NoteStyles.SetKind(second, NoteStyles.GetKind(here));
                    // The break may have made a new paragraph above or below: go on from the one above
                    here = tail.Paragraph?.PreviousBlock as Paragraph ?? here;
                    last = here;
                }
                if (!atStart && blocks[0] is Para { Kind: ParaKind.Text } first)
                {
                    CaretPosition = here.ContentEnd;
                    InsertInlines(builder.Inlines(first));
                    blocks.RemoveAt(0);
                }
                empty = atStart && !atEnd;
            }
            foreach (var block in builder.Blocks(blocks))
            {
                last.SiblingBlocks.InsertAfter(last, block);
                last = block;
            }
            if (empty && !ReferenceEquals(last, here)) here.SiblingBlocks.Remove(here);
            if (last is not Paragraph lastLine || KindOf(lastLine) is ParaKind.Code or ParaKind.Rule) KeepLineAfter(last);
            CaretPosition = last is Paragraph p && KindOf(p) != ParaKind.Rule ? p.ContentEnd : (last.NextBlock?.ContentStart ?? last.ContentEnd).GetInsertionPosition(LogicalDirection.Forward);
            if (before.Count > 0) DropCopiedMarks();
        }
        finally { EndChange(); }
    }

    private void InsertInlines(List<Inline> inlines)
    {
        if (inlines.Count == 0) return;
        var mark = new Run("", CaretPosition.GetInsertionPosition(LogicalDirection.Forward));
        foreach (var i in inlines) mark.SiblingInlines.InsertBefore(mark, i);
        CaretPosition = inlines[^1].ContentEnd;
        mark.SiblingInlines.Remove(mark);
        if (inlines[^1] is InlineUIContainer or LineBreak) CaretPosition = inlines[^1].ElementEnd;
    }

    public void InsertRule() => Insert(new NoteDoc([new Para { Kind = ParaKind.Rule }]));

    // ---- Pictures -----------------------------------------------------------------------------------------------------

    public Image? ImageAt(Point point)
    {
        for (DependencyObject? e = InputHitTest(point) as DependencyObject; e != null && e != this; e = e is Visual ? VisualTreeHelper.GetParent(e) : (e as FrameworkContentElement)?.Parent)
            if (e is Image { Tag: string } image) return image;
        return null;
    }

    /// <summary>Shows a picture at a part of its own size.</summary>
    public void SizeImage(Image image, double part)
    {
        if (image.Source is not BitmapSource source || image.Parent is not InlineUIContainer old || image.Tag is not string id) return;
        BeginChange();
        // A new one in its place, so that it counts as a change to the note and can be undone
        var made = new DocBuilder(_images, _look).Picture(new ImageInline { Id = id, Width = Math.Max(16, source.Width * part) });
        old.SiblingInlines.InsertAfter(old, made);
        old.SiblingInlines.Remove(old);
        EndChange();
    }

    public byte[]? ImageData(Image image) => image.Tag is string id ? _images.Get(id) : null;
}
