using System.Windows.Controls;
using System.Windows.Documents;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

// Where in its cell a text is: at the left, in the middle or at the right, and at the top, in the middle or at the bottom
public sealed partial class NoteEditor
{
    /// <summary>Aligns what the selected cells hold, or the one the caret is in. Null leaves that direction as it is.</summary>
    public void AlignCells(ParaAlign? across, CellAlign? down)
    {
        if (IsReadOnly) return;
        var cells = CellsHere();
        if (cells.Count == 0) return;
        BeginChange();
        foreach (var cell in cells)
        {
            if (across is { } to) foreach (var p in Places.Paragraphs(cell.Blocks)) if (p.TextAlignment != DocBuilder.Align(to)) p.TextAlignment = DocBuilder.Align(to);
            if (down is { } at) NoteStyles.SetCellAlign(cell, at);
        }
        if (down is not (null or CellAlign.Top)) _mayNeedRoom = true;
        EndChange();
        CellsChanged();
    }

    /// <summary>How the lines in these cells are aligned; null when they differ.</summary>
    public ParaAlign? AcrossHere => Same(Places.Paragraphs(CellsHere().SelectMany(c => c.Blocks)).Select(p => DocReader.Align(p.TextAlignment)));

    /// <summary>Where the text of these cells is, from top to bottom; null when they differ.</summary>
    public CellAlign? DownHere => Same(CellsHere().Select(NoteStyles.GetCellAlign));

    private static T? Same<T>(IEnumerable<T> all) where T : struct => all.Distinct().Take(2).ToList() is [var only] ? only : null;

    // ---- The room above and below the text ----------------------------------------------------------------------------

    private bool _mayNeedRoom; // there are, or were, cells whose text isn't at the top, or rows with a height of their own
    private bool _mayBeNarrow, _unfitted = true; // the same for tables that don't take all the room across, and whether that may have changed
    private HashSet<TableRow>? _unsettled = []; // rows to look at once they are laid out; null: all of them
    private bool _settling;

    /// <summary>Rows may have another height now, and tables another width.</summary>
    private void CellsChanged() { _unfitted = true; if (_mayNeedRoom) _unsettled = null; }

    private void CellsCome(NoteDoc doc)
    {
        if (!_mayBeNarrow && NoteDoc.Tables(doc.Blocks).Any(t => t.Share < 1)) _mayBeNarrow = true;
        if (!_mayNeedRoom && NoteDoc.Tables(doc.Blocks).Any(t => t.Heights != null || t.Rows.Any(r => r.Any(c => c.Align != CellAlign.Top)))) _mayNeedRoom = true;
        CellsChanged();
    }

    // Typing in a cell can only make its own row higher, and those around it when its table is in a cell itself
    private void CellsTouched(TextChangedEventArgs e)
    {
        // Something typed in a line makes no table wider
        if (_mayBeNarrow && !_unfitted && (e.UndoAction is not (UndoAction.Merge or UndoAction.Create or UndoAction.None) || e.Changes.Count is 0 or > 20
            || e.Changes.Any(c => Document.ContentStart.GetPositionAtOffset(c.Offset)?.Paragraph is not { } p || p != Document.ContentStart.GetPositionAtOffset(c.Offset + c.AddedLength)?.Paragraph))) _unfitted = true;
        if (!_mayNeedRoom || _unsettled == null) return;
        if (e.UndoAction is not (UndoAction.Merge or UndoAction.Create or UndoAction.None) || e.Changes.Count is 0 or > 20) { _unsettled = null; return; }
        foreach (var c in e.Changes)
        {
            var (from, to) = (Document.ContentStart.GetPositionAtOffset(c.Offset), Document.ContentStart.GetPositionAtOffset(c.Offset + c.AddedLength));
            var row = from == null ? null : RowOf(from.Parent);
            if (from == null || to == null || row != RowOf(to.Parent) || row == null && (from.Paragraph == null || from.Paragraph != to.Paragraph)) { _unsettled = null; return; }
            for (; row != null; row = RowOf(row.Parent)) _unsettled.Add(row);
        }
    }

    private static TableRow? RowOf(System.Windows.DependencyObject? at)
    {
        for (; at is TextElement t; at = t.Parent) if (t is TableRow row) return row;
        return null;
    }

    // Comes after each time something was laid out and before it is seen
    private void SettleCells()
    {
        // When a table gets another width its rows get other heights: they are looked at after that
        if (_mayBeNarrow && _unfitted && IsVisible && !IsSizing && ViewportWidth > 0)
        {
            _unfitted = false;
            bool other = false;
            foreach (var table in CellRoom.Tables(Document.Blocks)) other |= FitAcross(table);
            if (other) { if (_mayNeedRoom) _unsettled = null; Numbers?.LayoutChanged(); return; }
        }
        if (!_mayNeedRoom || _settling || _unsettled is { Count: 0 } || !IsVisible) return;
        _settling = true;
        try
        {
            var bands = _unsettled == null
                ? CellRoom.Tables(Document.Blocks).SelectMany(t => t.RowGroups).SelectMany(Bands)
                : _unsettled.Where(r => r.Parent is TableRowGroup && r.ElementStart.IsInSameDocument(Document.ContentStart)).Select(BandOf).DistinctBy(b => b[0]);
            var room = new CellRoom(this, Zoom, _trying);
            var later = new HashSet<TableRow>();
            var all = new List<(TableCell Cell, double Above, double Below)>();
            // All of them are looked at before the first one is changed
            foreach (var band in bands.Where(b => CellRoom.IsNeeded(b) || _trying is { } now && b.Contains(now.Row)).ToList())
                if (room.Look(band) is { } looked) all.AddRange(looked); else later.Add(band[0]);
            _unsettled = later;
            bool moved = false;
            foreach (var (cell, above, below) in all) moved |= NoteStyles.SetMoreRoom(cell, above, below);
            if (moved) Numbers?.LayoutChanged();
        }
        finally { _settling = false; }
    }
}
