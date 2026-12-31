using System.Diagnostics;
using System.Windows.Threading;
using System.Xml;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

/// <summary>
/// A note with the editor it is open in. What is typed is handed to the store as soon as the key has been dealt with;
/// only a very long note, which takes a while to read out, is saved a little less often than every key.
/// </summary>
public sealed class NotePage
{
    private const double Share = 6, LongestWait = 700;

    private readonly NoteStore _store;
    private readonly DispatcherTimer _wait;
    private bool _loading, _dirty, _scheduled, _keepVersion;
    private bool _touched; // it says something else, and not only a post-it was moved
    private string _xml = "";
    private long _savedAt;
    private double _cost;

    public Note Note { get; }
    public NoteEditor Editor { get; }

    /// <summary>The contents changed and are on their way to the disk.</summary>
    public event Action<NotePage>? Changed;
    /// <summary>The contents couldn't be read out of the editor.</summary>
    public event Action<NotePage, Exception>? Failed;

    public NotePage(Note note, NoteStore store, NoteLook look)
    {
        Note = note;
        _store = store;
        Editor = new NoteEditor(new NoteImages(store, note), look);
        _wait = new DispatcherTimer(DispatcherPriority.Background, Editor.Dispatcher);
        _wait.Tick += (_, _) => { _wait.Stop(); SaveNow(); };
        Load(store.LoadDoc(note.Id));
        Editor.TextChanged += (_, _) =>
        {
            if (_loading) return;
            _dirty = _touched = true;
            Schedule();
        };
        Editor.StickyEdited += words =>
        {
            if (_loading) return;
            _dirty = true;
            _touched |= words;
            Schedule();
        };
    }

    public bool IsDirty => _dirty;

    private void Load(string xml)
    {
        _loading = true;
        try
        {
            NoteDoc doc;
            try { doc = DocXml.Read(xml); }
            catch (XmlException e)
            {
                // Never seen, but a note must open whatever happened to it: its plain text is kept as well
                Log.Error($"A note's contents couldn't be read ({e.GetType().Name}); showing its plain text");
                doc = NoteDoc.FromText(Note.Text);
            }
            Editor.Load(doc);
            _xml = DocXml.Write(Editor.Read());
        }
        finally { _loading = false; }
    }

    private void Schedule()
    {
        if (_scheduled) return;
        _scheduled = true;
        double wait = Math.Min(LongestWait, _cost * Share) - Stopwatch.GetElapsedTime(_savedAt).TotalMilliseconds;
        if (wait <= 1) Editor.Dispatcher.BeginInvoke(SaveNow, DispatcherPriority.Background);
        else
        {
            _wait.Interval = TimeSpan.FromMilliseconds(wait);
            _wait.Start();
        }
    }

    /// <summary>Hands the contents to the store now, if they changed.</summary>
    public void SaveNow()
    {
        _scheduled = false;
        _wait.Stop();
        if (!_dirty) return;
        if (_loading || Editor.IsLoading) { Schedule(); return; }
        long start = Stopwatch.GetTimestamp();
        try
        {
            var doc = Editor.Read();
            var xml = DocXml.Write(doc);
            bool touched = _touched;
            _dirty = _touched = false;
            if (xml == _xml) return;
            _xml = xml;
            Note.Text = PlainText.OfNote(doc);
            Note.AutoTitle = PlainText.TitleOf(Note.Text);
            if (touched) Note.Modified = DateTime.UtcNow;
            _store.SaveContent(Note, xml, _keepVersion);
            _keepVersion = false;
            Changed?.Invoke(this);
        }
        catch (Exception e)
        {
            Log.Error("A note couldn't be read out of its editor", e);
            Failed?.Invoke(this, e);
        }
        finally
        {
            _savedAt = Stopwatch.GetTimestamp();
            _cost = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
    }

    /// <summary>Puts other contents in, as one step that can be undone. What was there is kept as a version.</summary>
    public void Replace(NoteDoc doc)
    {
        SaveNow();
        _keepVersion = true;
        Editor.BeginChange();
        Editor.SelectAll();
        Editor.Selection.Text = "";
        Editor.CaretPosition = Editor.Document.ContentStart;
        if (Editor.CaretPosition.Paragraph is { } first) { NoteStyles.SetKind(first, null); NoteStyles.SetLineMark(first, null); }
        Editor.Insert(doc);
        Editor.ReplaceStickies(doc);
        Editor.EndChange();
        Editor.OwnPage = doc.Page;
        _dirty = _touched = true;
        SaveNow();
    }

    /// <summary>Gives the note pages of its own, or with null those of the other notes.</summary>
    public void SetPage(PageSetup? page)
    {
        Editor.OwnPage = page;
        _dirty = _touched = true;
        SaveNow();
    }

    /// <summary>Shows contents that were written to the store by others, with the look they go with. The caret stays where it was.</summary>
    public void Show(NoteDoc doc, NoteLook look)
    {
        var (caret, scroll) = (Editor.CaretOffset, Editor.VerticalOffset);
        _loading = true;
        try
        {
            Editor.Load(doc, look);
            _xml = DocXml.Write(Editor.Read());
            Editor.CaretOffset = caret;
            Editor.ScrollToVerticalOffset(scroll);
        }
        finally { _loading = false; }
    }

    /// <summary>Notes where the caret and the page are, to come back to. True when that changed.</summary>
    public bool KeepPlace()
    {
        if (_loading || Editor.IsLoading || Editor.Selection == null) return false;
        int caret = Editor.CaretOffset;
        double scroll = Editor.VerticalOffset;
        if (caret == Note.Caret && Math.Abs(scroll - Note.Scroll) < 1) return false;
        (Note.Caret, Note.Scroll) = (caret, scroll);
        return true;
    }
}
