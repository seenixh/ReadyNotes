using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using ReadyNotes.Documents;
using ReadyNotes.Services;

namespace ReadyNotes.Tests;

/// <summary>Notes saved as Word documents and PDF files.</summary>
public class WordAndPdfTests
{
    private static byte[] Picture(int width, int height, bool photo, bool seeThrough = false)
    {
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++) (pixels[(y * width + x) * 4], pixels[(y * width + x) * 4 + 1], pixels[(y * width + x) * 4 + 2], pixels[(y * width + x) * 4 + 3]) = ((byte)(x * 255 / width), (byte)(y * 255 / height), 90, (byte)(seeThrough ? x * 255 / width : 255));
        BitmapEncoder to = photo ? new JpegBitmapEncoder() : new PngBitmapEncoder();
        to.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4)));
        using var file = new MemoryStream();
        to.Save(file);
        return file.ToArray();
    }

    /// <summary>A note with one of everything.</summary>
    internal static NoteDoc Everything(INoteImages images)
    {
        var (photo, drawing) = (images.Add(Picture(300, 120, true)), images.Add(Picture(80, 60, false, true)));
        var doc = MarkdownParser.Parse("""
            # Trip to the lake

            Some **bold**, *italic*, ~~struck~~ and `code` words, and a [web page](https://example.com/a?b=c&d=(e)) to look at.

            ## What to take

            - a tent
            - food
              - bread & "cheese" <fresh>
              - äöü ß € 中 fi ffi
            - a map

            3. third
            4. fourth
               1. below
            5. fifth

            ### Smaller

            > A quote that says
            > two lines

            ```
            if (a < b) {
                run();   // tabs	and spaces
            }
            ```

            ---

            - [ ] open
            - [x] done
            """);
        var p = new Para { Align = ParaAlign.Center };
        p.Add("red ", new TextFormat { Color = "#C01010", Size = 18 }); p.Add("marked", new TextFormat { Highlight = "#80FFD600", Underline = true }); p.Add(" E=mc", new TextFormat { Font = "Georgia" }); p.Add("2", new TextFormat { Script = 1 });
        p.Inlines.Add(new BreakInline()); p.Add("after\ta tab", default); p.Add(" to a note", default, NoteLink.To("abc"));
        doc.Blocks.Add(p);
        var pictures = new Para(); pictures.Inlines.Add(new ImageInline { Id = photo }); pictures.Inlines.Add(new ImageInline { Id = drawing, Width = 40 }); pictures.Inlines.Add(new ImageInline { Id = "gone" });
        doc.Blocks.Add(pictures);
        TableCellBlock Cell(string text, int across = 1, int down = 1, string? fill = null) => new() { ColumnSpan = across, RowSpan = down, Fill = fill, Blocks = { Para.Of(text) } };
        doc.Blocks.Add(new TableBlock { Widths = [1, 2, 1], Look = new TableLook(3, "#2060A0"), Rows = { new() { Cell("wide", 2, 1, "#4000A000"), Cell("tall", 1, 3) }, new() { Cell("a"), Cell("b") }, new() { Cell("c"), Cell("d") } } });
        doc.Blocks.Add(new TableBlock { Look = new TableLook(1, null, TableLines.Rows), Rows = { new() { Cell("no lines"), Cell("between") }, new() { Cell("x"), Cell("y") } } });
        for (int i = 1; i <= 40; i++) doc.Blocks.Add(Para.Of($"Line {i} of a longer text that goes on to the next page of paper, so that there are at least two of them."));
        doc.Stickies.Add(new Sticky { Text = "on a post-it" });
        return doc;
    }

    private static readonly PageSetup Page = new() { Header = "{title}", Footer = "{page} of {pages}", FooterAlign = ParaAlign.Right, Paper = "A4", Left = 72 };

    [Fact]
    public void A_word_document_has_real_headings_lists_and_tables() => Ui.Run(() =>
    {
        using var temp = new TempFolder();
        var images = new FakeImages();
        Exporter.Save(Everything(images), "Lake & <hills>", temp["a.docx"], NoteLook.Default with { Font = "Calibri" }, images, Page);
        using var zip = ZipFile.OpenRead(temp["a.docx"]);
        XDocument Part(string name) { using var s = zip.GetEntry(name)!.Open(); return XDocument.Load(s); }
        XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main", r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        foreach (var e in zip.Entries.Where(e => e.Name.EndsWith(".xml") || e.Name.EndsWith(".rels"))) Part(e.FullName);
        var body = Part("word/document.xml").Root!.Element(w + "body")!;
        string Said(XElement e) => string.Concat(e.Descendants().Select(x => x.Name == w + "t" ? x.Value : x.Name == w + "tab" ? "\t" : x.Name == w + "br" ? "\n" : ""));
        string? Style(XElement p) => p.Element(w + "pPr")?.Element(w + "pStyle")?.Attribute(w + "val")?.Value;
        var paragraphs = body.Elements(w + "p").ToList();
        Assert.Equal(("Trip to the lake", "Heading1"), (Said(paragraphs[0]), Style(paragraphs[0])));
        Assert.Contains(paragraphs, p => Said(p) == "What to take" && Style(p) == "Heading2");
        Assert.Contains(paragraphs, p => Said(p).Contains("run();   // tabs\tand spaces") && Style(p) == "Code");
        Assert.Contains(paragraphs, p => Said(p) == "on a post-it" && Style(p) == "Quote");
        // Bold, links that work, links to notes as plain words
        Assert.Equal("bold", Said(body.Descendants(w + "r").First(x => x.Element(w + "rPr")?.Element(w + "b") != null)));
        var link = Assert.Single(body.Descendants(w + "hyperlink"));
        Assert.Equal("web page", Said(link));
        var relations = Part("word/_rels/document.xml.rels").Root!.Elements().ToDictionary(x => x.Attribute("Id")!.Value);
        Assert.Equal("https://example.com/a?b=c&d=(e)", relations[link.Attribute(r + "id")!.Value].Attribute("Target")!.Value);
        // Lists: one of its own for each, on the level it is on
        (int Level, int List)? Number(string text) => paragraphs.First(p => Said(p) == text).Element(w + "pPr")!.Element(w + "numPr") is { } n ? ((int)n.Element(w + "ilvl")!.Attribute(w + "val")!, (int)n.Element(w + "numId")!.Attribute(w + "val")!) : null;
        Assert.Equal(Number("a tent"), Number("a map")); Assert.Equal(1, Number("bread & \"cheese\" <fresh>")!.Value.Level);
        Assert.Equal((0, 1), (Number("third")!.Value.Level, Number("below")!.Value.Level)); Assert.Equal(Number("third"), Number("fifth")); Assert.NotEqual(Number("a tent"), Number("third"));
        var numbering = Part("word/numbering.xml").Root!;
        var third = numbering.Elements(w + "num").Single(n => (int)n.Attribute(w + "numId")! == Number("third")!.Value.List);
        Assert.Equal(3, (int)third.Descendants(w + "startOverride").Single().Attribute(w + "val")!);
        // Tables: a cell over two columns, one over three rows
        var tables = body.Elements(w + "tbl").ToList();
        Assert.Equal(2, tables.Count); Assert.Equal(w + "p", tables[0].ElementsAfterSelf().First().Name);
        Assert.Equal([2, 3, 3], tables[0].Elements(w + "tr").Select(x => x.Elements(w + "tc").Count()));
        Assert.Equal("2", tables[0].Descendants(w + "gridSpan").Single().Attribute(w + "val")!.Value);
        Assert.Equal(["restart", null, null], tables[0].Descendants(w + "vMerge").Select(x => x.Attribute(w + "val")?.Value));
        Assert.All(tables.SelectMany(t => t.Descendants(w + "tc")), c => Assert.Equal(w + "p", c.Elements().Last().Name));
        // Pictures, and a word for the one that is missing
        Assert.Equal(["image1.jpeg", "image2.png"], zip.Entries.Where(e => e.FullName.StartsWith("word/media/")).Select(e => e.Name));
        Assert.Equal(2, body.Descendants(w + "drawing").Count()); Assert.Contains("[picture missing]", Said(body));
        // Paper, header and footer
        Assert.Equal((11906, 16838), ((int)body.Descendants(w + "pgSz").Single().Attribute(w + "w")!, (int)body.Descendants(w + "pgSz").Single().Attribute(w + "h")!));
        Assert.Equal(1440, (int)body.Descendants(w + "pgMar").Single().Attribute(w + "left")!);
        Assert.Equal("Lake & <hills>", Said(Part("word/header1.xml").Root!));
        Assert.Equal([" PAGE ", " NUMPAGES "], Part("word/footer1.xml").Descendants(w + "fldSimple").Select(f => f.Attribute(w + "instr")!.Value));
        // Nothing about who made it
        Assert.DoesNotContain(Environment.UserName, string.Concat(zip.Entries.Where(e => e.Name.EndsWith(".xml")).Select(e => Part(e.FullName).ToString())), StringComparison.OrdinalIgnoreCase);
    });

    [Fact]
    public void A_note_with_nothing_or_little_is_a_whole_file_too() => Ui.Run(() =>
    {
        var images = new FakeImages();
        var odd = new NoteDoc([new ListBlock { Items = { new(), new() { new ListBlock { Marker = ListMarker.None, Items = { new() { Para.Of("deep") } } } }, new() { new TableBlock { Rows = { new() { new TableCellBlock() } } } } } }, new TableBlock()]);
        foreach (var doc in new[] { new NoteDoc(), NoteDoc.FromText(""), NoteDoc.FromText("one\u0001\uFFFF"), odd })
        {
            using (var zip = new ZipArchive(new MemoryStream(WordWriter.Write(doc, "", NoteLook.Default, images, PageSetup.Original)))) { using var s = zip.GetEntry("word/document.xml")!.Open(); XDocument.Load(s); }
            Assert.Equal(1, new Pdf(PdfWriter.Write(doc, "", NoteLook.Default, images, PageSetup.Original)).Pages);
        }
    });

    /// <summary>Reads as much of a PDF as the tests need.</summary>
    private sealed class Pdf
    {
        public readonly Dictionary<int, (string About, byte[] Data)> Objects = [];
        public int Pages => Objects.Values.Count(o => o.About.StartsWith("<</Type/Page/"));

        public Pdf(byte[] file)
        {
            var text = Encoding.Latin1.GetString(file);
            Assert.StartsWith("%PDF-1.7", text); Assert.EndsWith("%%EOF\n", text);
            int table = int.Parse(Regex.Match(text, @"startxref\n(\d+)").Groups[1].Value);
            Assert.StartsWith("xref", text[table..]);
            int count = int.Parse(Regex.Match(text[table..], @"xref\n0 (\d+)").Groups[1].Value);
            var places = Regex.Matches(text[table..], @"(\d{10}) 00000 n ").Select(m => int.Parse(m.Groups[1].Value)).ToList();
            Assert.Equal(count - 1, places.Count);
            for (int i = 0; i < places.Count; i++)
            {
                Assert.StartsWith($"{i + 1} 0 obj\n", text[places[i]..Math.Min(text.Length, places[i] + 20)]);
                int from = text.IndexOf('\n', places[i]) + 1;
                var length = Regex.Match(text[from..text.IndexOf('\n', from)], @"/Length (\d+)>>$");
                if (!length.Success) { Objects[i + 1] = (text[from..text.IndexOf("\nendobj", from)], []); continue; }
                var about = text[from..text.IndexOf('\n', from)];
                var data = file.AsSpan(text.IndexOf("stream\n", from) + 7, int.Parse(length.Groups[1].Value)).ToArray();
                Assert.Equal("\nendstream", text.Substring(text.IndexOf("stream\n", from) + 7 + data.Length, 10));
                if (about.Contains("FlateDecode")) { using var z = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress); using var all = new MemoryStream(); z.CopyTo(all); data = all.ToArray(); }
                Objects[i + 1] = (about, data);
            }
        }

        private (string About, byte[] Data) At(string about, string name) => Objects[int.Parse(Regex.Match(about, name + @"\[?\s?(\d+) 0 R").Groups[1].Value)];

        /// <summary>The words of a page, as a reader finds them.</summary>
        public string Text(int page)
        {
            var about = Objects.Values.Where(o => o.About.StartsWith("<</Type/Page/")).ElementAt(page).About;
            var fonts = Regex.Matches(At(about, "/Resources").About, @"/(F\d+) (\d+) 0 R").ToDictionary(m => m.Groups[1].Value, m => Regex.Matches(Encoding.ASCII.GetString(At(Objects[int.Parse(m.Groups[2].Value)].About, "/ToUnicode").Data), @"<(\w{4})> <(\w+)>").ToDictionary(x => x.Groups[1].Value, x => Encoding.BigEndianUnicode.GetString(Convert.FromHexString(x.Groups[2].Value))));
            var said = new StringBuilder();
            foreach (Match run in Regex.Matches(Encoding.Latin1.GetString(At(about, "/Contents").Data), @"BT /(F\d+) (.*?)ET", RegexOptions.Singleline))
            {
                foreach (Match part in Regex.Matches(run.Groups[2].Value, "<([0-9A-F]*)>"))
                    foreach (var glyph in part.Groups[1].Value.Chunk(4)) said.Append(fonts[run.Groups[1].Value].GetValueOrDefault(new string(glyph), ""));
                said.Append('|');
            }
            return said.ToString();
        }
    }

    [Fact]
    public void A_pdf_has_its_text_fonts_links_and_pictures() => Ui.Run(() =>
    {
        using var temp = new TempFolder();
        var images = new FakeImages();
        Exporter.Save(Everything(images), "Lake (1)", temp["a.pdf"], NoteLook.Default, images, Page);
        var pdf = new Pdf(File.ReadAllBytes(temp["a.pdf"]));
        Assert.True(pdf.Pages >= 2);
        var all = string.Concat(Enumerable.Range(0, pdf.Pages).Select(pdf.Text)).Replace("|", "");
        foreach (var words in new[] { "Trip to the lake", "bread & \"cheese\" <fresh>", "äöü ß €", "ffi", "if (a < b) {", "A quote that says", "E=mc", "wide", "between", "Line 40 of a longer", "on a post-it", "[picture missing]" }) Assert.Contains(words, all);
        Assert.Contains("Lake (1)", pdf.Text(0)); Assert.Contains($"1 of {pdf.Pages}", pdf.Text(0)); Assert.Contains($"{pdf.Pages} of {pdf.Pages}", pdf.Text(pdf.Pages - 1));
        // Every font is in it, and small
        var fonts = pdf.Objects.Values.Where(o => o.About.StartsWith("<</Length1")).ToList();
        Assert.True(fonts.Count >= 4); Assert.True(new FileInfo(temp["a.pdf"]).Length < 1_500_000, $"{new FileInfo(temp["a.pdf"]).Length} bytes");
        Assert.Equal(["<</Type/Annot"], pdf.Objects.Values.Where(o => o.About.StartsWith("<</Type/Annot")).Select(o => o.About[..13]).Distinct());
        Assert.Contains(pdf.Objects.Values, o => o.About.Contains(@"/URI(https://example.com/a?b=c&d=\(e\))"));
        // The photo as it was, the drawing with what shows through it
        var kept = pdf.Objects.Values.Where(o => o.About.Contains("/Subtype/Image")).ToList();
        Assert.Contains(kept, o => o.About.Contains("DCTDecode") && o.About.Contains("/Width 300/Height 120")); Assert.Contains(kept, o => o.About.Contains("/SMask"));
        Assert.Contains("/MediaBox[0 0 595.5 842.25]", pdf.Objects.Values.First(o => o.About.StartsWith("<</Type/Page/")).About);
        // One page has no number, unless its footer says so
        Assert.Equal("short|", new Pdf(PdfWriter.Write(NoteDoc.FromText("short"), "t", NoteLook.Default, images, PageSetup.Original)).Text(0));
        Assert.Contains("1 / 2", new Pdf(PdfWriter.Write(NoteDoc.FromText(string.Join('\n', Enumerable.Range(1, 60))), "t", NoteLook.Default, images, PageSetup.Original)).Text(0));
    });
}
