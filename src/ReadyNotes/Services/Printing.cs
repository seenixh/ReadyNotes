using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using ReadyNotes.Documents;

namespace ReadyNotes.Services;

/// <summary>How a note is printed this time. The title and the number stand where the note has no header or footer of its own.</summary>
public sealed record PrintSetup(bool Title = true, bool Numbers = true, double Scale = 1);

/// <summary>A note laid out on pages, black on white, with its header and footer.</summary>
public sealed class NotePages : DocumentPaginator
{
    private readonly DynamicDocumentPaginator _pages;
    private readonly FlowDocument _flow;
    private readonly string _title;
    private readonly PageSetup _page;
    private readonly PrintSetup _setup;
    private readonly DateTime _day = DateTime.Today;
    private Size _size;
    private readonly List<(Stamp Stamp, TextElement At)> _stamps;
    private readonly Dictionary<Stamp, (System.Windows.Media.Imaging.BitmapSource Picture, Rect Box)> _flat = [];
    private readonly INoteImages _images;
    private readonly string _font;

    public NotePages(NoteDoc doc, string title, NoteLook look, INoteImages images, PageSetup page, Size sheet, PrintSetup setup, bool draws = true)
    {
        look = look with { Size = look.Size * setup.Scale };
        var around = page.Around(sheet, setup.Title || page.Header.Length > 0, setup.Numbers || page.Footer.Length > 0);
        var room = new Size(Math.Max(20, sheet.Width - around.Left - around.Right), Math.Max(20, sheet.Height - around.Top - around.Bottom - 10));
        var builder = new DocBuilder(images, look, forPrint: true) { Sheet = room, Fine = draws ? 3 : 0 };
        _flow = builder.Build(draws ? Stamp.IntoText(doc) : doc);
        (_stamps, _images, _font) = (builder.Stamps, images, look.Font);
        (_title, _page, _setup, _size) = (title, page, setup, sheet);
        _flow.PageWidth = sheet.Width;
        _flow.PageHeight = sheet.Height;
        _flow.ColumnWidth = double.PositiveInfinity;
        _flow.PagePadding = around;
        Fit(_flow.Blocks, sheet.Width - around.Left - around.Right);
        Editing.CellRoom.ForPaper(_flow, room.Height);
        _pages = (DynamicDocumentPaginator)((IDocumentPaginatorSource)_flow).DocumentPaginator;
        _pages.PageSize = sheet;
        _pages.ComputePageCount();
    }

    // Pictures wider than the paper are made to fit it, and tables take as much of it as they do of the window
    private static void Fit(BlockCollection blocks, double width)
    {
        foreach (var block in blocks)
            switch (block)
            {
                case Paragraph p:
                    foreach (var image in p.Inlines.OfType<InlineUIContainer>().Select(c => c.Child).OfType<System.Windows.Controls.Image>()) if (image.Width > width) image.Width = width;
                    break;
                case BlockUIContainer { Child: System.Windows.Controls.Image image } when image.Width > width: (image.Width, image.Height) = (width, image.Height * width / image.Width); break;
                case List l: foreach (var i in l.ListItems) Fit(i.Blocks, width - 40); break;
                case Table t:
                    if (NoteStyles.GetTableShare(t) is < 1 and var share) { t.Margin = NoteStyles.AroundTables with { Right = Math.Round(width * (1 - share), 1) }; width *= share; }
                    double all = Math.Max(1e-9, t.Columns.Sum(c => c.Width.Value));
                    foreach (var p in TablePlaces.Of(t.RowGroups.SelectMany(g => g.Rows).Select(r => (IEnumerable<TableCell>)r.Cells).ToList(), c => (c.RowSpan, c.ColumnSpan)))
                        Fit(p.Cell.Blocks, Math.Max(16, width * t.Columns.Skip(p.Column).Take(p.Columns).Sum(c => c.Width.Value) / all - 16));
                    break;
            }
    }

    /// <summary>For each page after the first: the paragraph it starts in, and how many characters into it. Below 0 the paragraph stands for a picture space: -1 is the first one.</summary>
    public List<(int Paragraph, int Offset)> Starts()
    {
        var numbers = new Dictionary<Paragraph, int>();
        foreach (var p in Places.Paragraphs(_flow.Blocks)) numbers[p] = numbers.Count;
        var spaces = Places.Spaces(_flow.Blocks).ToList();
        var starts = new List<(int, int)>();
        for (int i = 1; i < PageCount; i++)
        {
            using var page = _pages.GetPage(i);
            if (_pages.GetPagePosition(page) is not TextPointer at) continue;
            if (spaces.FindIndex(s => at.CompareTo(s.ElementStart) >= 0 && at.CompareTo(s.ElementEnd) < 0) is >= 0 and var space) starts.Add((-1 - space, 0));
            else if ((at.Paragraph ?? at.GetInsertionPosition(LogicalDirection.Forward)?.Paragraph) is { } p && numbers.TryGetValue(p, out int number))
                starts.Add((number, at.Paragraph == p ? Places.OffsetOf(p, at) : 0));
        }
        return starts;
    }

    public override DocumentPage GetPage(int number)
    {
        var page = _pages.GetPage(number);
        if (page == DocumentPage.Missing) return page;
        var all = new ContainerVisual();
        // Asked for again, the page is the same one, and can only be in one place
        if (VisualTreeHelper.GetParent(page.Visual) is ContainerVisual before) before.Children.Remove(page.Visual);
        all.Children.Add(page.Visual);
        var extra = new DrawingVisual();
        using (var d = extra.RenderOpen())
        {
            foreach (var (stamp, at) in _stamps)
            {
                if (page is not IContentHost host || _pages.GetPageNumber(at.ContentStart) != number || BoxOf(stamp, at, host) is not { } box) continue;
                if (stamp.IsPicture)
                {
                    // As one picture, like picture spaces: what is blurred on it can't be made sharp again
                    if (!_flat.TryGetValue(stamp, out var flat)) _flat[stamp] = flat = stamp.Flat(3, _images, _font);
                    double by = box.Width / stamp.Width;
                    d.DrawImage(flat.Picture, new Rect(box.X + flat.Box.X * by, box.Y + flat.Box.Y * by, flat.Box.Width * by, flat.Box.Height * by));
                    continue;
                }
                if (stamp.Opacity >= 1) { stamp.Draw(d, box); continue; }
                // As one picture, or its parts would be seen through each other
                d.PushOpacity(stamp.Opacity);
                d.DrawImage((stamp with { Opacity = 1 }).Flat(4).Picture, stamp.In(box).Bounds);
                d.Pop();
            }
            var around = _flow.PagePadding;
            double width = _size.Width - around.Left - around.Right;
            void Line(string text, ParaAlign align, double middle)
            {
                var line = new FormattedText(PageSetup.Fill(text, _title, number + 1, _pages.PageCount, _day), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Brushes.DimGray, 1)
                {
                    MaxTextWidth = Math.Max(50, width), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis,
                    TextAlignment = align switch { ParaAlign.Center => TextAlignment.Center, ParaAlign.Right => TextAlignment.Right, _ => TextAlignment.Left },
                };
                d.DrawText(line, new Point(around.Left, middle - line.Height / 2));
            }
            if (_page.Header.Length > 0) Line(_page.Header, _page.HeaderAlign, around.Top / 2);
            else if (_setup.Title) Line("{title}", ParaAlign.Left, around.Top / 2);
            if (_page.Footer.Length > 0) Line(_page.Footer, _page.FooterAlign, _size.Height - around.Bottom / 2);
            else if (_setup.Numbers) Line("{page} / {pages}", ParaAlign.Center, _size.Height - around.Bottom / 2);
        }
        all.Children.Add(extra);
        return new DocumentPage(all, _size, page.BleedBox, page.ContentBox);
    }

    // Where a sticker is on its page: beside the same word or line as on the screen, and all of it on the paper
    private Rect? BoxOf(Stamp stamp, TextElement at, IContentHost page)
    {
        var line = Rect.Empty;
        if (at is not Paragraph p) line = page.GetRectangles(at).FirstOrDefault(Rect.Empty);
        else if (p.Inlines.LastInline is { } last && page.GetRectangles(last).LastOrDefault(Rect.Empty) is { IsEmpty: false } end) line = new Rect(end.Right, end.Y, 0, end.Height);
        else line = page.GetRectangles(p).FirstOrDefault(Rect.Empty);
        if (line.IsEmpty) return null;
        double by = _setup.Scale;
        var box = new Rect((stamp.ByWord ? line.X : _flow.PagePadding.Left) + stamp.X * by, line.Y + stamp.Below * by, stamp.Width * by, stamp.Height * by);
        var all = stamp.In(box).Bounds;
        box.Offset(Math.Clamp(all.X, 0, Math.Max(0, _size.Width - all.Width)) - all.X, Math.Clamp(all.Y, 0, Math.Max(0, _size.Height - all.Height)) - all.Y);
        return box;
    }

    /// <summary>Where on a page the links to web pages are.</summary>
    public List<(Rect Box, Uri To)> LinksOn(int number)
    {
        var links = new List<(Rect, Uri)>();
        using var page = _pages.GetPage(number);
        if (page is not IContentHost host) return links;
        foreach (var link in LinksIn(_flow))
            foreach (var box in host.GetRectangles(link)) if (box is { Width: > 0, Height: > 0 }) links.Add((box, link.NavigateUri));
        return links;
    }

    private List<Hyperlink>? _links;

    private List<Hyperlink> LinksIn(FlowDocument flow) => _links ??= Places.Paragraphs(flow.Blocks).SelectMany(p => p.Inlines).OfType<Hyperlink>().Where(l => l.NavigateUri is { IsAbsoluteUri: true }).ToList();

    public override bool IsPageCountValid => _pages.IsPageCountValid;
    public override int PageCount => _pages.PageCount;
    public override Size PageSize { get => _size; set { _size = value; _pages.PageSize = value; } }
    public override IDocumentPaginatorSource Source => _flow;
}
