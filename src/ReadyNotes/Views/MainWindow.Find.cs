using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using ReadyNotes.Documents;
using ReadyNotes.Editing;

namespace ReadyNotes.Views;

// Finding and replacing in the note, and after its text on its post-its, in the text boxes of its picture spaces and on its detached pictures
public partial class MainWindow
{
    private List<(TextPointer Start, TextPointer End)> _matches = [];
    private List<(StuckNote Note, int At, int Length)> _stuck = [];
    private List<(SpaceView View, int Item, int At, int Length)> _boxed = [];
    private List<(PlacedStamp Picture, int Piece, int At, int Length)> _loose = [];
    private int MatchCount => _matches.Count + _stuck.Count + _boxed.Count + _loose.Count;
    private int _match = -1;
    private readonly DispatcherTimer _findTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };

    private void StartFind()
    {
        FindBox.TextChanged += (_, _) => { FindAll(); GoToNearest(); };
        FindCase.Click += (_, _) => { FindAll(); GoToNearest(); };
        FindWord.Click += (_, _) => { FindAll(); GoToNearest(); };
        FindBox.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            GoToMatch(Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1);
            e.Handled = true;
        };
        ReplaceBox.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { ReplaceOne(); e.Handled = true; } };
        _findTimer.Tick += (_, _) => { _findTimer.Stop(); if (FindBar.IsVisible) FindAll(); };
    }

    private void OpenFind(bool replace, bool focus = true)
    {
        if (_page == null) return;
        bool was = FindBar.IsVisible;
        FindBar.Visibility = Visibility.Visible;
        if (focus) ReplaceRow.Visibility = replace && Writable != null ? Visibility.Visible : Visibility.Collapsed;
        if (focus && Editor!.Selection is { IsEmpty: false } s && s.Text is { Length: < 200 } text && !text.Contains('\n')) FindBox.Text = text;
        if (focus) { FindBox.Focus(); FindBox.SelectAll(); }
        FindAll();
        if (!was || !focus) GoToNearest();
    }

    private void CloseFind()
    {
        FindBar.Visibility = Visibility.Collapsed;
        (_matches, _stuck, _boxed, _loose, _match) = ([], [], [], [], -1);
        ShowMatches();
        Editor?.Focus();
    }

    // The note changed: the matches lie elsewhere now
    private void FindAgain() { if (FindBar.IsVisible && !_findTimer.IsEnabled) _findTimer.Start(); }

    private void FindAll()
    {
        (_matches, _stuck, _boxed, _loose) = ([], [], [], []);
        if (Editor is { } e && FindBox.Text.Length > 0)
        {
            List<(int At, int Length)> In(string text) => TextMap.Find(text, FindBox.Text, FindCase.IsChecked == true, FindWord.IsChecked == true);
            var map = new TextMap(e.Document);
            foreach (var (at, length) in In(map.Text).Take(20_000))
                if (map.At(at, false) is { } start && map.At(at + length, true) is { } end) _matches.Add((start, end));
            _stuck = PostIts.Views.OrderBy(v => v.Corner.Y).ThenBy(v => v.Corner.X).SelectMany(v => In(v.Box.Text).Select(m => (v.Note, m.At, m.Length))).ToList();
            _boxed = e.Spaces.SelectMany(v => v.Space.Items.Select((i, n) => (i, n)).Where(i => i.i.Kind == SpaceKind.Text).OrderBy(i => i.i.Y).ThenBy(i => i.i.X).SelectMany(i => In(i.i.Text).Select(m => (v, i.n, m.At, m.Length)))).ToList();
            _loose = e.Stamps.Where(s => s.Look.IsPicture).SelectMany(s => s.Look.Pieces.Select((p, n) => (p, n)).Where(p => p.p.Kind == SpaceKind.Text).SelectMany(p => In(p.p.Text).Select(m => (s, p.n, m.At, m.Length)))).ToList();
        }
        _match = Math.Min(_match, MatchCount - 1);
        ShowMatches();
    }

    private void ShowMatches()
    {
        FindCount.Text = FindBox.Text.Length == 0 ? "" : MatchCount == 0 ? "Not found" : _match < 0 ? $"{MatchCount} found" : $"{_match + 1} of {MatchCount}";
        Editor?.Found?.Show(_matches, _match);
        foreach (var v in PostIts.Views) v.Found = _stuck.Any(m => m.Note == v.Note);
        ShowBoxed(Editor);
    }

    private void ShowBoxed(NoteEditor? e)
    {
        int now = _match - _matches.Count - _stuck.Count, loose = now - _boxed.Count;
        Stamps.Found = ([.. _loose.Select(m => (m.Picture.Id, m.Piece))], loose >= 0 && loose < _loose.Count ? (_loose[loose].Picture.Id, _loose[loose].Piece) : null);
        foreach (var v in e?.Spaces ?? []) v.Found = ([.. _boxed.Where(m => m.View == v).Select(m => m.Item)], now >= 0 && now < _boxed.Count && _boxed[now].View == v ? _boxed[now].Item : -1);
    }

    private void GoToNearest()
    {
        if (Editor is not { } e) return;
        if (MatchCount == 0) { ShowMatches(); return; }
        int at = _matches.FindIndex(m => m.Start.CompareTo(e.Selection.Start) >= 0);
        GoTo(at < 0 ? 0 : at);
    }

    private void GoToMatch(int by)
    {
        if (!FindBar.IsVisible) { OpenFind(false); return; }
        if (Editor == null || MatchCount == 0) return;
        if (_match < 0) { GoToNearest(); return; }
        GoTo((_match + by + MatchCount) % MatchCount);
    }

    private void GoTo(int index)
    {
        if (Editor is not { } e) return;
        _match = index;
        if (index >= _matches.Count + _stuck.Count + _boxed.Count)
        {
            var (picture, piece, _, _) = _loose[index - _matches.Count - _stuck.Count - _boxed.Count];
            e.Selection.Select(e.Selection.End, e.Selection.End);
            if (e.BoxOf(picture) is { } whole && piece < picture.Look.Pieces.Count && picture.Look.All(whole)[piece].Bounds is var there && (there.Top < 10 || there.Bottom > e.ActualHeight - 20))
                e.ScrollToVerticalOffset(e.VerticalOffset + (there.Top - e.ActualHeight / 3) / e.Zoom);
            ShowMatches();
            return;
        }
        if (index >= _matches.Count + _stuck.Count)
        {
            var (view, item, _, _) = _boxed[index - _matches.Count - _stuck.Count];
            e.Selection.Select(e.Selection.End, e.Selection.End);
            if (view.IsDescendantOf(e) && item < view.Space.Items.Count)
            {
                var on = view.Space.Items[item].Bounds;
                double by = view.Scale;
                var box = view.TransformToAncestor(e).TransformBounds(new Rect(on.X * by, on.Y * by + SpaceArt.Edge, on.Width * by, on.Height * by));
                if (box.Top < 10 || box.Bottom > e.ActualHeight - 20) e.ScrollToVerticalOffset(e.VerticalOffset + (box.Top - e.ActualHeight / 3) / e.Zoom);
            }
            ShowMatches();
            return;
        }
        if (index >= _matches.Count)
        {
            var (note, at, length) = _stuck[index - _matches.Count];
            e.Selection.Select(e.Selection.End, e.Selection.End);
            PostIts.Reveal(note);
            if (PostIts.ViewOf(note)?.Box is { } box && at + length <= box.Text.Length) { box.Select(at, length); box.ScrollToLine(Math.Max(0, box.GetLineIndexFromCharacterIndex(at))); }
            ShowMatches();
            return;
        }
        var (start, end) = _matches[index];
        e.Selection.Select(start, end);
        // Into view, with some lines around it
        var r = start.GetCharacterRect(LogicalDirection.Forward);
        if (!r.IsEmpty && (r.Top < 10 || r.Bottom > e.ActualHeight - 20)) e.ScrollToVerticalOffset(e.VerticalOffset + (r.Top - e.ActualHeight / 3) / e.Zoom);
        ShowMatches();
    }

    private void ReplaceOne()
    {
        if (Writable is not { } e || MatchCount == 0) return;
        if (_match < 0) { GoToNearest(); return; }
        if (_match >= _matches.Count + _stuck.Count + _boxed.Count)
        {
            ReplaceLoose(e, [_loose[_match - _matches.Count - _stuck.Count - _boxed.Count]]);
            FindAll();
            if (_match >= 0) GoTo(_match);
            return;
        }
        if (_match >= _matches.Count + _stuck.Count)
        {
            ReplaceBoxed(e, [_boxed[_match - _matches.Count - _stuck.Count]]);
            FindAll();
            if (_match >= 0) GoTo(_match);
            return;
        }
        if (_match >= _matches.Count)
        {
            var (note, at, length) = _stuck[_match - _matches.Count];
            if (PostIts.ViewOf(note)?.Box is { } box) { box.Select(at, length); box.SelectedText = ReplaceBox.Text; }
            FindAll();
            if (_match >= 0) GoTo(_match);
            return;
        }
        var (start, end) = _matches[_match];
        new TextRange(start, end).Text = ReplaceBox.Text;
        e.CaretPosition = end;
        FindAll();
        GoToNearest();
    }

    private void ReplaceBoxed(NoteEditor e, List<(SpaceView View, int Item, int At, int Length)> matches)
    {
        foreach (var on in matches.GroupBy(m => m.View).ToList())
        {
            var space = on.Key.Space;
            foreach (var one in on.GroupBy(m => m.Item))
            {
                var item = space.Items[one.Key];
                foreach (var (_, _, at, length) in one.OrderByDescending(m => m.At)) item = item with { Text = item.Text.Remove(at, length).Insert(at, ReplaceBox.Text) };
                space = space.With(one.Key, item with { Height = Math.Max(item.Height, on.Key.Art.HeightFor(item)) });
            }
            e.SetSpace(on.Key, space);
        }
    }

    private void ReplaceLoose(NoteEditor e, List<(PlacedStamp Picture, int Piece, int At, int Length)> matches)
    {
        foreach (var on in matches.GroupBy(m => m.Picture).ToList())
        {
            var pieces = on.Key.Look.Pieces.ToList();
            foreach (var (_, piece, at, length) in on.OrderByDescending(m => m.At)) pieces[piece] = pieces[piece] with { Text = pieces[piece].Text.Remove(at, length).Insert(at, ReplaceBox.Text) };
            e.ChangeStamp(on.Key, l => l with { Pieces = pieces });
        }
    }

    private void ReplaceAll()
    {
        if (Writable is not { } e || MatchCount == 0) return;
        int count = MatchCount;
        e.BeginChange();
        // From the end, so that the places of the others stay right
        for (int i = _matches.Count - 1; i >= 0; i--) new TextRange(_matches[i].Start, _matches[i].End).Text = ReplaceBox.Text;
        ReplaceBoxed(e, _boxed);
        ReplaceLoose(e, _loose);
        e.EndChange();
        foreach (var on in _stuck.GroupBy(m => m.Note).ToList())
            if (PostIts.ViewOf(on.Key)?.Box is { } box)
            {
                box.BeginChange();
                foreach (var (_, at, length) in on.Reverse()) { box.Select(at, length); box.SelectedText = ReplaceBox.Text; }
                box.EndChange();
            }
        _match = -1;
        FindAll();
        FindCount.Text = $"Replaced {count}";
    }
}
