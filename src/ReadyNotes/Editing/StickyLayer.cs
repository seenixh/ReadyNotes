using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

/// <summary>Lies over a note and shows its post-its, which scroll and grow with it. They are dragged about and written on here.</summary>
public sealed class StickyLayer : Canvas
{
    private readonly Dictionary<StuckNote, StickyView> _views = [];
    private readonly DispatcherTimer _scroll;
    private NoteEditor? _editor;
    private bool _placing;

    /// <summary>Where the mouse is within something. The tests have one of their own.</summary>
    internal Func<UIElement, Point> MouseAt = Mouse.GetPosition;

    // What is held with the mouse
    private StickyView? _held;
    private bool _sizing, _moving;
    private Point _pressedAt, _from;
    private Size _sizeBefore;

    public StickyLayer()
    {
        ClipToBounds = true; // and no background, so between the post-its the mouse reaches the note
        _scroll = new DispatcherTimer(DispatcherPriority.Input, Dispatcher) { Interval = TimeSpan.FromMilliseconds(30) };
        _scroll.Tick += (_, _) => ScrollAtEdge();
    }

    /// <summary>The button was pressed that adds a post-it to the text.</summary>
    public event Action<StuckNote>? TakeIn;
    /// <summary>The button was pressed that puts one on the desktop, or it was dragged out of the window: with its upper left corner there on the screen, or where it is now.</summary>
    public event Action<StuckNote, Point?>? PulledOff;
    /// <summary>Says when there is a reminder about a post-it.</summary>
    public Func<StuckNote, DateTime?>? DueOf { get; set; }
    /// <summary>A menu is wanted for a post-it: at the mouse, or below the button.</summary>
    public event Action<StickyView, UIElement?>? MenuWanted;

    /// <summary>The note whose post-its are shown.</summary>
    public NoteEditor? Editor
    {
        get => _editor;
        set
        {
            if (_editor == value) return;
            LetGo(false);
            if (_editor != null) { _editor.StickiesChanged -= Fill; _editor.StickyEdited -= Place; _editor.LayoutUpdated -= Place; }
            Children.Clear();
            _views.Clear();
            _editor = value;
            if (_editor == null) return;
            _editor.StickiesChanged += Fill;
            _editor.StickyEdited += Place;
            _editor.LayoutUpdated += Place;
            Fill();
        }
    }

    // Those on the desktop aren't here. A note that is only read, from the archive for example, has none there.
    private bool IsHere(StuckNote s) => s.Desk == null || _editor is { IsReadOnly: true };

    public IEnumerable<StickyView> Views => _editor?.Stickies.Where(IsHere).Select(s => _views[s]) ?? [];
    public StickyView? ViewOf(StuckNote s) => _views.GetValueOrDefault(s);
    /// <summary>The post-it that is being written on.</summary>
    public StickyView? Focused => _views.Values.FirstOrDefault(v => v.Box.IsKeyboardFocusWithin);
    /// <summary>Whether one is being carried.</summary>
    public bool IsMoving => _moving;

    // ---- Showing them -------------------------------------------------------------------------------------------------

    private void Fill()
    {
        if (_editor is not { } e) return;
        foreach (var (note, view) in _views.Where(v => !IsHere(v.Key) || !e.Stickies.Contains(v.Key)).ToList())
        {
            if (_held == view) LetGo(false);
            // The note is written in again, not nothing at all
            if (view.Box.IsKeyboardFocusWithin) e.Focus();
            Children.Remove(view);
            _views.Remove(note);
        }
        for (int i = 0; i < e.Stickies.Count; i++)
        {
            var note = e.Stickies[i];
            if (!IsHere(note)) continue;
            if (!_views.TryGetValue(note, out var view)) _views[note] = view = Make(note, e);
            SetZIndex(view, i);
            view.ShowColor();
        }
        Dress();
        Place();
    }

    private StickyView Make(StuckNote note, NoteEditor e)
    {
        var view = new StickyView(note, (Style)FindResource("StickyText"), (Style)FindResource("StickyButton"), (Brush)FindResource("Sticky.Dim"), e.IsReadOnly) { Visibility = Visibility.Hidden };
        view.Box.TextChanged += (_, _) => e.Say(note, view.Box.Text);
        view.TakeIn.Click += (_, a) => { a.Handled = true; TakeIn?.Invoke(note); };
        view.Across.Click += (_, a) => { a.Handled = true; PulledOff?.Invoke(note, null); };
        view.More.Click += (_, a) => { a.Handled = true; MenuWanted?.Invoke(view, view.More); };
        view.ContextMenuOpening += (_, a) => { a.Handled = true; MenuWanted?.Invoke(view, null); };
        view.PreviewKeyDown += (_, a) => { if (a.Key == Key.Escape && _held == null) { e.Focus(); a.Handled = true; } };
        view.ShowFont(e.Look);
        view.ShowDue(DueOf?.Invoke(note));
        Children.Add(view);
        return view;
    }

    /// <summary>Reminders were set or taken away.</summary>
    public void ShowDues() { foreach (var (note, view) in _views) view.ShowDue(DueOf?.Invoke(note)); }

    /// <summary>Gives the post-its the font of the note, and spell check when that is on.</summary>
    public void Dress()
    {
        if (_editor is not { } e) return;
        foreach (var view in _views.Values)
        {
            view.ShowFont(e.Look);
            bool spell = e.SpellCheck.IsEnabled && !e.IsReadOnly;
            if (view.Box.SpellCheck.IsEnabled == spell) continue;
            view.Box.SpellCheck.IsEnabled = spell;
            if (spell) SpellChecked?.Invoke(view.Box);
        }
    }

    /// <summary>A post-it has a spell checker now, which doesn't know the user's own words yet.</summary>
    public event Action<TextBox>? SpellChecked;

    private void Place(object? sender, EventArgs e) => Place();
    private void Place(bool words) { if (!words) Place(); }

    // After each layout of the note, before it is drawn: so they never lag behind it
    private void Place()
    {
        if (_placing || _views.Count == 0 || _editor is not { IsLoaded: true, IsVisible: true } e) return;
        _placing = true;
        try
        {
            var view = e.View;
            if (Clip is not RectangleGeometry clip || clip.Rect != view) Clip = new RectangleGeometry(view);
            foreach (var one in _views.Values)
            {
                if (one == _held) continue;
                if (e.BoxOf(one.Note) is not { } box) { if (one.Visibility == Visibility.Visible) one.Visibility = Visibility.Hidden; continue; }
                one.PutAt(box, e.Zoom);
                if (one.Visibility != Visibility.Visible) one.Visibility = Visibility.Visible;
            }
        }
        finally { _placing = false; }
    }

    /// <summary>Scrolls the note until a post-it can be seen, and puts it on top of the others.</summary>
    public void Reveal(StuckNote s)
    {
        if (_editor is not { } e) return;
        e.UpdateLayout();
        e.BringToFront(s);
        var view = e.View;
        if (e.BoxOf(s) is not { } box) return;
        if (box.Top < 0 || box.Bottom > view.Bottom) e.ScrollToVerticalOffset(e.VerticalOffset + (box.Top - Math.Max(10, (view.Height - box.Height) / 3)) / e.Zoom);
        if (box.Left < view.Left || box.Right > view.Right) e.ScrollToHorizontalOffset(e.HorizontalOffset + (box.Left - view.Left - 20) / e.Zoom);
        e.UpdateLayout();
        Place();
    }

    /// <summary>Starts writing on a post-it.</summary>
    public void Write(StuckNote s)
    {
        if (ViewOf(s) is not { } view) return;
        UpdateLayout();
        view.Box.Focus();
        view.Box.CaretIndex = view.Box.Text.Length;
    }

    // ---- The mouse ----------------------------------------------------------------------------------------------------

    private StickyView? ViewAt(object source)
    {
        for (var e = source as DependencyObject; e != null && e != this; e = e is Visual ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e)) if (e is StickyView v) return v;
        return null;
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDown(e);
        if (_held != null || _editor is not { } editor || ViewAt(e.OriginalSource) is not { } view) return;
        if (view.TakesMouse((DependencyObject)e.OriginalSource)) return;
        if (e.ChangedButton != MouseButton.Left || editor.IsReadOnly) return;
        editor.BringToFront(view.Note);
        _sizing = view.Grip.IsMouseOver;
        (_held, _moving, _pressedAt, _from, _sizeBefore) = (view, false, MouseAt(this), view.Corner, new Size(view.Width, view.Height));
        e.Handled = true; // it isn't written on yet: that is for when the button is let go of without moving it
        if (!CaptureMouse()) _held = null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_held == null || _editor is not { } editor) return;
        if (e.LeftButton != MouseButtonState.Pressed) { Finish(); return; } // on a quick click this comes before the button is said to be up
        var at = MouseAt(this);
        if (!_moving)
        {
            if (Math.Abs(at.X - _pressedAt.X) < 4 && Math.Abs(at.Y - _pressedAt.Y) < 4) return;
            _moving = true;
            if (!_sizing) { _held.Lift(true); _scroll.Start(); }
            Cursor = _sizing ? Cursors.SizeNWSE : Cursors.SizeAll;
        }
        if (_sizing)
        {
            var view = editor.View;
            double zoom = editor.Zoom;
            _held.Width = Math.Clamp(_sizeBefore.Width + (at.X - _pressedAt.X) / zoom, Sticky.LeastWidth, Math.Max(Sticky.LeastWidth, (view.Right - _from.X) / zoom));
            _held.Height = Math.Clamp(_sizeBefore.Height + (at.Y - _pressedAt.Y) / zoom, Sticky.LeastHeight, Math.Max(Sticky.LeastHeight, (view.Bottom - _from.Y) / zoom));
        }
        else Carry(at);
    }

    // Dragged out of the window it comes off the note
    private bool LeavesWindow()
    {
        if (PulledOff == null || Window.GetWindow(this) is not { } window || _held is not { } held) return false;
        var at = MouseAt(window);
        if (at.X > -12 && at.Y > -12 && at.X < window.ActualWidth && at.Y < window.ActualHeight) return false;
        var (note, grip) = (held.Note, _pressedAt - _from);
        LetGo(false);
        // The mouse still holds it at the same spot of the paper
        PulledOff(note, new Point(at.X - grip.X, at.Y - grip.Y));
        return true;
    }

    private void Carry(Point at)
    {
        if (LeavesWindow()) return;
        var view = _editor!.View;
        double width = _held!.Width * _editor.Zoom, height = _held.Height * _editor.Zoom;
        // All of it stays on what can be seen of the note
        _held.MoveTo(new Point(Math.Max(view.Left, Math.Min(_from.X + at.X - _pressedAt.X, view.Right - width)), Math.Max(0, Math.Min(_from.Y + at.Y - _pressedAt.Y, view.Bottom - height))));
    }

    // Held at the upper or lower edge, the note goes on under it
    private void ScrollAtEdge()
    {
        if (_held == null || !_moving || _editor is not { } e) { _scroll.Stop(); return; }
        double y = MouseAt(this).Y, edge = 26, down = e.View.Bottom;
        double by = y < edge ? -Math.Min(26, 3 + (edge - y) / 2) : y > down - edge ? Math.Min(26, 3 + (y - down + edge) / 2) : 0;
        if (by != 0) e.ScrollToVerticalOffset(e.VerticalOffset + by / e.Zoom);
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonUp(e);
        if (_held == null) return;
        e.Handled = true;
        Finish();
    }

    private void Finish()
    {
        if (_held is not { } view) return;
        bool moved = _moving, sized = _sizing;
        var at = MouseAt(view.Box);
        LetGo(true);
        if (moved || sized) return;
        // Only clicked: now it is written on, where it was clicked
        view.Box.Focus();
        int index = view.Box.GetCharacterIndexFromPoint(at, true);
        if (at.Y < 0 || index < 0) { view.Box.CaretIndex = view.Box.Text.Length; return; }
        var side = view.Box.GetRectFromCharacterIndex(index, true);
        view.Box.CaretIndex = Math.Min(view.Box.Text.Length, index + (at.X > (view.Box.GetRectFromCharacterIndex(index).X + side.X) / 2 && side.Y <= at.Y ? 1 : 0));
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (e.OriginalSource == this) LetGo(true); // taken away by Windows: it lands where it is
    }

    /// <summary>Puts down what is held: where it is now, or back where it was.</summary>
    public void LetGo(bool here)
    {
        if (_held is not { } view) return;
        bool moved = _moving, sized = _sizing;
        (_held, _moving, _sizing) = (null, false, false);
        _scroll.Stop();
        Cursor = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (moved && !sized) view.Lift(false);
        if (moved && here && _editor is { } e)
        {
            if (sized) e.SetSize(view.Note, new Size(view.Width, view.Height));
            else e.Stick(view.Note, view.Corner);
        }
        Place();
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        if (_editor is not { } editor || ViewAt(e.OriginalSource) is not { } view) return;
        bool zooms = Keyboard.Modifiers == ModifierKeys.Control;
        // A post-it with more on it than it shows scrolls itself, and at its end the note goes on
        if (!zooms && view.Box.ExtentHeight > view.Box.ViewportHeight + 1 && (e.Delta > 0 ? view.Box.VerticalOffset > 0 : view.Box.VerticalOffset < view.Box.ExtentHeight - view.Box.ViewportHeight - 0.5)) return;
        e.Handled = true;
        editor.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = zooms ? PreviewMouseWheelEvent : MouseWheelEvent });
    }
}
