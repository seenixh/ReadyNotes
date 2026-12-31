using ReadyNotes.Documents;
using ReadyNotes.Services;

namespace ReadyNotes.Tests;

public class FakeImages : INoteImages
{
    public Dictionary<string, byte[]> All { get; } = [];
    public byte[]? Get(string id) => All.GetValueOrDefault(id);
    public string Add(byte[] data) { var id = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(data))[..32]; All[id] = data; return id; }
    public static readonly byte[] Dot = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
}

public class DocumentTests
{
    public const string Sample = """
        # Plan

        First **bold**, *slanted*, ~~gone~~ and `code_here`.  
        Second line with a [link](https://example.com/a_b).

        New paragraph with snake_case and 2 * 3 * 4.

        ## Steps

        1. One
        2. Two
           - inner a
           - inner b
        3. Three

        - [ ] open
        - [x] done

        > said once
        > said twice

        ```
        def f(x):
            return x  # not a heading

        print(f(1))
        ```

        | Name | Size |
        | --- | --- |
        | a | 1 |
        | b\|c | 2 |

        ---

        End
        """;

    private static string Unix(string s) => s.Replace("\r\n", "\n");

    [Fact]
    public void Markdown_comes_back_as_it_was()
    {
        var doc = MarkdownParser.Parse(Sample);
        var again = MarkdownWriter.Write(doc);
        Assert.Equal(Normal(Sample), Normal(again));
    }

    // Two ways to write the same: spaces that mean a line break, bold heads of tables
    private static string Normal(string s) => Unix(s).Replace("  \n", "\n").Replace("| **Name** | **Size** |", "| Name | Size |").Trim();

    [Fact]
    public void Xml_keeps_everything()
    {
        var doc = MarkdownParser.Parse(Sample);
        ((Para)doc.Blocks[0]).Align = ParaAlign.Center;
        ((Para)doc.Blocks[1]).Add(" odd \u0001\ud800 & <b> ", new TextFormat { Font = "Georgia", Size = 13.5, Color = "#112233", Highlight = "#66FFD600", Script = 1, Underline = true });
        var xml = DocXml.Write(doc);
        Assert.Equal(xml, DocXml.Write(DocXml.Read(xml)));
        Assert.Contains("odd  &amp; &lt;b&gt; ", xml);
    }

    [Fact]
    public void Editor_document_keeps_everything() => Ui.Run(() =>
    {
        var images = new FakeImages();
        var doc = MarkdownParser.Parse(Sample);
        var p = new Para { Align = ParaAlign.Right, Indent = 30 };
        p.Add("Styled", new TextFormat { Bold = true, Italic = true, Underline = true, Strike = true, Font = "Georgia", Size = 20, Color = "#E5484D", Highlight = "#66FFD600" });
        p.Add("up", new TextFormat { Script = 1 });
        p.Add("down", new TextFormat { Script = -1, Size = 20 });
        p.Inlines.Add(new ImageInline { Id = images.Add(FakeImages.Dot), Width = 40 });
        p.Inlines.Add(new BreakInline());
        p.Add("tab\there", default);
        doc.Blocks.Add(p);
        foreach (var look in new[] { NoteLook.Default, new NoteLook("Georgia", 14) })
        {
            var flow = new DocBuilder(images, look).Build(doc);
            Assert.Equal(DocXml.Write(doc), DocXml.Write(DocReader.Read(flow, look)).Replace(look.Font == "Georgia" ? "i=\"1\" u=\"1\" s=\"1\" z" : "\0", "i=\"1\" u=\"1\" s=\"1\" f=\"Georgia\" z"));
        }
    });

    [Fact]
    public void Text_copied_in_claude_keeps_its_form()
    {
        const string html = """
            Version:0.9
            StartHTML:0000000105
            <html><body>
            <!--StartFragment--><h2 class="text-text-100 mt-3" style="color: rgb(20, 20, 19); font-size: 18px;">Setup</h2><p class="whitespace-pre-wrap break-words" style="white-space: pre-wrap; color: rgb(20, 20, 19); background-color: rgb(250, 249, 245);">Run <code class="bg-text-200">npm install</code> and then <strong>restart</strong>.</p>
            <p>Next:</p>
            <ol class="list-decimal"><li class="whitespace-normal"><p>Open the app</p></li><li>Pick:<ul><li>this</li><li>that</li></ul></li></ol><pre class="code-block__code" style="background: rgb(40,44,52);"><code class="language-js"><span style="color: rgb(198, 120, 221);">const</span><span> a = 1;
            </span>
            <span>if (a &lt; 2) {}</span></code></pre><table><thead><tr><th>A</th><th>B</th></tr></thead><tbody><tr><td>1</td><td>2</td></tr></tbody></table><!--EndFragment--></body></html>
            """;
        var doc = HtmlParser.Parse(html);
        Assert.Equal("""
            ## Setup

            Run `npm install` and then **restart**.

            Next:

            1. Open the app
            2. Pick:
               - this
               - that

            ```
            const a = 1;

            if (a < 2) {}
            ```

            | **A** | **B** |
            | --- | --- |
            | 1 | 2 |
            """.Replace("\r\n", "\n"), MarkdownWriter.Write(doc));
        Assert.DoesNotContain("c=\"", DocXml.Write(doc)); // the page's own near-black isn't taken over
    }

    [Fact]
    public void Html_never_loads_anything_and_survives_nonsense()
    {
        var images = new FakeImages();
        var doc = HtmlParser.Parse("<p>a<img src='https://example.com/x.png'><script>alert(1)</script><a href='javascript:alert(1)'>b</a><p>c</b></i></div><ul><li>x<li>y</ul>< 3 <!-- open", images);
        Assert.Empty(images.All);
        Assert.Equal("ab\n\nc\n• x\n• y\n< 3", PlainText.Write(doc).Replace("\n\n<", "\n<"));
        foreach (var bad in new[] { "", "<", "</", "<a", "<a href", "<a href=", "<a href='", "<!", "<!--", "&#xFFFFFFF;", "<table><tr>", "<li><li><li>", new string('<', 5000), string.Concat(Enumerable.Repeat("<div>", 5000)) + "x" }) HtmlParser.Parse(bad);
    }

    [Fact]
    public void Html_picture_in_the_text_comes_along()
    {
        var images = new FakeImages();
        var doc = HtmlParser.Parse($"<p>see <img width=20 src=\"data:image/png;base64,{Convert.ToBase64String(FakeImages.Dot)}\"></p>", images);
        Assert.Equal(20, Assert.Single(doc.Images()).Width);
        Assert.Single(images.All);
    }

    [Fact]
    public void Html_goes_out_and_comes_back()
    {
        var doc = MarkdownParser.Parse(Sample);
        var clip = HtmlWriter.ForClipboard(HtmlWriter.Fragment(doc, new FakeImages()));
        var bytes = System.Text.Encoding.UTF8.GetBytes(clip);
        int At(string name) => int.Parse(System.Text.RegularExpressions.Regex.Match(clip, name + @":(\d+)").Groups[1].Value);
        Assert.StartsWith("<h1>Plan", System.Text.Encoding.UTF8.GetString(bytes[At("StartFragment")..At("EndFragment")]));
        Assert.EndsWith("</html>", System.Text.Encoding.UTF8.GetString(bytes[At("StartHTML")..At("EndHTML")]));
        Assert.Equal(MarkdownWriter.Write(doc).Replace("  \n", "\n"), MarkdownWriter.Write(HtmlParser.Parse(clip)).Replace("  \n", "\n"));
    }

    [Theory]
    [InlineData("a **b *c* d** e", "a [b]b [bi]c[b] d e")]
    [InlineData("*a **b***", "[i]a [bi]b")]
    [InlineData("***x***", "[bi]x")]
    [InlineData("2 * 3 * 4 and a_b_c and **", "2 * 3 * 4 and a_b_c and **")]
    [InlineData("`**not**` \\*no\\*", "[c]**not** *no*")]
    public void Markdown_emphasis(string text, string expected)
    {
        var p = (Para)MarkdownParser.Parse(text).Blocks[0];
        var got = string.Concat(p.Inlines.Cast<TextInline>().Select(t => (t.Format switch { { IsCode: true } => "[c]", { Bold: true, Italic: true } => "[bi]", { Bold: true } => "[b]", { Italic: true } => "[i]", _ => "" }) + t.Text));
        Assert.Equal(expected.Replace("[b] d e", "[b] d e"), got);
    }

    [Fact]
    public void Plain_text_and_titles()
    {
        Assert.Equal("Plan", PlainText.TitleOf(PlainText.Write(MarkdownParser.Parse(Sample))));
        Assert.Equal("", PlainText.TitleOf(" \n\t\n"));
        Assert.Equal("milk", PlainText.TitleOf("\n☐ milk\nmore"));
        Assert.True(PlainText.TitleOf(new string('x', 500)).Length <= 61);
        Assert.Equal(["iv", "aa"], [PlainText.Number(ListMarker.LowerRoman, 4), PlainText.Number(ListMarker.LowerLatin, 27)]);
        var text = "a\tb\n\n  c \n";
        Assert.Equal(text, PlainText.Write(NoteDoc.FromText(text)));
    }

    [Fact]
    public void Rtf_goes_out_and_comes_back() => Ui.Run(() =>
    {
        var images = new FakeImages();
        var doc = MarkdownParser.Parse("# Head\n\nSome **bold** text\n\n- one\n- two");
        ((Para)doc.Blocks[1]).Inlines.Add(new ImageInline { Id = images.Add(FakeImages.Dot), Width = 30 });
        var rtf = Exporter.Rtf(doc, NoteLook.Default, images);
        Assert.StartsWith("{\\rtf1", System.Text.Encoding.ASCII.GetString(rtf, 0, 10));
        var back = Exporter.FromRtf(rtf, NoteLook.Default, new FakeImages());
        var text = PlainText.Write(back);
        Assert.Contains("Head", text);
        Assert.Contains("• two", text);
        Assert.Contains(NoteDoc.Paras(back.Blocks).SelectMany(p => p.Inlines).OfType<TextInline>(), t => t.Text.Contains("bold") && t.Format.Bold);
        Assert.Contains(NoteDoc.Paras(back.Blocks).SelectMany(p => p.Inlines).OfType<TextInline>(), t => t.Text.Contains("Head") && t.Format.Size > 15);
    });

    [Fact]
    public void Files_go_out_and_come_back() => Ui.Run(() =>
    {
        using var temp = new TempFolder();
        var images = new FakeImages();
        var doc = MarkdownParser.Parse(Sample);
        foreach (var (ext, _) in Exporter.Formats.Where(f => f.Extension is not (".docx" or ".pdf"))) // those two only go out
        {
            Exporter.Save(doc, "Plan <1>", temp["note" + ext], NoteLook.Default, images);
            Assert.Contains("snake_case", PlainText.Write(Exporter.Open(temp["note" + ext], NoteLook.Default, images)));
        }
        Assert.Contains("<title>Plan &lt;1&gt;</title>", File.ReadAllText(temp["note.html"]));

        // A batch file comes in and goes out byte for byte, without a mark that would break it
        var batch = "@echo off\r\nrem -- \"x\"\r\n\r\nfor %%i in (*.txt) do (\r\n\techo %%i\r\n)\r\n"u8.ToArray();
        File.WriteAllBytes(temp["setup.bat"], batch);
        var note = Exporter.Open(temp["setup.bat"], NoteLook.Default, images);
        Exporter.Save(note, "setup.bat", temp["again.bat"], NoteLook.Default, images);
        Assert.Equal(batch, File.ReadAllBytes(temp["again.bat"]));
        Assert.Equal("setup.bat", Exporter.TitleOf(temp["setup.bat"]));
        Assert.Equal(7, Exporter.FilterFor("setup.bat"));
        Assert.Equal(1, Exporter.FilterFor("My list v1.2"));

        File.WriteAllBytes(temp["old.txt"], [0x63, 0x61, 0x66, 0xE9]);
        Assert.Equal("café", PlainText.Write(Exporter.Open(temp["old.txt"], NoteLook.Default, images)));
        File.WriteAllBytes(temp["old.bat"], [0x63, 0x61, 0x66, 0x82]);
        Assert.Equal("café", PlainText.Write(Exporter.Open(temp["old.bat"], NoteLook.Default, images)));
        File.WriteAllBytes(temp["program.exe"], [0x4D, 0x5A, 0, 0, 1, 2]);
        Assert.Throws<InvalidDataException>(() => Exporter.Open(temp["program.exe"], NoteLook.Default, images));
    });

    [Fact]
    public void File_names_are_safe()
    {
        Assert.Equal("a-b-c", Exporter.FileName("a/b:c"));
        Assert.Equal("Note", Exporter.FileName(" .. "));
        Assert.Equal("_con", Exporter.FileName("con"));
        Assert.Equal("setup.bat", Exporter.FileName("setup.bat"));
        Assert.True(Exporter.FileName(new string('é', 300)).Length <= 80);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(["a", "A (2)", "a (3)"], new[] { "a", "A", "a" }.Select(n => Exporter.Unique(n, used.Add)));
    }
}
