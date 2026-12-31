using System.Windows;
using System.Windows.Documents;
using System.Windows.Threading;
using ReadyNotes.Core;
using ReadyNotes.Documents;
using ReadyNotes.Services;

namespace ReadyNotes.Editing;

// The sheets of paper a note takes, shown while it is written
public sealed partial class NoteEditor
{
    private static readonly Thickness Around = new(30, 20, 30, 60);

    private PageSetup? _ownPage;
    private PageSetup _usualPage = PageSetup.Original;
    private bool _paged;
    private List<TextPointer> _pageStarts = [];
    private DispatcherTimer? _pagesLater;
    private int _asked;

    public SheetLayer? Sheets { get; private set; }

    /// <summary>The note's own pages; null when it has those of the other notes.</summary>
    public PageSetup? OwnPage { get => _ownPage; set { if (_ownPage == value) return; _ownPage = value; DressPages(); } }
    /// <summary>The pages of notes that have none of their own.</summary>
    public PageSetup UsualPage { get => _usualPage; set { if (_usualPage == value) return; _usualPage = value; DressPages(); } }
    public PageSetup Page => _ownPage ?? _usualPage;
    /// <summary>The note's title, for a header or footer that has it.</summary>
    public string Title { get => _title; set { if (_title == value) return; _title = value; Sheets?.InvalidateVisual(); } }
    private string _title = "";

    /// <summary>Whether the text is as wide as on paper, with a line where each page ends.</summary>
    public bool Paged
    {
        get => _paged;
        set
        {
            if (_paged == value) return;
            _paged = value;
            _pageStarts = [];
            DressPages();
        }
    }

    /// <summary>Where the second page starts, the third and so on, as last counted.</summary>
    public IReadOnlyList<TextPointer> PageStarts => _pageStarts;
    /// <summary>The pages were counted again.</summary>
    public event Action? PagesCounted;

    private Thickness Margins => _paged ? Page.Around(Page.Sheet, true, true) : _numbered ? Around with { Left = 8 } : Around;

    private void DressPages()
    {
        Document.PagePadding = Margins;
        ApplyWrap();
        PagesChanged();
        Sheets?.InvalidateVisual();
    }

    // Laying the note out on pages takes a moment, so it is done on another thread and after a pause
    private void PagesChanged()
    {
        if (!_paged) { _pagesLater?.Stop(); return; }
        if (_pagesLater == null)
        {
            _pagesLater = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(350) };
            _pagesLater.Tick += (_, _) => { _pagesLater.Stop(); CountPages(); };
        }
        _pagesLater.Stop();
        _pagesLater.Start();
    }

    private async void CountPages()
    {
        int me = ++_asked;
        try
        {
            var starts = await PageCounter.StartsOf(Read(), Title, _look, _images, Page);
            if (me != _asked || !_paged) return;
            var paragraphs = AllParagraphs().ToList();
            var spaces = Places.Spaces(Document.Blocks).ToList();
            _pageStarts = starts.Where(s => s.Paragraph < paragraphs.Count && -1 - s.Paragraph < spaces.Count)
                .Select(s => s.Paragraph < 0 ? spaces[-1 - s.Paragraph].ContentStart : Places.At(paragraphs[s.Paragraph], s.Offset)).ToList();
            Sheets?.InvalidateVisual();
            PagesCounted?.Invoke();
        }
        catch (Exception e) { Log.Error("The pages of a note couldn't be counted", e); }
    }
}
