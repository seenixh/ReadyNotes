using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

/// <summary>
/// Lies over a note, above its picture spaces and post-its, and shows the stickers on its text. While a sticker is being
/// stamped every click on the note puts one there. After that a click on one picks it, to move, resize, turn or delete it.
/// Pictures that were detached from their picture space are among them. Held over another picture for a moment, one of these
/// goes into its picture space.
/// </summary>
public sealed class StickerLayer : Canvas
{
    private enum Hold { None, Press, Move, Size, Turn }

    private const double Grip = 9, TurnAway = 24;
    // The next sticker is as large as the last one was made
    private static double _size = 0.72;

    private readonly DispatcherTimer _scroll;
    private readonly Border _hint;
    private readonly Image _hintPicture = new() { Height = 24, Margin = new Thickness(2, 0, 9, 0) };
    private NoteEditor? _editor;
    private List<(PlacedStamp Stamp, Rect Box)> _seen = [];
    private (Rect View, Rect Keep) _around;
    private Sticker? _stamping;
    private Point? _over; // where the next one shows
    private string? _picked;

    // What is held with the mouse
    private Hold _hold;
    private Point _pressed;
    private int _gripX, _gripY;
    private (Rect Box, double Angle) _from, _now;

    // What a detached picture is over while it is moved, and whether it goes in there when it is let go of
    private readonly DispatcherTimer _hover;
    private readonly Border _prompt;
    private readonly TextBlock _promptWords = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
    private readonly ScaleTransform _promptBar = new(0, 1);
    private (SpaceView? Space, PlacedStamp? Stamp) _below;
    private bool _merges;
    private Point _hoverFrom;

    // The pictures that were read for drawing, and what draws them
    private readonly Dictionary<string, BitmapSource?> _pictures = [];
    private readonly Dictionary<string, SpaceArt> _art = [];
    private FontFamily? _font;

    /// <summary>Where the mouse is within something, and which keys are held. The tests have their own.</summary>
    internal Func<UIElement, Point> MouseAt = Mouse.GetPosition;
    internal Func<ModifierKeys> Held = () => Keyboard.Modifiers;
    internal Func<bool> IsDown = () => Mouse.LeftButton == MouseButtonState.Pressed;

    public StickerLayer()
    {
        ClipToBounds = true; // and no background: beside the stickers the mouse reaches the note
        Focusable = true;
        FocusVisualStyle = null;
        AutomationProperties.SetName(this, "Stickers and detached pictures");
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        SetResourceReference(InkProperty, "Note.Text");
        _scroll = new DispatcherTimer(DispatcherPriority.Input, Dispatcher) { Interval = TimeSpan.FromMilliseconds(30) };
        _scroll.Tick += (_, _) => ScrollAtEdge();
        _hover = new DispatcherTimer(DispatcherPriority.Input, Dispatcher) { Interval = HoverTime };
        _hover.Tick += (_, _) => WillMerge();
        Children.Add(_hint = Hint());
        Children.Add(_prompt = Prompt());
        foreach (var (command, does, can) in new (RoutedUICommand, Action, Func<bool>)[]
        {
            (ApplicationCommands.Undo, () => _editor?.Undo(), () => _editor?.CanUndo == true), (ApplicationCommands.Redo, () => _editor?.Redo(), () => _editor?.CanRedo == true),
            (ApplicationCommands.Delete, Delete, () => Picked != null),
            (ApplicationCommands.Copy, Copy, () => Picked is { Look.IsPicture: true }), (ApplicationCommands.Cut, () => { Copy(); Delete(); }, () => Picked is { Look.IsPicture: true }),
            (ApplicationCommands.Paste, () => { _editor?.Focus(); ApplicationCommands.Paste.Execute(null, _editor); }, () => Picked is { Look.IsPicture: true }),
        })
            CommandBindings.Add(new CommandBinding(command, (_, e) => { e.Handled = true; does(); }, (_, e) => { e.CanExecute = can(); e.Handled = true; }));
    }

    /// <summary>Stamping began or ended, or another sticker is picked.</summary>
    public event Action? Changed;
    /// <summary>The right button was pressed on the picked sticker.</summary>
    public event Action? MenuWanted;
    /// <summary>Another sticker is wanted for stamping: the list of them is to be shown at this button.</summary>
    public event Action<UIElement>? OtherWanted;
    /// <summary>A detached picture went into this picture space, as this piece of it.</summary>
    internal event Action<SpaceView, int>? Merged;
    /// <summary>What on this layer is left to the toolbar of a picture space below it.</summary>
    internal Func<Rect>? KeepsOut { get; set; }

    /// <summary>The note whose stickers are shown.</summary>
    public NoteEditor? Editor
    {
        get => _editor;
        set
        {
            if (_editor == value) return;
            Stop();
            Pick(null);
            if (_editor != null) { _editor.StampsChanged -= Follow; _editor.LayoutUpdated -= Place; _editor.GotKeyboardFocus -= WritesNote; }
            _editor = value;
            (_seen, _around) = ([], default);
            _pictures.Clear();
            _art.Clear();
            InvalidateVisual();
            if (_editor == null) return;
            _editor.StampsChanged += Follow;
            _editor.LayoutUpdated += Place;
            _editor.GotKeyboardFocus += WritesNote;
            Place();
        }
    }

    /// <summary>The sticker each click stamps now; null when none is being stamped.</summary>
    public Sticker? Stamping => _stamping;
    /// <summary>The sticker that is picked.</summary>
    public PlacedStamp? Picked => _picked == null ? null : _editor?.Stamps.FirstOrDefault(s => s.Id == _picked);
    public bool IsHolding => _hold is not (Hold.None or Hold.Press);

    private void Say() { InvalidateVisual(); Changed?.Invoke(); }

    // ---- Showing them -------------------------------------------------------------------------------------------------

    private void Follow()
    {
        if (_hold != Hold.None) LetGo(false);
        if (_picked != null && Picked == null) _picked = null;
        Place();
        Say();
    }

    private void Place(object? sender, EventArgs e) => Place();

    // After each layout of the note, before it is drawn: so they never lag behind it
    private void Place()
    {
        if (_editor is not { IsLoaded: true, IsVisible: true } e) return;
        var around = (e.View, KeepsOut?.Invoke() ?? Rect.Empty);
        var now = new List<(PlacedStamp, Rect)>(e.Stamps.Count);
        foreach (var s in e.Stamps) if (e.BoxOf(s) is { } box) now.Add((s, box));
        bool same = around == _around && now.Count == _seen.Count && now.SequenceEqual(_seen);
        if (same) return;
        if (around.View != _around.View) PlaceHint(around.View);
        (_seen, _around) = (now, around);
        InvalidateVisual();
    }

    private (Rect Box, double Angle)? BoxOf(PlacedStamp s)
    {
        if (s.Id == _picked && IsHolding) return _now;
        foreach (var (stamp, box) in _seen) if (stamp == s) return (box, s.Look.Angle);
        return null;
    }

    protected override void OnRender(DrawingContext d)
    {
        base.OnRender(d);
        if (_editor is not { } e || _around.View.IsEmpty) return;
        Geometry seen = new RectangleGeometry(_around.View);
        if (!_around.Keep.IsEmpty) seen = new CombinedGeometry(GeometryCombineMode.Exclude, seen, new RectangleGeometry(_around.Keep));
        d.PushClip(seen);
        foreach (var (stamp, box) in _seen)
        {
            var (now, angle) = BoxOf(stamp) ?? (box, stamp.Look.Angle);
            var look = stamp.Look with { Angle = angle };
            if (look.IsPicture) look.Draw(d, now, ArtOf(stamp)); // what lies on it can stand out from it
            else if (SpaceBounds(now, angle).IntersectsWith(_around.View)) look.Draw(d, now);
            foreach (int n in Found.All.Where(f => f.Id == stamp.Id && f.Piece < look.Pieces.Count).Select(f => f.Piece))
            {
                var piece = look.All(now)[n];
                d.PushTransform(new RotateTransform(piece.Angle, piece.Middle.X, piece.Middle.Y));
                if (TryFindResource(Found.Now == (stamp.Id, n) ? "Note.FoundNow" : "Note.Found") is Brush mark) d.DrawRoundedRectangle(mark, null, piece.Box, 3, 3);
                d.Pop();
            }
        }
        DrawBelow(d);
        if (Picked is { } picked && BoxOf(picked) is { } at) DrawGrips(d, at.Box, at.Angle);
        if (_stamping is { } next && _over is { } over)
        {
            d.PushOpacity(0.55);
            next.Draw(d, NextAt(e, next, over));
            d.Pop();
        }
        d.Pop();
    }

    public static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(StickerLayer), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((StickerLayer)d)._art.Clear()));
    /// <summary>The color of words on a picture that have none of their own.</summary>
    public Brush Ink { get => (Brush)GetValue(InkProperty); set => SetValue(InkProperty, value); }

    /// <summary>The text boxes on detached pictures in which the search found something, and the one it is at.</summary>
    internal (HashSet<(string Id, int Piece)> All, (string Id, int Piece)? Now) Found { get => _found; set { if (_found.Now == value.Now && _found.All.SetEquals(value.All)) return; _found = value; InvalidateVisual(); } }
    private (HashSet<(string Id, int Piece)> All, (string Id, int Piece)? Now) _found = ([], null);

    // One for each picture: it remembers what it blurred
    private SpaceArt ArtOf(PlacedStamp s)
    {
        var font = _editor!.Document.FontFamily;
        if (!font.Equals(_font)) { _art.Clear(); _font = font; }
        return _art.TryGetValue(s.Id, out var art) ? art : _art[s.Id] = new SpaceArt(Picture, Ink, font);
    }

    private BitmapSource? Picture(string id)
    {
        if (_pictures.TryGetValue(id, out var known)) return known;
        var picture = SpaceArt.Load(_editor?.PictureData(id));
        if (picture != null) _pictures[id] = picture; // one that is behind a password can come later
        return picture;
    }

    private static Rect SpaceBounds(Rect box, double angle) => new Stamp { Angle = angle }.In(box).Bounds;

    // In a picture space it goes just where the mouse is; elsewhere all of it stays on the paper
    private static Rect NextAt(NoteEditor e, Sticker next, Point at) => e.BoxFor(next, at, _size);

    private void DrawGrips(DrawingContext d, Rect box, double angle)
    {
        var accent = (Brush)FindResource("App.Accent");
        var line = new Pen(accent, 1.3);
        d.PushTransform(new RotateTransform(angle, box.X + box.Width / 2, box.Y + box.Height / 2));
        d.DrawRectangle(null, line, box);
        d.Pop();
        if (_hold is Hold.Move or Hold.Size) return;
        var turn = GripAt(box, angle, 0, 0);
        d.DrawLine(line, GripAt(box, angle, 0, -1), turn);
        d.DrawEllipse(Brushes.White, line, turn, 6, 6);
        var way = new StreamGeometry();
        using (var c = way.Open()) { c.BeginFigure(turn + new Vector(2.6, -1.2), false, false); c.ArcTo(turn + new Vector(1.6, 2.3), new Size(2.9, 2.9), 0, true, SweepDirection.Counterclockwise, true, false); }
        d.DrawGeometry(null, new Pen(accent, 1.1), way);
        if (_hold == Hold.Turn) return;
        foreach (var (x, y) in Corners)
        {
            var at = GripAt(box, angle, x, y);
            d.DrawRoundedRectangle(Brushes.White, line, new Rect(at.X - Grip / 2, at.Y - Grip / 2, Grip, Grip), 2, 2);
        }
    }

    private static readonly (int X, int Y)[] Corners = [(-1, -1), (1, -1), (1, 1), (-1, 1)];

    // At a corner or side of the box; at 0, 0 the round one that turns it, which goes below it when there is no room above
    private Point GripAt(Rect box, double angle, int x, int y)
    {
        var middle = new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
        var turn = new RotateTransform(angle, middle.X, middle.Y);
        if (x != 0 || y != 0) return turn.Transform(new Point(middle.X + x * box.Width / 2, middle.Y + y * box.Height / 2));
        var above = turn.Transform(new Point(middle.X, box.Top - TurnAway));
        if (Rect.Inflate(_around.View, -7, -7) is { IsEmpty: false } room && !room.Contains(above) && turn.Transform(new Point(middle.X, box.Bottom + TurnAway)) is var below && room.Contains(below)) return below;
        return above;
    }

    // ---- Stamping -----------------------------------------------------------------------------------------------------

    /// <summary>From now on each click on the note stamps this sticker, until <see cref="Stop"/>.</summary>
    public void Stamp(Sticker sticker)
    {
        if (_editor is not { IsReadOnly: false }) return;
        LetGo(false);
        _picked = null;
        _stamping = sticker;
        var picture = new DrawingImage(sticker.Drawing);
        picture.Freeze();
        _hintPicture.Source = picture;
        _hint.Visibility = Visibility.Visible;
        Cursor = Cursors.Cross;
        PlaceHint(_around.View);
        Say();
    }

    /// <summary>Clicks are for the note again.</summary>
    public void Stop()
    {
        if (_stamping == null) return;
        (_stamping, _over) = (null, null);
        _hint.Visibility = Visibility.Collapsed;
        Cursor = null;
        Say();
    }

    private void StampAt(Point at)
    {
        if (_stamping is not { } next || _editor is not { } e) return;
        e.Stamp(next.Name, at, _size);
        _over = at;
        InvalidateVisual();
    }

    /// <summary>The next sticker gets the size of this one.</summary>
    internal static void KeepSize(string name, double height) { if (Stickers.Of(name) is { } sticker) _size = Math.Clamp(height / sticker.Size.Height, 0.12, 8); }

    private Border Hint()
    {
        var words = new TextBlock { Text = "Click anywhere in the note to stamp it, as often as you like.", TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 };
        words.SetResourceReference(TextBlock.ForegroundProperty, "App.Text");
        Button Make(string text, string says, Action<Button> does)
        {
            var b = new Button { Content = text, ToolTip = says, Focusable = false, Height = 27, Padding = new Thickness(9, 2, 9, 2), Margin = new Thickness(5, 0, 0, 0) };
            AutomationProperties.SetName(b, says);
            b.SetResourceReference(StyleProperty, "Flat");
            b.Click += (_, e) => { e.Handled = true; does(b); };
            DockPanel.SetDock(b, Dock.Right);
            return b;
        }
        var row = new DockPanel();
        row.Children.Add(Make("Done", "Done stamping (Esc)", _ => Stop()));
        row.Children.Add(Make("Another", "Pick another sticker", b => OtherWanted?.Invoke(b)));
        DockPanel.SetDock(_hintPicture, Dock.Left);
        row.Children.Add(_hintPicture);
        row.Children.Add(words);
        var hint = new Border
        {
            Child = row, Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(8, 4, 5, 4), Cursor = Cursors.Arrow,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 9, ShadowDepth = 1.5, Opacity = 0.25 },
        };
        hint.SetResourceReference(Border.BackgroundProperty, "App.TabNow");
        hint.SetResourceReference(Border.BorderBrushProperty, "App.Line");
        AutomationProperties.SetName(hint, "Stamping stickers");
        // Clicks between its buttons aren't for the note below
        hint.MouseDown += (_, e) => e.Handled = true;
        hint.MouseUp += (_, e) => e.Handled = true;
        hint.MouseEnter += (_, _) => Hover(null);
        hint.SizeChanged += (_, _) => PlaceHint(_around.View);
        return hint;
    }

    /// <summary>What tells how to stamp, at the lower edge of the note.</summary>
    internal FrameworkElement HintBar => _hint;

    private void PlaceHint(Rect view)
    {
        if (_hint is not { Visibility: Visibility.Visible } || view.IsEmpty || view.Width < 20) return;
        _hint.MaxWidth = Math.Max(120, view.Width - 16);
        if (!_hint.IsMeasureValid) _hint.Measure(new Size(_hint.MaxWidth, double.PositiveInfinity));
        double wide = Math.Max(_hint.ActualWidth, _hint.DesiredSize.Width), high = Math.Max(_hint.ActualHeight, _hint.DesiredSize.Height);
        SetLeft(_hint, Math.Round(Math.Max(view.Left + 4, view.Left + (view.Width - wide) / 2)));
        SetTop(_hint, Math.Round(Math.Max(4, view.Bottom - high - 12)));
    }

    // ---- The mouse ----------------------------------------------------------------------------------------------------

    protected override HitTestResult? HitTestCore(PointHitTestParameters p)
    {
        var at = p.HitPoint;
        bool mine = _hold != Hold.None || _around.View.Contains(at) && !_around.Keep.Contains(at) && (_stamping != null || _editor is { IsReadOnly: false } && (GripUnder(at).What != Hold.None || StampUnder(at) != null));
        return mine ? new PointHitTestResult(this, at) : null;
    }

    private PlacedStamp? StampUnder(Point at)
    {
        for (int i = _seen.Count - 1; i >= 0; i--)
        {
            var (stamp, box) = _seen[i];
            var item = stamp.Look.In(box);
            if (box.Contains(item.Inside(at))) return stamp;
        }
        return null;
    }

    private (Hold What, int X, int Y) GripUnder(Point at)
    {
        if (Picked is not { } s || BoxOf(s) is not { } now) return default;
        if ((GripAt(now.Box, now.Angle, 0, 0) - at).Length <= 10) return (Hold.Turn, 0, 0);
        foreach (var (x, y) in Corners) if ((GripAt(now.Box, now.Angle, x, y) - at).Length <= 8) return (Hold.Size, x, y);
        return default;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.Handled || e.OriginalSource != this || _editor == null) return;
        e.Handled = true;
        Down(MouseAt(this));
        if (_hold != Hold.None && !CaptureMouse()) LetGo(false);
    }

    internal void Down(Point at)
    {
        if (_stamping != null) { StampAt(at); return; }
        var (what, x, y) = GripUnder(at);
        if (what == Hold.None)
        {
            if (StampUnder(at) is not { } under) return;
            Pick(under);
            what = Hold.Press;
        }
        if (Picked is not { } s || BoxOf(s) is not { } now) return;
        (_pressed, _gripX, _gripY, _from, _now) = (at, x, y, now, now);
        _hold = what;
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var at = MouseAt(this);
        if (_stamping != null) { Hover(e.OriginalSource == this ? at : null); return; }
        if (_hold == Hold.None) { if (e.OriginalSource == this) ShowCursor(at); return; }
        if (!IsDown()) { LetGo(true); return; } // on a quick click this comes before the button is said to be up
        Drag(at);
    }

    private void Hover(Point? at)
    {
        if (_stamping == null || at == _over) return;
        _over = at;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); Hover(null); }

    private void ShowCursor(Point at)
    {
        var (what, x, y) = GripUnder(at);
        if (what != Hold.Size) { Cursor = what == Hold.Turn ? Cursors.Hand : Cursors.SizeAll; return; }
        // The arrows point along the way the corner goes, also when the sticker is turned
        double way = Math.Atan2(y, x) * 180 / Math.PI + (Picked?.Look.Angle ?? 0);
        Cursor = (((int)Math.Round(way / 45) % 4 + 4) % 4) switch { 0 => Cursors.SizeWE, 1 => Cursors.SizeNWSE, 2 => Cursors.SizeNS, _ => Cursors.SizeNESW };
    }

    internal void Drag(Point at)
    {
        if (_hold == Hold.None || _editor is not { } e || Picked is not { } s) return;
        var way = at - _pressed;
        if (_hold == Hold.Press)
        {
            if (Math.Abs(way.X) < 4 && Math.Abs(way.Y) < 4) return;
            _hold = Hold.Move;
            _scroll.Start();
        }
        bool shift = (Held() & ModifierKeys.Shift) != 0;
        var box = _from.Box;
        var middle = new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
        switch (_hold)
        {
            case Hold.Move:
                if (shift) way = Math.Abs(way.X) > Math.Abs(way.Y) ? new Vector(way.X, 0) : new Vector(0, way.Y);
                // Its middle stays on what can be seen of the note
                var view = e.View;
                box.Offset(Math.Clamp(middle.X + way.X, view.Left, Math.Max(view.Left, view.Right)) - middle.X, Math.Clamp(middle.Y + way.Y, view.Top, Math.Max(view.Top, view.Bottom)) - middle.Y);
                _now = (box, _from.Angle);
                LookBelow(at);
                break;
            case Hold.Size:
                // The corner across stays where it is, and it keeps its shape
                var fixedAt = GripAt(box, _from.Angle, -_gripX, -_gripY);
                Vector before = GripAt(box, _from.Angle, _gripX, _gripY) - fixedAt, now = before + way;
                double by = Math.Clamp(now * before / before.LengthSquared, Documents.Stamp.Least * e.Zoom / Math.Min(box.Width, box.Height), Math.Max(1, Math.Min(Documents.Stamp.Most * e.Zoom, Math.Max(80, e.View.Width)) / Math.Max(box.Width, box.Height)));
                var half = fixedAt + before * by / 2;
                _now = (new Rect(half.X - box.Width * by / 2, half.Y - box.Height * by / 2, box.Width * by, box.Height * by), _from.Angle);
                break;
            case Hold.Turn:
                double angle = _from.Angle + Vector.AngleBetween(_pressed - middle, at - middle);
                angle = shift ? Math.Round(angle / 15) * 15 : Math.Round(angle / 90) * 90 is var straight && Math.Abs(angle - straight) < 4 ? straight : Math.Round(angle);
                _now = (box, SpaceItem.Norm(angle));
                break;
        }
        InvalidateVisual();
    }

    // Held at the upper or lower edge, the note goes on under it
    private void ScrollAtEdge()
    {
        if (_hold != Hold.Move || _editor is not { } e) { _scroll.Stop(); return; }
        LookBelow(MouseAt(this)); // the note may have moved on under it
        double y = MouseAt(this).Y, edge = 22, down = e.View.Bottom;
        double by = y < edge ? -Math.Min(26, 3 + (edge - y) / 2) : y > down - edge ? Math.Min(26, 3 + (y - down + edge) / 2) : 0;
        if (by != 0) e.ScrollToVerticalOffset(e.VerticalOffset + by / e.Zoom);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_hold == Hold.None) return;
        e.Handled = true;
        LetGo(true);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (e.OriginalSource == this) LetGo(true); // taken away by Windows: it lands where it is
    }

    /// <summary>Puts down what is held: where it is now, or back where it was.</summary>
    public void LetGo(bool here)
    {
        if (_hold == Hold.None) return;
        var (hold, now, from, into) = (_hold, _now, _from, _merges ? _below : default);
        _hold = Hold.None;
        LeaveBelow();
        _scroll.Stop();
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (here && now != from && Picked is { } s && _editor is { } e)
        {
            if (hold == Hold.Move && into != default && Merge(s, now.Box, into)) return;
            if (hold == Hold.Turn) e.ChangeStamp(s, l => l with { Angle = now.Angle });
            else e.PutStamp(s, now.Box);
            if (hold == Hold.Size && Picked is { } sized) KeepSize(sized.Look.Name, sized.Look.Height);
        }
        InvalidateVisual();
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        if (e.OriginalSource != this) return;
        e.Handled = true;
        if (_stamping == null && _hold == Hold.None && StampUnder(MouseAt(this)) is { } under) Pick(under);
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        if (e.OriginalSource != this) return;
        e.Handled = true;
        if (_hold != Hold.None) return;
        if (_stamping != null) Stop();
        else if (Picked != null) MenuWanted?.Invoke();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_editor is not { } editor) return;
        e.Handled = true;
        editor.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = Keyboard.Modifiers == ModifierKeys.Control ? PreviewMouseWheelEvent : MouseWheelEvent });
    }

    // ---- Over another picture -----------------------------------------------------------------------------------------

    /// <summary>How long a picture is held over another one before it goes in with it.</summary>
    internal static readonly TimeSpan HoverTime = TimeSpan.FromMilliseconds(900);
    internal const string HoverPrompt = "Hover to merge with picture space", ReleasePrompt = "Release to merge with picture space";

    /// <summary>What is said beside a picture that is held over another one.</summary>
    internal string? PromptNow => _prompt.Visibility == Visibility.Visible ? _promptWords.Text : null;

    private void LookBelow(Point at)
    {
        if (_hold != Hold.Move || _editor is not { } e || Picked is not { Look.IsPicture: true } s) return;
        var below = e.Below(s, _now.Box, _now.Angle, e.View.Contains(at) ? at : null);
        // Going on over it isn't hovering yet
        if (below != _below || !_merges && below != default && (at - _hoverFrom).Length > 14)
        {
            bool other = below != _below;
            _hover.Stop();
            (_below, _merges, _hoverFrom) = (below, false, at);
            _promptBar.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            if (below == default) { _prompt.Visibility = Visibility.Collapsed; InvalidateVisual(); return; }
            _hover.Start();
            _promptBar.BeginAnimation(ScaleTransform.ScaleXProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, HoverTime));
            _promptWords.Text = HoverPrompt;
            _prompt.Visibility = Visibility.Visible;
            if (other) InvalidateVisual();
        }
        if (below != default) PlacePrompt(at);
    }

    private void WillMerge()
    {
        _hover.Stop();
        if (_hold != Hold.Move || _below == default) return;
        _merges = true;
        _promptWords.Text = ReleasePrompt;
        InvalidateVisual();
    }

    private void LeaveBelow()
    {
        _hover.Stop();
        _promptBar.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _prompt.Visibility = Visibility.Collapsed;
        (_below, _merges) = (default, false);
    }

    private Border Prompt()
    {
        var bar = new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(0, 5, 0, 0), RenderTransform = _promptBar };
        bar.SetResourceReference(Border.BackgroundProperty, "App.Accent");
        _promptWords.SetResourceReference(TextBlock.ForegroundProperty, "App.Text");
        var prompt = new Border
        {
            Child = new StackPanel { Children = { _promptWords, bar } }, Visibility = Visibility.Collapsed, IsHitTestVisible = false, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), Padding = new Thickness(10, 6, 10, 7), MaxWidth = 260,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 9, ShadowDepth = 1.5, Opacity = 0.25 },
        };
        prompt.SetResourceReference(Border.BackgroundProperty, "App.TabNow");
        prompt.SetResourceReference(Border.BorderBrushProperty, "App.Accent");
        AutomationProperties.SetLiveSetting(_promptWords, AutomationLiveSetting.Polite);
        return prompt;
    }

    // Beside the mouse, where it can be read
    private void PlacePrompt(Point at)
    {
        var view = _around.View;
        if (view.IsEmpty) return;
        _prompt.Measure(new Size(_prompt.MaxWidth, double.PositiveInfinity));
        var size = _prompt.DesiredSize;
        double x = at.X + 16, y = at.Y + 20;
        if (y + size.Height > view.Bottom - 6) y = at.Y - size.Height - 12;
        SetLeft(_prompt, Math.Round(Math.Max(view.Left + 4, Math.Min(x, view.Right - size.Width - 6))));
        SetTop(_prompt, Math.Round(Math.Max(view.Top + 4, y)));
    }

    // The picture space or picture that it would go in with
    private void DrawBelow(DrawingContext d)
    {
        if (_below == default || _editor is not { } e) return;
        var accent = (Brush)FindResource("App.Accent");
        var line = new Pen(accent, _merges ? 2.5 : 1.3) { DashStyle = _merges ? DashStyles.Solid : DashStyles.Dash };
        Rect box;
        double angle = 0;
        if (_below.Stamp is { } stamp && BoxOf(stamp) is var (at, turned)) (box, angle) = (at, turned);
        else if (_below.Space is { IsVisible: true } space && space.IsDescendantOf(e)) box = Rect.Inflate(space.TransformToAncestor(e).TransformBounds(new Rect(space.RenderSize)), -2, -3);
        else return;
        d.PushTransform(new RotateTransform(angle, box.X + box.Width / 2, box.Y + box.Height / 2));
        if (_merges) { d.PushOpacity(0.14); d.DrawRectangle(accent, null, box); d.Pop(); }
        d.DrawRectangle(null, line, box);
        d.Pop();
    }

    // Into the picture space it is over, or with the other picture into a new one
    private bool Merge(PlacedStamp s, Rect box, (SpaceView? Space, PlacedStamp? Stamp) into)
    {
        if (_editor is not { } e) return false;
        var (view, at) = (into.Space, -1);
        if (view != null) at = e.MergeInto(view, s, box);
        else if (into.Stamp is { } under && e.BoxOf(under) is { } low && e.SpaceOf([(s, box), (under, low)]) is { } made) (view, at) = (made, 0);
        if (view == null || at < 0) return false;
        Merged?.Invoke(view, at);
        return true;
    }

    /// <summary>What the picked picture could go in with now.</summary>
    internal bool CanMerge => Picked is { Look.IsPicture: true } s && _editor is { } e && e.BoxOf(s) is { } box && e.Below(s, box, s.Look.Angle, null) != default;

    /// <summary>Puts the picked picture into the picture space it lies on, or with the picture it lies on into a new one.</summary>
    public void Merge() { if (Picked is { Look.IsPicture: true } s && _editor is { } e && e.BoxOf(s) is { } box && e.Below(s, box, s.Look.Angle, null) is var below && below != default) Merge(s, box, below); }

    /// <summary>Puts the picked picture into a picture space of its own, at its line.</summary>
    public void ToSpace() { if (Picked is { Look.IsPicture: true } s && _editor is { } e && e.BoxOf(s) is { } box && e.SpaceOf([(s, box)]) is { } made) Merged?.Invoke(made, 0); }

    // ---- The one that is picked ---------------------------------------------------------------------------------------

    /// <summary>Picks a sticker to do something with it, or with null none.</summary>
    public void Pick(PlacedStamp? s)
    {
        if (s != null && _editor is not { IsReadOnly: false }) return;
        if (_hold != Hold.None) LetGo(false);
        if (s != null) { Stop(); _picked = s.Id; Focus(); }
        else if (_picked == null) return;
        else _picked = null;
        Say();
    }

    private void WritesNote(object sender, KeyboardFocusChangedEventArgs e) { if (e.NewFocus == _editor) Pick(null); }

    /// <summary>Takes the picked sticker off the note. The text gets the keyboard back.</summary>
    public void Delete()
    {
        if (Picked is not { } s || _editor is not { } e) return;
        e.RemoveStamp(s);
        if (IsKeyboardFocusWithin) e.Focus();
    }

    /// <summary>Copies the picked picture with what lies on it.</summary>
    public void Copy() { if (Picked is { Look.IsPicture: true } s && _editor is { } e) SpaceLayer.Copy(e, s.Look.AsSpace().Space, own: true); }

    /// <summary>Gives the picked picture its own size back, upright, as far as the note is wide enough.</summary>
    public void Original()
    {
        if (Picked is not { Look.IsPicture: true } s || _editor is not { } e || e.PictureData(s.Look.Pieces[0].Id) is not { } data || e.ItemOf(data) is not { } own) return;
        var crop = s.Look.Pieces[0].Crop;
        double width = own.Width * crop.Across, height = own.Height * crop.Down;
        bool lies = Math.Abs(own.Angle) == 90;
        double by = Math.Min(1, Math.Min(Math.Max(80, e.View.Width / e.Zoom - 20) / (lies ? height : width), Documents.Stamp.Most / Math.Max(width, height)));
        Change(l => l with { X = l.X + (l.Width - width * by) / 2, Below = l.Below + (l.Height - height * by) / 2, Width = width * by, Height = height * by, Angle = own.Angle, FlipX = false, FlipY = false });
    }

    /// <summary>Stamps another one like the picked one, and picks that.</summary>
    public void Duplicate() { if (Picked is { } s && _editor?.CopyStamp(s) is { } made) Pick(made); }

    public void Change(Func<Stamp, Stamp> how) { if (Picked is { } s) _editor?.ChangeStamp(s, how); }

    /// <summary>Turned around as in a mirror, seen from how it lies on the note.</summary>
    public void Flip(bool across) => Change(l =>
    {
        var item = l.In(new Rect(0, 0, l.Width, l.Height));
        item = item.Mirrored(across, across ? item.Middle.X : item.Middle.Y);
        return l with { Angle = item.Angle, FlipX = item.FlipX, FlipY = item.FlipY };
    });

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Picked is not { } s || _editor is not { } editor) return;
        var held = Held();
        double step = (held & ModifierKeys.Shift) != 0 ? 10 : 1;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Escape: if (IsHolding) LetGo(false); else editor.Focus(); break;
            case Key.Back: Delete(); break; // Delete itself is a command
            case Key.Left: Nudge(-step, 0); break;
            case Key.Right: Nudge(step, 0); break;
            case Key.Up: Nudge(0, -step); break;
            case Key.Down: Nudge(0, step); break;
            case Key.D when held == ModifierKeys.Control: Duplicate(); break;
            case Key.OemCloseBrackets when held == ModifierKeys.Control: editor.LiftStamp(s, front: true); break;
            case Key.OemOpenBrackets when held == ModifierKeys.Control: editor.LiftStamp(s, front: false); break;
            case Key.Tab when (held & ModifierKeys.Control) == 0:
                int at = editor.Stamps.ToList().IndexOf(s), count = editor.Stamps.Count;
                Pick(editor.Stamps[(at + ((held & ModifierKeys.Shift) != 0 ? count - 1 : 1)) % count]);
                break;
            case Key.Apps: case Key.F10 when held == ModifierKeys.Shift: MenuWanted?.Invoke(); break;
            default: e.Handled = false; break;
        }
    }

    private void Nudge(double dx, double dy)
    {
        if (Picked is not { } s || _editor is not { } e || e.BoxOf(s) is not { } box) return;
        box.Offset(dx * e.Zoom, dy * e.Zoom);
        e.PutStamp(s, box);
        e.UpdateLayout();
    }
}
