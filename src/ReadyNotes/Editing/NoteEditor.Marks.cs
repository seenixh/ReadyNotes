using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

// The numbers beside the rows, and the marks the user sets there
public sealed partial class NoteEditor
{
    // Where each mark stands now: a place in the text goes along with the words around it. Which marks there are is written
    // on the paragraphs, so that setting one can be undone; with the place it had then, for when this one is lost.
    private readonly Dictionary<string, TextPointer> _places = [];
    private bool _numbered, _dotted = true;

    /// <summary>Whether the rows have numbers on their left.</summary>
    public bool Numbered
    {
        get => _numbered;
        set
        {
            if (_numbered == value) return;
            _numbered = value;
            Document.PagePadding = Margins;
            if (Numbers != null) Numbers.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            if (Unwrapped) Dispatcher.BeginInvoke(() => { if (Unwrapped) MeasureWidth(); }, DispatcherPriority.Loaded);
        }
    }

    /// <summary>Whether rows can be marked with a dot beside their number. Marks that are there stay with the note, but don't show without.</summary>
    public bool Dotted
    {
        get => _dotted;
        set
        {
            if (_dotted == value) return;
            _dotted = value;
            Numbers?.DotsChanged();
            if (Unwrapped) Dispatcher.BeginInvoke(() => { if (Unwrapped) MeasureWidth(); }, DispatcherPriority.Loaded);
        }
    }

    /// <summary>The parts of the note whose rows are numbered one after the other: paragraphs, and rows of tables. Table rows held together by a cell that reaches over them are one part, given by the first, with all of them.</summary>
    public List<(TextElement Element, List<TableRow>? Rows)> ReadBlocks()
    {
        var all = new List<(TextElement, List<TableRow>?)>();
        Add(Document.Blocks);
        return all;

        void Add(IEnumerable<Block> blocks)
        {
            foreach (var b in blocks)
                switch (b)
                {
                    case Paragraph p: all.Add((p, null)); break;
                    case Section s: Add(s.Blocks); break;
                    case List l: foreach (var item in l.ListItems) Add(item.Blocks); break;
                    case Table t: all.AddRange(t.RowGroups.SelectMany(Bands).Select(b => ((TextElement)b[0], (List<TableRow>?)b))); break;
                }
        }
    }

    // ---- Marks --------------------------------------------------------------------------------------------------------

    /// <summary>All marks from top to bottom, each with the place in the text it stands at.</summary>
    public List<(string Name, TextPointer Place)> Marks()
    {
        var all = MarksOnParagraphs().Select(m => (m.Key, PlaceOf(m.Key, m.Value))).ToList();
        all.Sort((a, b) => a.Item2.CompareTo(b.Item2));
        return all;
    }

    private Dictionary<string, List<(Paragraph Paragraph, int At)>> MarksOnParagraphs()
    {
        var found = new Dictionary<string, List<(Paragraph, int)>>();
        foreach (var p in AllParagraphs())
            if (NoteStyles.GetLineMark(p) is { } text)
                foreach (var m in LineMark.Read(text)) (found.TryGetValue(m.Name, out var on) ? on : found[m.Name] = []).Add((p, m.At));
        return found;
    }

    private TextPointer PlaceOf(string name, List<(Paragraph Paragraph, int At)> on)
    {
        if (_places.TryGetValue(name, out var now) && now.IsInSameDocument(Document.ContentStart) && now.Paragraph is { } there && on.Any(o => o.Paragraph == there)) return _places[name] = Settled(now);
        // Read from the disk, or its words were gone and came back
        var with = on.Where(o => Places.LengthOf(o.Paragraph) > 0).ToList();
        var (p, at) = with.Count > 0 ? with[0] : on[0];
        return _places[name] = Settled(Places.At(p, at));
    }

    // Before words it goes along with them, and on an empty line it stays in front of what is written there
    private static TextPointer Settled(TextPointer at)
    {
        at = at.GetInsertionPosition(LogicalDirection.Forward) ?? at;
        var way = LogicalDirection.Backward;
        for (var next = at; next != null; next = next.GetNextContextPosition(LogicalDirection.Forward))
        {
            var what = next.GetPointerContext(LogicalDirection.Forward);
            if (what is TextPointerContext.Text or TextPointerContext.EmbeddedElement) { way = LogicalDirection.Forward; break; }
            if (what == TextPointerContext.None || (what == TextPointerContext.ElementStart ? next.GetAdjacentElement(LogicalDirection.Forward) : next.Parent) is not (Run or Span)) break;
        }
        return at.LogicalDirection == way ? at : at.GetPositionAtOffset(0, way) ?? at;
    }

    private Dictionary<Paragraph, List<LineMark>> MarkMap()
    {
        var map = new Dictionary<Paragraph, List<LineMark>>();
        foreach (var (name, place) in Marks())
            if (place.Paragraph is { } p) (map.TryGetValue(p, out var on) ? on : map[p] = []).Add(new LineMark(name, Places.OffsetOf(p, place)));
        return map;
    }

    // Undoing brings back words but not the places in them, so where the marks were is kept for each step that can be
    // undone: by the number of the paragraph, and how far into it. Null when there were none.
    private readonly List<Dictionary<string, (int Paragraph, int At)>?> _undoMarks = [], _redoMarks = [];
    private Dictionary<string, (int Paragraph, int At)>? _marksNow;
    private bool _mayHaveMarks;

    private void ForgetMarks()
    {
        _places.Clear();
        _undoMarks.Clear();
        _redoMarks.Clear();
        _mayHaveMarks = true;
        _marksNow = WhereMarksAre();
    }

    private Dictionary<string, (int, int)>? WhereMarksAre()
    {
        var marks = _mayHaveMarks ? Marks() : [];
        _mayHaveMarks = marks.Count > 0;
        if (marks.Count == 0 && _stickies.Count == 0 && _stamps.Count == 0) return null;
        var numbers = NumbersOf(AllParagraphs());
        var where = marks.Where(m => m.Place.Paragraph != null).ToDictionary(m => m.Name, m => (numbers[m.Place.Paragraph!], Places.OffsetOf(m.Place.Paragraph!, m.Place)));
        foreach (var s in _stickies) where[StuckKey + s.Id] = PlaceOf(s.Place, numbers); // post-its and stickers go back with their words too
        foreach (var s in _stamps) where[StampKey + s.Id] = PlaceOf(s.Place, numbers);
        return where;
    }

    private void KeepMarks(UndoAction action)
    {
        static T? Take<T>(List<T?> from) where T : class { if (from.Count == 0) return null; var last = from[^1]; from.RemoveAt(from.Count - 1); return last; }
        switch (action)
        {
            case UndoAction.Create:
                _undoMarks.Add(_marksNow);
                if (_undoMarks.Count > UndoLimit) _undoMarks.RemoveAt(0);
                _redoMarks.Clear();
                break;
            case UndoAction.Merge: _redoMarks.Clear(); break;
            case UndoAction.Undo or UndoAction.Redo:
                var (from, to) = action == UndoAction.Undo ? (_undoMarks, _redoMarks) : (_redoMarks, _undoMarks);
                var then = Take(from);
                to.Add(_marksNow);
                _mayHaveMarks = true;
                _places.Clear();
                if (then == null) break;
                var paragraphs = AllParagraphs().ToList();
                foreach (var (name, (number, at)) in then)
                {
                    if (number >= paragraphs.Count) continue;
                    var place = Settled(Places.At(paragraphs[number], at));
                    if (name.StartsWith(StuckKey, StringComparison.Ordinal)) { if (_stickies.Find(s => s.Id == name[StuckKey.Length..]) is { } stuck) stuck.Place = place; }
                    else if (name.StartsWith(StampKey, StringComparison.Ordinal)) { if (_stamps.Find(s => s.Id == name[StampKey.Length..]) is { } stamp) stamp.Place = place; }
                    else _places[name] = place;
                }
                break;
            case UndoAction.Clear:
                _undoMarks.Clear();
                _redoMarks.Clear();
                break;
        }
        _marksNow = WhereMarksAre();
    }

    // Marks of a paragraph whose contents were made anew
    private void PutMarks(Paragraph p, IEnumerable<LineMark> marks)
    {
        var all = marks.ToList();
        if (all.Count > 0) _mayHaveMarks = true;
        foreach (var m in all) _places.Remove(m.Name);
        NoteStyles.SetLineMark(p, LineMark.Write(all));
    }

    // Splitting a paragraph gives both parts all its marks: each stays only where its place is
    private void DropCopiedMarks()
    {
        foreach (var (name, on) in MarksOnParagraphs())
        {
            if (on.Count < 2) continue;
            var keep = PlaceOf(name, on).Paragraph;
            foreach (var (p, _) in on.Where(o => o.Paragraph != keep)) NoteStyles.SetLineMark(p, LineMark.Write(LineMark.Read(NoteStyles.GetLineMark(p)).Where(m => m.Name != name)));
        }
    }

    // Two lines become one, and it has the marks of both
    private void Join(ICommand key)
    {
        var before = Marks();
        BeginChange();
        ((RoutedUICommand)key).Execute(null, this);
        var left = MarksOnParagraphs();
        foreach (var (name, place) in before)
            if (!left.ContainsKey(name) && place.IsInSameDocument(Document.ContentStart) && place.Paragraph is { } p)
                NoteStyles.SetLineMark(p, LineMark.Write(LineMark.Read(NoteStyles.GetLineMark(p)).Append(new LineMark(name, Places.OffsetOf(p, place)))));
        EndChange();
    }

    /// <summary>Whether two places are in the same row on the screen.</summary>
    internal static bool InOneRow(TextPointer a, TextPointer b)
    {
        Rect one = a.GetCharacterRect(LogicalDirection.Forward), two = b.GetCharacterRect(LogicalDirection.Forward);
        if (one.IsEmpty || two.IsEmpty) return a.CompareTo(b) == 0;
        double m1 = (one.Top + one.Bottom) / 2, m2 = (two.Top + two.Bottom) / 2;
        return m1 > two.Top && m1 < two.Bottom || m2 > one.Top && m2 < one.Bottom;
    }

    /// <summary>Where the row the caret is in starts.</summary>
    public TextPointer RowHere => CaretPosition.GetLineStartPosition(0) ?? CaretPosition;

    public bool IsMarked(TextPointer row) => Marks().Any(m => InOneRow(m.Place, row));

    /// <summary>Marks a row, given by where it starts, or takes its mark away. One step to undo, and kept with the note.</summary>
    public void ToggleMark(TextPointer row)
    {
        if (IsReadOnly || row.Paragraph is not { } p) return;
        var here = Marks().Where(m => InOneRow(m.Place, row)).Select(m => m.Name).ToHashSet();
        if (here.Count > 0) { RemoveMarks(here); return; }
        var place = Settled(row);
        var mark = LineMark.New(Places.OffsetOf(p, place));
        var there = MarkMap().GetValueOrDefault(p) ?? [];
        _mayHaveMarks = true;
        _places[mark.Name] = place;
        BeginChange();
        NoteStyles.SetLineMark(p, LineMark.Write(there.Append(mark)));
        EndChange();
    }

    private void RemoveMarks(IReadOnlySet<string> names)
    {
        BeginChange();
        foreach (var p in AllParagraphs())
            if (NoteStyles.GetLineMark(p) is { } text && LineMark.Read(text) is var on && on.Any(m => names.Contains(m.Name))) NoteStyles.SetLineMark(p, LineMark.Write(on.Where(m => !names.Contains(m.Name))));
        EndChange();
    }

    public bool HasMarks => AllParagraphs().Any(p => NoteStyles.GetLineMark(p) != null);

    public void ClearMarks()
    {
        if (!IsReadOnly) RemoveMarks(MarksOnParagraphs().Keys.ToHashSet());
    }

    /// <summary>Goes to the next marked row below the caret, and from the last one to the first.</summary>
    public bool GoToNextMark()
    {
        var all = Marks();
        if (all.Count == 0) return false;
        var here = RowHere;
        var next = all.Where(m => m.Place.CompareTo(CaretPosition) > 0 && !InOneRow(m.Place, here)).Select(m => m.Place).FirstOrDefault() ?? all[0].Place;
        CaretPosition = next;
        ScrollTo(next);
        return true;
    }

    /// <summary>Scrolls just as far as needed to see a place, with something of what is around it.</summary>
    public void ScrollTo(TextPointer place)
    {
        UpdateLayout();
        var box = place.GetCharacterRect(LogicalDirection.Forward);
        double height = ViewportHeight * Zoom;
        if (!box.IsEmpty && height > 0 && (box.Top < 0 || box.Bottom > height)) ScrollToVerticalOffset(VerticalOffset + (box.Top - height / 3) / Zoom);
    }

    /// <summary>The numbers were clicked with the right button, beside the row that starts here.</summary>
    public event Action<NoteEditor, TextPointer?>? GutterMenu;

    internal void AskForGutterMenu(TextPointer? row) => GutterMenu?.Invoke(this, row);
}
