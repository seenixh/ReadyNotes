using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using ReadyNotes.Documents;
using ReadyNotes.Editing;
using ReadyNotes.Services;
using ReadyNotes.Views;

namespace ReadyNotes.Tests;

/// <summary>Margins, headers, footers, and where pages end.</summary>
public class PageTests
{
    private static NoteDoc Long(int paragraphs = 90) => MarkdownParser.Parse("# Start\n\n" + string.Join("\n\n", Enumerable.Range(1, paragraphs).Select(i => $"p{i} " + string.Concat(Enumerable.Repeat("words on a page ", i % 4 * 9 + 1)))) + "\n\n- list a\n- list b\n\n| A | B |\n| --- | --- |\n| 1 | 2 |\n\nend");

    private static NotePages Pages(NoteDoc doc, PageSetup page, PrintSetup? setup = null) => new(doc, "My title", NoteLook.Default, new FakeImages(), page, page.Sheet, setup ?? new());

    // The words drawn on a page, with where they are
    private static List<(string Text, Rect Box)> Drawn(DocumentPaginator pages, int number)
    {
        var all = new List<(string, Rect)>();
        void Look(Visual v, Matrix at)
        {
            if (VisualTreeHelper.GetTransform(v) is { } t) at = t.Value * at;
            var o = VisualTreeHelper.GetOffset(v);
            at = new Matrix(1, 0, 0, 1, o.X, o.Y) * at;
            void In(Drawing d, Matrix m)
            {
                if (d is DrawingGroup g) { if (g.Transform != null) m = g.Transform.Value * m; foreach (var c in g.Children) In(c, m); }
                else if (d is GlyphRunDrawing { GlyphRun: { Characters: { } text } run }) { var b = run.ComputeAlignmentBox(); b.Offset(run.BaselineOrigin.X, run.BaselineOrigin.Y); b.Transform(m); all.Add((new string([.. text]), b)); }
            }
            if (VisualTreeHelper.GetDrawing(v) is { } drawing) In(drawing, at);
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(v); i++) if (VisualTreeHelper.GetChild(v, i) is Visual child) Look(child, at);
        }
        Look(pages.GetPage(number).Visual, Matrix.Identity);
        return all;
    }

    private static string Text(DocumentPaginator pages, int number) => string.Concat(Drawn(pages, number).Select(d => d.Text));

    [Fact]
    public void Margins_header_and_footer_are_on_every_page() => Ui.Run(() =>
    {
        var doc = Long();
        var plain = Pages(doc, PageSetup.Original);
        Assert.InRange(plain.PageCount, 3, 12);
        Assert.Contains("My title", Text(plain, 1));
        Assert.Contains($"2 / {plain.PageCount}", Text(plain, 1));
        // Without them, only the note's text is there
        var bare = Pages(doc, PageSetup.Original, new PrintSetup(false, false));
        Assert.DoesNotContain("My title", Text(bare, 1)); Assert.DoesNotContain(" / ", Text(bare, 1));

        var own = new PageSetup { Left = 144, Right = 108, Top = 100, Bottom = 90, Header = "Head of {title}", HeaderAlign = ParaAlign.Right, Footer = "Page {page} of {pages}, {date}", FooterAlign = ParaAlign.Left };
        var pages = Pages(doc, own);
        Assert.True(pages.PageCount > plain.PageCount);
        for (int i = 0; i < pages.PageCount; i++)
        {
            var drawn = Drawn(pages, i);
            var text = string.Concat(drawn.Select(d => d.Text));
            Assert.Contains("Head of My title", text);
            Assert.Contains($"Page {i + 1} of {pages.PageCount}, {DateTime.Today:d}", text);
            Assert.DoesNotContain(" / ", text); // these take the place of the usual ones
            // Everything keeps to its margins, and the header and footer are in theirs
            foreach (var (word, box) in drawn.Where(d => d.Text.Trim().Length > 0))
            {
                Assert.InRange(box.Left, 144 * 96 / 72.0 - 1, own.Sheet.Width);
                Assert.InRange(box.Right, 0, own.Sheet.Width - 108 * 96 / 72.0 + 12); // the space at the end of a line hangs over
            }
            Assert.True(drawn.Where(d => d.Text.Contains("Head")).All(d => d.Box.Bottom < 100 * 96 / 72.0));
            Assert.True(drawn.Where(d => d.Text.Contains("Page ")).All(d => d.Box.Top > own.Sheet.Height - 90 * 96 / 72.0));
        }
        Assert.Equal(new Size(794, 1123), (own with { Paper = "A4" }).Sheet);
        Assert.Equal(new Size(816, 1056), (own with { Paper = "Letter" }).Sheet);
    });

    [Fact]
    public void A_page_setup_is_kept_with_the_note()
    {
        var doc = Long(2);
        Assert.DoesNotContain("<page", DocXml.Write(doc));
        Assert.Null(DocXml.Read(DocXml.Write(doc)).Page);
        doc.Page = new PageSetup { Left = 40.5, Top = 72, Right = 0, Bottom = 288, Header = "a <b> & \"c\" {page}", HeaderAlign = ParaAlign.Center, Footer = "f", FooterAlign = ParaAlign.Right, Paper = "Legal" };
        Assert.Equal(doc.Page, DocXml.Read(DocXml.Write(doc)).Page);
        doc.Page = PageSetup.Original;
        Assert.Equal(PageSetup.Original, DocXml.Read(DocXml.Write(doc)).Page);
        // Whatever is in a file, the pages are ones that can be printed
        var odd = DocXml.Read("<note v=\"1\"><page l=\"-5\" t=\"9999\" r=\"x\" s=\"Napkin\" ha=\"Up\"/><p><r>a</r></p></note>").Page!;
        Assert.Equal((0, 288, "", ParaAlign.Left), (odd.Left, odd.Top, odd.Paper, odd.HeaderAlign));
        Assert.Equal("a", PlainText.Write(DocXml.Read("<note v=\"1\"><page l=\"-5\"/><p><r>a</r></p></note>")));
        var huge = new PageSetup { Left = 288, Right = 288, Top = 288, Bottom = 288 };
        var around = huge.Around(huge.Sheet, true, true);
        Assert.True(huge.Sheet.Width - around.Left - around.Right >= 100);
        Assert.True(huge.Sheet.Height - around.Top - around.Bottom >= 100);
    }

    [Fact]
    public void Page_breaks_show_where_the_printed_pages_end() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Show(app.Work.NewNote(Long(), "My title")); Ui.Pump();
        var (page, e) = (app.Window.Page!, app.Window.Page!.Editor);
        double wide = e.Document.PageWidth;
        Assert.Empty(e.PageStarts);
        app.Window.Do("pages");
        void Counted() { for (int i = 0; i < 60 && e.PageStarts.Count == 0; i++) Ui.Wait(100); Ui.Wait(700); Ui.Pump(); }
        Counted();
        Assert.True(app.Work.Settings.ShowPages); Assert.True(((MenuItem)app.Window.FindName("PagesItem")).IsChecked);
        Assert.Equal(e.Page.Sheet.Width, e.Document.PageWidth);

        void Same(PageSetup setup)
        {
            var printed = new NotePages(e.Read(), "My title", e.Look, app.Store, setup, setup.Sheet, new PrintSetup());
            // They are counted in the background after a pause, which takes longer when the PC is busy
            for (int i = 0; i < 80 && e.PageStarts.Count != printed.PageCount - 1; i++) Ui.Wait(100);
            Ui.Wait(200); Ui.Pump();
            Assert.Equal(printed.PageCount - 1, e.PageStarts.Count);
            for (int i = 0; i < e.PageStarts.Count; i++)
            {
                // The page starts with the words after the line
                var words = new TextRange(e.PageStarts[i], e.PageStarts[i].Paragraph!.ContentEnd).Text.Trim();
                words = words[..Math.Min(12, words.Length)].Trim();
                var on = string.Concat(Drawn(printed, i + 1).Where(d => d.Text.Trim().Length > 0 && d.Text != "•").Select(d => d.Text).Where(t => t != "My title").Take(6));
                Assert.StartsWith(words, on.Trim());
                // In the editor the row starts there as well, for its text is as wide as on paper
                var row = e.PageStarts[i].GetLineStartPosition(0)!;
                Assert.Equal(0, row.GetCharacterRect(LogicalDirection.Forward).Top - e.PageStarts[i].GetCharacterRect(LogicalDirection.Forward).Top, 1.0);
                Assert.InRange(Math.Abs(row.GetOffsetToPosition(e.PageStarts[i])), 0, 3);
            }
        }
        Same(PageSetup.Original);
        int before = e.PageStarts.Count;
        Assert.Contains($"{before + 1} pages", ((TextBlock)app.Window.FindName("CountText")).Text);
        e.ScrollToVerticalOffset(700); Ui.Pump(); Ui.Wait(100);
        Assert.Contains(e.Sheets!.Shown, s => s.Page == 2 && s.Y > 0 && s.Y < e.ActualHeight);

        // Wider margins at once give more pages, and are saved with the note
        page.SetPage(new PageSetup { Left = 144, Right = 144, Top = 108, Bottom = 108, Header = "Hello" });
        Counted(); Ui.Wait(600);
        Same(page.Editor.Page);
        Assert.True(e.PageStarts.Count > before);
        app.Store.Flush();
        Assert.Contains("h=\"Hello\"", app.Store.LoadDoc(page.Note.Id));
        // Writing moves the breaks
        int now = e.PageStarts.Count;
        e.CaretPosition = e.Document.ContentStart; e.InsertText(string.Concat(Enumerable.Repeat("more\n", 60)));
        for (int i = 0; i < 60 && e.PageStarts.Count <= now; i++) Ui.Wait(150); // counted when the PC has time for it
        Ui.Wait(600);
        Assert.True(e.PageStarts.Count > now); Same(page.Editor.Page);
        app.Window.Do("pages"); Ui.Pump();
        Assert.False(e.Paged); Assert.NotEqual(e.Page.Sheet.Width, e.Document.PageWidth); Assert.Equal(double.IsNaN(wide), double.IsNaN(e.Document.PageWidth));
        Assert.DoesNotContain("pages", ((TextBlock)app.Window.FindName("CountText")).Text);
    });

    private static IEnumerable<T> All<T>(DependencyObject from) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>())
        {
            if (child is T t) yield return t;
            foreach (var inner in All<T>(child)) yield return inner;
        }
    }

    [Fact]
    public void The_page_setup_window_takes_margins_lines_and_paper() => Ui.Run(() =>
    {
        var usual = PageSetup.Original;
        var w = new PageWindow(Long(20), "My title", NoteLook.Default, new FakeImages(), usual, usual, false);
        Assert.Equal(usual, w.Picked);
        var boxes = All<TextBox>(w).ToDictionary(System.Windows.Automation.AutomationProperties.GetName);
        var picks = All<ComboBox>(w).ToDictionary(System.Windows.Automation.AutomationProperties.GetName);
        picks["All sides"].SelectedIndex = 2;
        Assert.Equal((72, 72, 72, 72), (w.Picked.Left, w.Picked.Top, w.Picked.Right, w.Picked.Bottom));
        boxes[$"Left ({NoteFormat.Unit})"].Text = 2.ToString();
        Assert.Equal(NoteFormat.ToPoints(2), w.Picked.Left, 0.01); Assert.Equal(72, w.Picked.Right);
        Assert.Equal("My own", picks["All sides"].SelectedItem);
        boxes["Header"].Text = "H"; boxes["Footer"].Text = "{page}";
        picks["Side of the header"].SelectedIndex = 2; picks["Paper"].SelectedItem = "Legal";
        Assert.Equal(("H", ParaAlign.Right, "{page}", ParaAlign.Center, "Legal"), (w.Picked.Header, w.Picked.HeaderAlign, w.Picked.Footer, w.Picked.FooterAlign, w.Picked.PaperName));
        double left = w.Picked.Left;
        boxes[$"Left ({NoteFormat.Unit})"].Text = "abc";
        Assert.Equal(left, w.Picked.Left);
        Assert.Contains(All<TextBlock>(w), t => t.Text.StartsWith("A margin is") && t.Visibility == Visibility.Visible);
        All<Button>(w).First(b => b.Content as string == "Use the default pages").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(usual, w.Picked);
        w.Close();
    });
}
