using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Documents;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Editing;
using ReadyNotes.Services;
using ReadyNotes.Views;

namespace ReadyNotes.Tests;

/// <summary>Undo and redo with the mouse, and the format all notes have.</summary>
public class FormatTests
{
    private static T Named<T>(TestApp app, string name) => (T)app.Window.FindName(name);
    private static void Press(Button b) { ((IInvokeProvider)new ButtonAutomationPeer(b).GetPattern(PatternInterface.Invoke)).Invoke(); Ui.Pump(); }

    [Fact]
    public void The_undo_and_redo_buttons_work() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("new"); Ui.Pump(); Ui.Wait(50);
        var (undo, redo) = (Named<Button>(app, "UndoButton"), Named<Button>(app, "RedoButton"));
        var e = app.Window.Page!.Editor;
        Assert.False(undo.IsEnabled); Assert.False(redo.IsEnabled); // nothing to undo yet
        void Look(bool canUndo, bool canRedo) { Ui.Pump(); Ui.Wait(50); Assert.Equal((canUndo, canRedo), (undo.IsEnabled, redo.IsEnabled)); }
        e.InsertText("hello"); Look(true, false);
        Press(undo); Assert.Equal("", PlainText.Write(e.Read()).Trim()); Look(false, true);
        Press(redo); Assert.Equal("hello", PlainText.Write(e.Read()).Trim()); Look(true, false);
        // Formatting as well
        e.SelectAll(); app.Window.Do("bold"); Look(true, false);
        Press(undo); Assert.DoesNotContain("b=\"1\"", DocXml.Write(e.Read())); Look(true, true);
        // Another note has its own
        app.Window.Do("new"); Look(false, false);
        Assert.Same(app.Window.Page!.Editor, undo.CommandTarget);
        app.Window.Show(app.Work.Tabs.First(t => t.Text == "hello")); Look(true, true);
        // Also while the keyboard is in the search box
        app.Window.Do("search"); Look(true, true);
        Press(redo); Assert.Contains("b=\"1\"", DocXml.Write(e.Read()));
        foreach (var n in app.Work.Tabs.ToList()) app.Window.CloseTab(n);
        Look(false, false); Assert.Null(undo.CommandTarget);
    });

    private static NoteDoc Doc(params (string Text, TextFormat Format)[] runs)
    {
        var p = new Para();
        foreach (var (text, format) in runs) p.Add(text, format);
        return new NoteDoc([p]);
    }

    [Fact]
    public void Most_of_the_text_says_what_a_note_looks_like()
    {
        var look = NoteLook.Default;
        Assert.Equal(look, MainText.LookOf(NoteDoc.FromText(""), look));
        Assert.Equal(look, MainText.LookOf(Doc(("all of this is as it is", default), ("this not", new TextFormat { Font = "Georgia", Bold = true })), look));
        var big = new TextFormat { Font = "Georgia", Size = 14, Italic = true, Color = "#3B82E6" };
        var doc = Doc(("nearly all of the words in this note", big), (" red", big with { Color = "#E5484D" }), (" plain", default));
        Assert.Equal(new NoteLook("Georgia", 14, false, true, "#3B82E6"), MainText.LookOf(doc, look));
        // Following the settings, it has nothing of its own left but the red word
        Assert.True(MainText.Follow(doc, look));
        Assert.Equal([default, new TextFormat { Color = "#E5484D" }, default], ((Para)doc.Blocks[0]).Inlines.Cast<TextInline>().Select(t => t.Format));
        Assert.False(MainText.Follow(doc, look with { Font = "Arial" }));
    }

    [Fact]
    public void Text_can_be_bold_italic_and_colored_of_itself() => Ui.Run(() =>
    {
        var look = new NoteLook("Georgia", 13, true, true, "#9A5FD0");
        var e = new NoteEditor(new FakeImages(), look);
        e.Load(MarkdownParser.Parse("# Head\n\nwords here\n\n> said\n\n```\ncode\n```\n\nend"));
        new Window { Content = e, Width = 600, Height = 400, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual }.Show(); Ui.Pump();
        var xml = DocXml.Write(e.Read());
        Assert.DoesNotContain("Georgia", xml); Assert.DoesNotContain("#9A5FD0", xml); Assert.DoesNotContain(" i=", xml); Assert.DoesNotContain(" b=", xml.Replace("<r b=\"1\">Head", "")); // headings always say so
        var word = e.AllParagraphs().ElementAt(1);
        Assert.Equal((FontWeights.Bold, FontStyles.Italic), (word.FontWeight, word.FontStyle));
        Assert.Equal(FontWeights.Normal, e.AllParagraphs().Last(p => new TextRange(p.ContentStart, p.ContentEnd).Text.StartsWith("code")).FontWeight);
        // Made ordinary, a word stays so
        var start = word.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
        e.Selection.Select(start, start.GetPositionAtOffset(5));
        EditingCommands.ToggleBold.Execute(null, e); EditingCommands.ToggleItalic.Execute(null, e);
        xml = DocXml.Write(e.Read());
        Assert.Contains("<r b=\"0\" i=\"0\">words</r>", xml);
        e.Load(DocXml.Read(xml));
        Assert.Equal(xml, DocXml.Write(e.Read()));
        word = e.AllParagraphs().ElementAt(1);
        Assert.Equal((FontWeights.Normal, FontStyles.Normal), (((Run)word.Inlines.FirstInline).FontWeight, ((Run)word.Inlines.FirstInline).FontStyle));
        // With ordinary defaults again nothing is left of that
        e.SetLook(NoteLook.Default);
        Assert.DoesNotContain("b=", DocXml.Write(e.Read()).Replace("<r b=\"1\">Head", "").Replace("b=\"0\"", ""));
        Window.GetWindow(e).Close();
    });

    private static readonly NoteFormat Mine = new("Georgia", 14, false, true, "#3B82E6", new PageSetup { Left = 72, Right = 72, Header = "{title}" });

    [Fact]
    public void The_format_of_a_note_becomes_that_of_all() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var w = app.Work;
        app.Window.Do("new"); app.Window.Page!.Editor.InsertText("first note");
        var red = w.NewNote(Doc(("plain words of the second ", new TextFormat { Font = "Arial", Size = 20 }), ("red", new TextFormat { Font = "Arial", Size = 20, Color = "#E5484D" })));
        var archived = w.NewNote(NoteDoc.FromText("archived")); w.Archive([archived]);
        var binned = w.NewNote(Doc(("in the bin", new TextFormat { Font = "Arial" }))); w.ToBin([binned]);
        var other = w.NewBinder("Other", null);
        var there = w.NewNote(NoteDoc.FromText("there")); w.MoveTo([there], other);
        var changed = red.Modified;
        app.Window.Show(red); Ui.Pump();
        Assert.Equal(NoteFormat.Original, w.FormatOf(w.Binder.Id));

        // One binder
        w.SetFormat(Mine, w.Binder); Ui.Pump();
        Assert.Equal(Mine, w.FormatOf(w.Binder.Id)); Assert.Equal(NoteFormat.Original, w.FormatOf(other.Id)); Assert.True(w.HasOwnFormat(w.Binder));
        Assert.Equal(changed, red.Modified);
        app.Store.Flush();
        Assert.Equal("<note v=\"1\"><p><r>plain words of the second </r><r c=\"#E5484D\">red</r></p></note>", app.Store.LoadDoc(red.Id));
        Assert.DoesNotContain("Arial", app.Store.LoadDoc(binned.Id));
        Assert.Contains("Arial", app.Store.VersionDoc(app.Store.Versions(red.Id)[0].Id)); // how it was, to go back to
        // What is open shows it: the text, the pages and new notes
        var e = app.Window.Page!.Editor;
        Assert.Equal(("Georgia", 14), (NoteStyles.NameOf(e.Document.FontFamily), Math.Round(e.Document.FontSize / NoteLook.PxPerPt)));
        Assert.Equal(Mine.Page, e.Page); Assert.Equal(FontStyles.Italic, e.Document.FontStyle);
        Assert.Equal("Georgia", w.PageOf(w.NewNote()).Editor.Look.Font);
        Assert.Equal("Segoe UI", w.LookOf(there).Font);
        // A note takes on the look of the binder it moves to
        var moved = w.NewNote(NoteDoc.FromText("moves")); var page = w.PageOf(moved);
        w.MoveTo([moved], other); Assert.Equal("Segoe UI", page.Editor.Look.Font);

        // The entire app: no binder is another way any more
        var second = Mine with { Font = "Verdana", Bold = true };
        w.SetFormat(second, null); Ui.Pump();
        Assert.Equal((second, second, false), (w.FormatOf(w.Binder.Id), w.FormatOf(other.Id), w.HasOwnFormat(w.Binder)));
        Assert.Equal(("Verdana", 14), (w.Settings.Font, w.Settings.FontSize));
        Assert.Equal("Verdana", w.PageOf(there).Editor.Look.Font);

        // The history says what and when, and an old one can be set again
        Assert.Equal(2, w.FormatHistory.Count);
        Assert.Equal((null, w.Binder.Id), (w.FormatHistory[0].Binder, w.FormatHistory[1].Binder));
        Assert.InRange(DateTime.UtcNow - w.FormatHistory[0].When, TimeSpan.Zero, TimeSpan.FromMinutes(1));
        Assert.Equal(["Font: Segoe UI → Georgia", "Font style: Regular → Italic", "Font size: 11 pt → 14 pt", "Font color: Automatic → Blue"], w.FormatHistory[1].After.ChangesFrom(w.FormatHistory[1].Before).Take(4));
        w.SetFormat(w.FormatHistory[1].After, null); Assert.Equal(Mine, w.AppFormat);
        w.SetFormat(NoteFormat.Original, null); Assert.Equal(NoteFormat.Original, w.FormatOf(other.Id));
        Assert.Equal(4, w.FormatHistory.Count);
        app.Store.Flush();
        Assert.Equal("<note v=\"1\"><p><r>plain words of the second </r><r c=\"#E5484D\">red</r></p></note>", app.Store.LoadDoc(red.Id));
        // All of it is there after a restart
        w.SetFormat(Mine, other); app.Store.Flush();
        var again = new Workspace(app.Store);
        Assert.Equal((NoteFormat.Original, Mine, 5), (again.AppFormat, again.FormatOf(other.Id), again.FormatHistory.Count));
        Assert.Equal(w.FormatHistory, again.FormatHistory);
        w.RemoveBinder(other, w.Binder); Assert.False(w.HasOwnFormat(other));
        Assert.Equal("Segoe UI", w.LookOf(there).Font);
    });

    [Fact]
    public void Headers_can_be_left_as_they_are_and_the_font_in_the_settings_is_in_the_history() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var w = app.Work;
        var own = NoteDoc.FromText("own header"); own.Page = new PageSetup { Header = "Mine", Left = 10 };
        var n = w.NewNote(own); var plain = w.NewNote(NoteDoc.FromText("plain"));
        w.SetFormat(Mine with { Page = Mine.Page with { Header = "" } }, null, lines: false); app.Store.Flush();
        Assert.Equal(Mine.Page with { Header = "Mine" }, DocXml.Read(app.Store.LoadDoc(n.Id)).Page);
        Assert.Null(DocXml.Read(app.Store.LoadDoc(plain.Id)).Page);
        w.SetFormat(Mine, null); app.Store.Flush();
        Assert.Null(DocXml.Read(app.Store.LoadDoc(n.Id)).Page);

        // Picking a font in the settings is one line in the history, however many were tried
        int before = w.FormatHistory.Count;
        foreach (var font in new[] { "Arial", "Tahoma", "Calibri" }) w.SetFont(font, 14);
        w.SetFont("Calibri", 12);
        Assert.Equal(before + 1, w.FormatHistory.Count);
        Assert.Equal(["Font: Georgia → Calibri", "Font size: 14 pt → 12 pt"], w.FormatHistory[0].After.ChangesFrom(w.FormatHistory[0].Before));
        w.SetFont("Calibri", 12); Assert.Equal(before + 1, w.FormatHistory.Count);
        // A backup brings the look along
        app.Window.SaveEverything();
        var made = Backup.Make(AppPaths.Database, app.Temp["backups"], true, DateTime.Now);
        w.SetFormat(NoteFormat.Original, null); app.Window.SaveEverything();
        using (var inside = Backup.Look(Path.Combine(app.Temp["backups"], Path.GetFileName(made.File!)), w.Notes.Select(x => x.Id).ToHashSet())) app.Window.RestoreFrom(inside, true);
        Assert.Equal(Mine with { Font = "Calibri", Size = 12 }, w.AppFormat);
    });

    [Fact]
    public void Damaged_formats_are_put_right() => Ui.Run(() =>
    {
        using var app = new TestApp(w =>
        {
            w.Store.SaveSetting("formats", "{\"App\":{\"Font\":\"\",\"Size\":9999,\"Color\":\"pink\",\"Page\":null},\"Profiles\":{\"x\":null},\"History\":[null,{\"When\":\"2026-01-01\"}]}"); w.Store.Flush();
            var again = new Workspace(w.Store);
            Assert.Equal(NoteFormat.Original, again.AppFormat); Assert.Empty(again.FormatHistory);
            w.Store.SaveSetting("formats", "nonsense"); w.Store.Flush();
            Assert.Equal(NoteFormat.Original, new Workspace(w.Store).AppFormat);
        });
    });

    [Fact]
    public void The_defaults_window_offers_this_note_the_history_and_the_original() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var w = app.Work;
        app.Window.Show(w.NewNote(Doc(("the words of this note ", new TextFormat { Font = "Georgia", Size = 16 }), ("odd", new TextFormat { Font = "Arial", Size = 16 })))); Ui.Pump();
        var page = app.Window.Page!;
        page.SetPage(new PageSetup { Left = 100 });
        var d = new DefaultsWindow(w, page);
        Assert.Equal(["This note now", "Original settings"], d.Choices.Select(c => c.Name));
        Assert.Equal(new NoteFormat("Georgia", 16, false, false, null, new PageSetup { Left = 100 }), d.Picked);
        d.Set(w.Binder); d.Close();
        Assert.Equal(d.Picked, w.FormatOf(w.Binder.Id)); Assert.False(w.AppFormat == d.Picked);
        app.Store.Flush();
        Assert.Equal("<note v=\"1\"><p><r>the words of this note </r><r f=\"Arial\">odd</r></p></note>", app.Store.LoadDoc(page.Note.Id));

        // Back to the original, then to what was set at that time
        d = new DefaultsWindow(w, page); Assert.Equal(3, d.Choices.Count());
        d.Pick(1); Assert.Equal(NoteFormat.Original, d.Picked); d.Set(null); d.Close();
        Assert.Equal("Segoe UI", page.Editor.Look.Font);
        d = new DefaultsWindow(w, page); Assert.Equal(4, d.Choices.Count());
        d.Pick(3); Assert.Equal("Georgia", d.Picked.Font); d.Set(null); d.Close();
        Assert.Equal(("Georgia", 16, 100), (page.Editor.Look.Font, page.Editor.Look.Size, page.Editor.Page.Left));
        // The caret in the other font offers that one too
        page.Editor.CaretPosition = page.Editor.Document.ContentEnd; Ui.Pump();
        Assert.Equal("Arial", page.Editor.LookHere!.Font);
        d = new DefaultsWindow(w, page);
        var from = (ComboBox)typeof(DefaultsWindow).GetField("_from", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(d)!;
        Assert.Equal("Georgia", d.Picked.Font); from.SelectedIndex = 1; Assert.Equal("Arial", d.Picked.Font); d.Close();
        // It opens without a note as well
        d = new DefaultsWindow(w, null); Assert.Equal("Original settings", d.Choices.First().Name); d.Close();
    });
}
