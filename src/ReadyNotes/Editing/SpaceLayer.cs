using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

/// <summary>How new shapes and words look: like the last ones.</summary>
public sealed class SpaceLook
{
    public string? Color { get; set; } = "#E5484D";
    public string? Fill { get; set; }
    public double Thick { get; set; } = 3;
    public string? Ink { get; set; }
    public string? Paper { get; set; }
    public bool PaperPicked { get; set; }
    public double Size { get; set; } = 14;
    public bool Bold { get; set; }
    public string Marker { get; set; } = "#FFD600";
    public double Blur { get; set; } = 10;
}

/// <summary>
/// Lies over a note, below its post-its. The picture space that is worked in is under its hands here: what is in it is
/// picked, moved, turned and made larger, and shapes, words and blurred spots are added.
/// </summary>
public sealed partial class SpaceLayer : Canvas
{
    private enum Hold { None, Press, Move, Size, Turn, End, Crop, Frame, Make, Draw, Top, Bottom }

    private const double Grip = 9, TurnAway = 26;
    private static readonly SpaceLook Look = new();

    private readonly DispatcherTimer _scroll;
    private NoteEditor? _editor;
    private SpaceView? _view;
    private readonly List<int> _picked = [];
    private SpaceKind? _tool;
    private bool _cropping, _busy;
    private (Point At, double K, Rect View, double Width) _seen;

    // What is held with the mouse
    private Hold _hold;
    private Point _pressed, _pressedAt; // in the space, and in this layer
    private Space _from = new();
    private int _gripX, _gripY;
    private double _scrollFrom;
    private readonly List<Point> _way = [];
    private Rect? _frame;
    private readonly List<(Point From, Point To)> _guides = [];
    private string? _says; // beside the mouse: how far it is turned

    /// <summary>Where the mouse is within something, and which keys are held. The tests have their own.</summary>
    internal Func<UIElement, Point> MouseAt = Mouse.GetPosition;
    internal Func<ModifierKeys> Held = () => Keyboard.Modifiers;
    internal Func<bool> IsDown = () => Mouse.LeftButton == MouseButtonState.Pressed;

    public SpaceLayer()
    {
        ClipToBounds = true; // and no background: around the space the mouse reaches the note
        Focusable = true;
        FocusVisualStyle = null;
        _scroll = new DispatcherTimer(DispatcherPriority.Input, Dispatcher) { Interval = TimeSpan.FromMilliseconds(30) };
        _scroll.Tick += (_, _) => ScrollAtEdge();
        System.Windows.Automation.AutomationProperties.SetName(this, "Picture space");
        foreach (var (command, does, can) in new (RoutedUICommand, Action, Func<bool>)[]
        {
            (ApplicationCommands.Undo, () => _editor?.Undo(), () => _editor?.CanUndo == true), (ApplicationCommands.Redo, () => _editor?.Redo(), () => _editor?.CanRedo == true),
            (ApplicationCommands.Copy, Copy, () => _picked.Count > 0), (ApplicationCommands.Cut, () => { Copy(); Delete(); }, () => _picked.Count > 0), (ApplicationCommands.Paste, () => Paste(Clipboard.GetDataObject()), () => true),
            (ApplicationCommands.Delete, Delete, () => true), (ApplicationCommands.SelectAll, PickAll, () => true),
        })
            CommandBindings.Add(new CommandBinding(command, (_, e) => { e.Handled = true; does(); }, (_, e) => { if (_view == null || Writing != null) return; e.CanExecute = can(); e.Handled = true; }));
    }

    /// <summary>Another space or piece is worked with, or it looks different now.</summary>
    public event Action? Changed;
    /// <summary>The right button was pressed on a space.</summary>
    public event Action? MenuWanted;
    /// <summary>A picture was detached: it lies over the text now, like a sticker.</summary>
    internal event Action<PlacedStamp>? Detached;
    /// <summary>The bar with the tools, shown beside the space that is worked in.</summary>
    public FrameworkElement? Bar { get; private set; }

    public void Use(FrameworkElement bar)
    {
        Bar = bar;
        bar.Visibility = Visibility.Collapsed;
        SetZIndex(bar, 10);
        Children.Add(bar);
        bar.SizeChanged += (_, _) => PlaceBar();
    }

    /// <summary>The note whose picture spaces are worked in.</summary>
    public NoteEditor? Editor
    {
        get => _editor;
        set
        {
            if (_editor == value) return;
            Stop(false);
            if (_editor != null) { _editor.SpacePressed -= Pressed; _editor.SpaceWanted -= Wanted; _editor.LayoutUpdated -= Place; _editor.SpacesShifted -= Place; _editor.GotKeyboardFocus -= WritesNote; }
            _editor = value;
            if (_editor == null) return;
            _editor.SpacePressed += Pressed;
            _editor.SpaceWanted += Wanted;
            _editor.LayoutUpdated += Place;
            _editor.SpacesShifted += Place;
            _editor.GotKeyboardFocus += WritesNote;
        }
    }

    /// <summary>The space that is worked in.</summary>
    public SpaceView? View => _view;
    public bool IsActive => _view != null;
    /// <summary>Whether something is being dragged.</summary>
    public bool IsHolding => _hold is not (Hold.None or Hold.Press);
    internal Space Space => _view?.Space ?? new Space();
    public IReadOnlyList<int> PickedAt => _picked;
    public IEnumerable<SpaceItem> Picked => _view == null ? [] : _picked.Where(i => i < Space.Items.Count).Select(i => Space.Items[i]);
    /// <summary>The one piece that is picked, when it is only one.</summary>
    public SpaceItem? One => _picked.Count == 1 ? Picked.FirstOrDefault() : null;
    /// <summary>Whether what lies on a picture goes along when that is moved, turned or gets another size.</summary>
    public bool Carries { get; set; } = true;
    private Space Carried(Space from, Space next) => Carries ? from.CarryTo(next) : next;
    // What moves with what is picked
    private IEnumerable<int> Along(Space space) => Carries ? Enumerable.Range(0, space.Items.Count).Where(n => !_picked.Contains(n) && _picked.Contains(space.HostOf(n))) : [];
    /// <summary>What the mouse makes; null when it picks and moves.</summary>
    public SpaceKind? Tool { get => _tool; set { FinishWriting(); if (_view == null) return; Covers = false; _tool = value; if (value != null) { _picked.Clear(); _cropping = false; } Say(); Focus(); } }
    /// <summary>Whether the rectangles that are made are black, to hide what is below.</summary>
    public bool Covers { get; private set; }
    public void Cover() { Tool = SpaceKind.Box; Covers = _tool != null; Say(); }
    public bool Cropping { get => _cropping; set { FinishWriting(); _cropping = value && One is { Kind: SpaceKind.Picture }; _tool = null; Say(); Focus(); } }

    private void Say() { InvalidateVisual(); Changed?.Invoke(); }

    // ---- Which space ----------------------------------------------------------------------------------------------------

    private void Wanted(SpaceView view) { if (Start(view)) { _picked.Clear(); if (view.Space.Items.Count == 1) _picked.Add(0); Say(); } }

    /// <summary>Starts to work in a space. False when nothing can be changed there.</summary>
    public bool Start(SpaceView view)
    {
        if (_editor is not { IsReadOnly: false } e || view.Editor != e) return false;
        if (_view == view) { if (Writing == null) Focus(); return true; }
        Stop(false);
        _view = view;
        view.Other += Followed;
        // The text's caret goes beside it: undoing something in the space then doesn't scroll the note away
        double at = e.VerticalOffset, across = e.HorizontalOffset;
        if (view.Block is { } block) e.CaretPosition = block.ContentEnd;
        if (e.VerticalOffset != at) e.ScrollToVerticalOffset(at);
        if (e.HorizontalOffset != across) e.ScrollToHorizontalOffset(across);
        if (Bar != null) Bar.Visibility = Visibility.Visible;
        _seen = default;
        Place();
        Focus();
        Say();
        return true;
    }

    /// <summary>Done with the space. The text gets the keyboard back when this has it.</summary>
    public void Stop(bool toText = true)
    {
        if (_view is not { } view) return;
        LetGo(false);
        FinishWriting();
        bool had = IsKeyboardFocusWithin;
        view.Other -= Followed;
        (_view, _tool, _cropping) = (null, null, false);
        _picked.Clear();
        if (Bar != null) Bar.Visibility = Visibility.Collapsed;
        if (had && toText) _editor?.Focus();
        Say();
    }

    private void WritesNote(object sender, KeyboardFocusChangedEventArgs e) { if (e.NewFocus == _editor && !_busy) Stop(false); }

    // Undo, redo or another part of the app changed what is in it
    private void Followed()
    {
        if (_busy || _view is not { } view) return;
        if (Writing != null) FinishWriting(false);
        if (_hold != Hold.None) LetGo(false);
        _picked.RemoveAll(i => i >= view.Space.Items.Count);
        if (_cropping && One is not { Kind: SpaceKind.Picture }) _cropping = false;
        Say();
    }

    private void Place(object? sender, EventArgs e) => Place();

    // After each layout of the note: what is drawn here goes along with the space
    private void Place()
    {
        if (_view is not { } view || _editor is not { } e || _busy) return;
        if (view.Block is not { } block || !block.ContentStart.IsInSameDocument(e.Document.ContentStart) || e.IsReadOnly) { Stop(); return; }
        if (!e.IsVisible || PresentationSource.FromVisual(view) == null || !view.IsDescendantOf(e) || view.ActualWidth <= 0) return;
        Point at = view.TranslatePoint(new Point(0, SpaceArt.Edge), this), unit = view.TranslatePoint(new Point(1, SpaceArt.Edge), this);
        var now = (at, (unit.X - at.X) * view.Scale, e.View, view.ActualWidth);
        if (now == _seen) return;
        _seen = now;
        if (Clip is not RectangleGeometry clip || clip.Rect != e.View) Clip = new RectangleGeometry(e.View);
        InvalidateVisual();
        PlaceBox();
        PlaceBar();
    }

    private double K => _seen.K > 0 ? _seen.K : 1;
    private Point Out(Point p) => new(_seen.At.X + p.X * K, _seen.At.Y + p.Y * K);
    private Point In(Point p) => new((p.X - _seen.At.X) / K, (p.Y - _seen.At.Y) / K);
    /// <summary>The space in this layer, with the lines above and below it.</summary>
    internal Rect Whole
    {
        get
        {
            if (_view is not { } view) return Rect.Empty;
            double edge = SpaceArt.Edge * K / view.Scale;
            return new Rect(_seen.At.X, _seen.At.Y - edge, view.Room * K, view.Shown.Height * K + 2 * edge);
        }
    }

    // Above the space when there is room, else below it, else over its upper edge
    private void PlaceBar()
    {
        if (Bar is not { Visibility: Visibility.Visible } bar || _view == null || IsHolding) return;
        var (view, all) = (_seen.View, Whole);
        bar.MaxWidth = Math.Max(120, view.Width - 8);
        if (!bar.IsMeasureValid) bar.Measure(new Size(bar.MaxWidth, double.PositiveInfinity));
        double high = Math.Max(bar.ActualHeight, bar.DesiredSize.Height), wide = Math.Max(bar.ActualWidth, bar.DesiredSize.Width);
        double y = all.Top - high - 5 >= view.Top + 2 ? Math.Min(all.Top - high - 5, view.Bottom - high - 4) : all.Bottom + 6 + high <= view.Bottom ? Math.Max(all.Bottom + 6, view.Top + 4) : view.Top + 4;
        double x = Math.Max(view.Left + 4, Math.Min(all.Left, view.Right - wide - 4));
        SetLeft(bar, Math.Round(x));
        SetTop(bar, Math.Round(y));
    }

    // ---- Changing it ------------------------------------------------------------------------------------------------------

    /// <summary>Makes a change to the note. One step to undo.</summary>
    private void Commit(Space next, bool sameStep = false)
    {
        if (_view is not { } view || _editor is not { } e) return;
        // In a note that is narrower than the space everything keeps its size, and else no more width is asked for than is needed
        next = next with { Width = view.Scale < 1 ? Math.Max(view.Space.Width, 1) : Math.Clamp(next.Reach, 0, view.Room) };
        _busy = true;
        try
        {
            if (sameStep) TakeStepBack(view, e);
            e.SetSpace(view, next);
            view.Try(null);
        }
        finally { _busy = false; }
        e.UpdateLayout();
        Place();
        Say();
    }

    private void Change(Func<SpaceItem, SpaceItem> how) { if (Picked.Any()) Commit(Carried(Space, Settled(Space with { Items = [.. Space.Items.Select((i, n) => _picked.Contains(n) ? how(i) : i)] }))); }

    /// <summary>Everything where it can be seen: moved in from the sides, made smaller when it is too wide, and the space made higher when it needs that.</summary>
    private Space Settled(Space space, bool grows = true)
    {
        double room = _view!.Room, height = space.Height;
        var items = space.Items.Select((i, n) =>
        {
            if (!_picked.Contains(n)) return i;
            var b = i.Bounds;
            if (b.Width > room) { i = i.Scaled(room / b.Width, new Point(b.X + b.Width / 2, b.Y + b.Height / 2)); b = i.Bounds; }
            i = i.Moved(Math.Clamp(b.X, 0, Math.Max(0, room - b.Width)) - b.X, 0);
            double y = Math.Max(0, b.Height > space.Height ? 0 : Math.Min(b.Y, grows && b.Y < space.Height ? b.Y : space.Height - b.Height));
            i = i.Moved(0, y - b.Y);
            if (grows) height = Math.Max(height, Math.Ceiling(i.Bounds.Bottom - 0.01));
            return i;
        }).ToList();
        return space with { Items = items, Height = Math.Clamp(height, Space.LeastHeight, Space.MostHeight) };
    }

    private void Add(IReadOnlyList<SpaceItem> items, Space? to = null)
    {
        var space = to ?? Space;
        int from = space.Items.Count;
        _picked.Clear();
        _picked.AddRange(Enumerable.Range(from, items.Count));
        Commit(Settled(space with { Items = [.. space.Items, .. items] }));
    }

    /// <summary>Puts more pictures in the space.</summary>
    public void AddPictures(IEnumerable<byte[]> pictures)
    {
        if (_view is not { } view || _editor is not { } e) return;
        FinishWriting();
        _tool = null;
        var space = Space;
        int from = space.Items.Count;
        foreach (var data in pictures) if (e.ItemOf(data) is { } item) space = space.Adding(item, view.Room);
        if (space.Items.Count == from) return;
        _picked.Clear();
        _picked.AddRange(Enumerable.Range(from, space.Items.Count - from));
        Commit(space);
    }

    public void Pick(params int[] which)
    {
        FinishWriting();
        _picked.Clear();
        _picked.AddRange(which.Where(i => i >= 0 && i < Space.Items.Count).Distinct());
        _cropping = false;
        Say();
    }

    public void PickAll() { Tool = null; Pick([.. Enumerable.Range(0, Space.Items.Count)]); }

    /// <summary>Takes away what is picked. In an empty space it takes away the space.</summary>
    public void Delete()
    {
        if (_view is not { } view) return;
        if (_picked.Count == 0) { if (Space.Items.Count == 0) RemoveSpace(); return; }
        var left = Space.Items.Where((_, n) => !_picked.Contains(n)).ToList();
        _picked.Clear();
        _cropping = false;
        Commit(Space with { Items = left });
    }

    public void RemoveSpace()
    {
        if (_view is not { } view || _editor is not { } e) return;
        Stop();
        e.RemoveSpace(view);
        e.Focus();
    }

    /// <summary>Takes the picked pictures out of the space, to be moved anywhere in the note.</summary>
    public void Detach()
    {
        if (_view is not { } view || _editor is not { } e || !Picked.Any(i => i.Kind == SpaceKind.Picture)) return;
        FinishWriting();
        var which = _picked.ToList();
        Stop(false);
        if (e.Detach(view, which, Carries) is [.., var last]) Detached?.Invoke(last); else e.Focus();
    }

    public void Duplicate()
    {
        if (!Picked.Any() || _view is not { } view) return;
        var b = Around(Picked);
        double dx = b.Right + 16 <= view.Room ? 16 : b.Left >= 16 ? -16 : 0;
        Add([.. _picked.Order().Select(i => Space.Items[i].Moved(dx, 16))]);
    }

    private static Rect Around(IEnumerable<SpaceItem> items) => items.Select(i => i.Bounds).Aggregate(Rect.Union);

    /// <summary>Turns what is picked to the right, each piece about its own middle.</summary>
    public void Turn(double degrees) => Change(i => i.Turned(degrees, i.Middle));

    public void Flip(bool across)
    {
        if (!Picked.Any()) return;
        var b = Around(Picked);
        Change(i => i.Mirrored(across, across ? b.X + b.Width / 2 : b.Y + b.Height / 2));
    }

    /// <summary>1 up, -1 down, 2 to the very top, -2 to the bottom.</summary>
    public void Lift(int way)
    {
        if (!Picked.Any()) return;
        var order = Enumerable.Range(0, Space.Items.Count).ToList();
        var mine = _picked.Order().ToList();
        if (Math.Abs(way) == 2)
        {
            order.RemoveAll(mine.Contains);
            order.InsertRange(way > 0 ? order.Count : 0, mine);
        }
        else
            foreach (int i in way > 0 ? Enumerable.Reverse(mine) : mine)
            {
                int at = order.IndexOf(i), to = at + way;
                if (to < 0 || to >= order.Count || mine.Contains(order[to])) continue;
                (order[at], order[to]) = (order[to], order[at]);
            }
        _picked.Clear();
        _picked.AddRange(mine.Select(i => order.IndexOf(i)));
        Commit(Space with { Items = [.. order.Select(i => Space.Items[i])] });
    }

    /// <summary>-1 to the left or top, 0 to the middle, 1 to the right or bottom: of the space, or with several pieces of those.</summary>
    public void Align(bool across, int to)
    {
        if (!Picked.Any() || _view is not { } view) return;
        var all = _picked.Count > 1 ? Around(Picked) : new Rect(0, 0, view.Room, Space.Height);
        Change(i =>
        {
            var b = i.Bounds;
            return across ? i.Moved((to < 0 ? all.X : to > 0 ? all.Right - b.Width : all.X + (all.Width - b.Width) / 2) - b.X, 0)
                : i.Moved(0, (to < 0 ? all.Y : to > 0 ? all.Bottom - b.Height : all.Y + (all.Height - b.Height) / 2) - b.Y);
        });
    }

    /// <summary>Puts the pictures beside each other in rows, all of a row equally high.</summary>
    public void LineUp()
    {
        const double gap = 12;
        if (_view is not { } view) return;
        double room = view.Room, y = 0;
        var items = Space.Items.ToList();
        var pictures = Enumerable.Range(0, items.Count).Where(i => items[i].Kind == SpaceKind.Picture && (_picked.Count < 2 || _picked.Contains(i))).OrderBy(i => Math.Round(items[i].Bounds.Y / 40)).ThenBy(i => items[i].Bounds.X).ToList();
        if (pictures.Count < 2) return;
        double usual = Math.Min(260, pictures.Average(i => items[i].Bounds.Height));
        for (int from = 0; from < pictures.Count;)
        {
            int count = 0;
            double wide = 0;
            while (from + count < pictures.Count && (count == 0 || wide + gap * count + Wide(pictures[from + count]) <= room * 1.15)) wide += Wide(pictures[from + count++]);
            double by = Math.Min(1, (room - gap * (count - 1)) / wide), x = 0;
            foreach (int i in pictures.Skip(from).Take(count))
            {
                items[i] = items[i].Scaled(usual * by / items[i].Bounds.Height, default);
                items[i] = items[i].Moved(x - items[i].Bounds.X, y - items[i].Bounds.Y);
                x = items[i].Bounds.Right + gap;
            }
            y += usual * by + gap;
            from += count;
        }
        Commit(Carried(Space, Space with { Items = items, Height = Math.Max(Space.Height, Math.Ceiling(y - gap)) }));
        double Wide(int i) => items[i].Bounds.Width * usual / items[i].Bounds.Height;
    }

    /// <summary>Makes the space as high as what is in it.</summary>
    public void FitHeight()
    {
        if (Space.Items.Count == 0) return;
        var b = Around(Space.Items);
        Commit(Space with { Items = [.. Space.Items.Select(i => i.Moved(0, -b.Y))], Height = Math.Clamp(Math.Ceiling(b.Height), Space.LeastHeight, Space.MostHeight) });
    }

    /// <summary>Gives pictures their own size back, upright and whole.</summary>
    public void Original()
    {
        if (_view is not { } view) return;
        Change(i =>
        {
            if (i.Kind != SpaceKind.Picture || _editor?.PictureData(i.Id) is not { } data || _editor.ItemOf(data) is not { } own) return i with { Angle = 0, FlipX = false, FlipY = false };
            double by = Math.Min(1, view.Room / own.Bounds.Width);
            own = own.Scaled(by, default);
            return own with { X = i.Middle.X - own.Width / 2, Y = i.Middle.Y - own.Height / 2, Color = i.Color, Thick = i.Thick, Opacity = i.Opacity };
        });
    }

    /// <summary>Makes one picture of everything, with the blurred spots in it for good.</summary>
    public void Merge()
    {
        if (_view is not { } view || _editor is not { } e || Space.Items.Count == 0) return;
        FinishWriting();
        string Ink(SpaceItem i) => view.Art.InkOf(i, Space.Fill) is SolidColorBrush { Color: var c } ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : "#000000";
        // What can't be seen goes, and words without a color of their own keep the one they have here
        var all = Rect.Intersect(Around(Space.Items), new Rect(0, 0, view.Room, Space.Height));
        if (all.IsEmpty || all.Width < 1 || all.Height < 1) return;
        var items = Space.Items.Select(i => (i.Kind == SpaceKind.Text ? i with { Color = Ink(i) } : i).Moved(-all.X, -all.Y)).ToList();
        var flat = SpaceArt.Flat(new Space { Height = all.Height, Width = all.Width, Items = items }, new Pictures(e), all.Width, edges: false, 3, e.Look.Font);
        if (e.ItemOf(DocReader.Png(flat)) is not { } one) return;
        _picked.Clear();
        _picked.Add(0);
        Commit(Space with { Items = [one with { X = all.X, Y = all.Y, Width = all.Width, Height = all.Height }] });
    }

    public void SetHeight(double height) => Commit(Space.Resized(height, false));
    public void SetGround(string? color) => Commit(Space with { Fill = color });

    // ---- How it looks -----------------------------------------------------------------------------------------------------

    /// <summary>The color of lines and words: of what is picked, or else of what the tool makes.</summary>
    public string? ColorNow => Picked.FirstOrDefault() is { } p ? p.Color : _tool switch { SpaceKind.Text => Look.Ink, SpaceKind.Marker => Look.Marker, _ => Look.Color };
    public string? FillNow => Picked.FirstOrDefault(i => i.CanFill) is { } p ? p.Fill : _tool == SpaceKind.Text ? Look.Paper : Look.Fill;
    public double ThickNow => Picked.FirstOrDefault() is { } p ? p.Thick : _tool is SpaceKind.Blur or SpaceKind.Pixels ? Look.Blur : _tool == SpaceKind.Marker ? 16 : _tool == SpaceKind.Text ? 0 : Look.Thick;
    public double SizeNow => Picked.FirstOrDefault(i => i.Kind == SpaceKind.Text)?.Size ?? Look.Size;

    public void SetColor(string? color)
    {
        if (_tool == SpaceKind.Text || One is { Kind: SpaceKind.Text }) Look.Ink = color;
        else if (_tool == SpaceKind.Marker || One is { Kind: SpaceKind.Marker }) Look.Marker = color ?? Look.Marker;
        else if (color != null) Look.Color = color;
        // A line needs some color, and a picture that gets a color gets a frame
        Restyle(i => i.Hides || i.Kind == SpaceKind.Sticker || color == null && (i.IsLine || i.IsDrawn || i.Kind == SpaceKind.Step) ? i
            : i with { Color = color, Thick = i.Thick > 0 || i.Kind is SpaceKind.Text or SpaceKind.Step || color == null ? i.Thick : 3 });
    }

    public void SetFill(string? color)
    {
        if (_tool == SpaceKind.Text || One is { Kind: SpaceKind.Text }) (Look.Paper, Look.PaperPicked) = (color, true); else Look.Fill = color;
        // Something has to be seen of a shape
        Restyle(i => !i.CanFill ? i : i with { Fill = color, Color = color == null && i.Color == null && i.Kind != SpaceKind.Text ? Look.Color ?? "#E5484D" : i.Color, Thick = color == null && i.Thick <= 0 && i.Kind != SpaceKind.Text ? 3 : i.Thick });
    }

    public void SetThick(double thick)
    {
        if (_tool is SpaceKind.Blur or SpaceKind.Pixels || One is { Hides: true }) Look.Blur = Math.Max(2, thick);
        else if (_tool is not (SpaceKind.Text or SpaceKind.Marker) && One is not { Kind: SpaceKind.Text or SpaceKind.Marker or SpaceKind.Picture } && thick > 0) Look.Thick = thick;
        Restyle(i => i.KeepsShape || thick <= 0 && (i.IsLine || i.IsDrawn || i.Hides || i.Fill == null && i.Kind is not (SpaceKind.Picture or SpaceKind.Text)) ? i
            : i with { Thick = thick, Color = i.Color ?? (i.Hides || i.Kind == SpaceKind.Text || thick <= 0 ? null : Look.Color ?? "#E5484D") });
    }

    public void SetOpacity(double opacity) => Restyle(i => i with { Opacity = opacity });
    public void SetSize(double size) { Look.Size = size; Restyle(i => i.Kind == SpaceKind.Text ? i with { Size = size } : i); }
    public void SetBold(bool on) { Look.Bold = on; Restyle(i => i.Kind == SpaceKind.Text ? i with { Bold = on } : i); }
    public void SetItalic(bool on) => Restyle(i => i.Kind == SpaceKind.Text ? i with { Italic = on } : i);
    public void SetWords(ParaAlign align) => Restyle(i => i.Kind == SpaceKind.Text ? i with { Align = align } : i);

    // Words that are being written change at once and stay open
    private void Restyle(Func<SpaceItem, SpaceItem> how)
    {
        if (_view is not { } view) return;
        SpaceItem Fitted(SpaceItem i) => i.Kind == SpaceKind.Text ? i with { Height = Math.Max(i.Height, view.Art.HeightFor(i)) } : i;
        if (Writing != null) { Written(i => Fitted(how(i))); return; }
        if (_picked.Count == 0) { Say(); return; }
        Change(i => Fitted(how(i)));
    }

    // ---- Copying ----------------------------------------------------------------------------------------------------------

    /// <summary>What is picked, or everything, as a space of its own that is just as large.</summary>
    internal Space? Part(bool all = false)
    {
        var items = all || _picked.Count == 0 ? Space.Items : [.. _picked.Order().Select(i => Space.Items[i])];
        if (items.Count == 0) return null;
        if (all) return Space;
        var b = Around(items);
        return new Space { Height = Math.Clamp(Math.Ceiling(b.Height), Space.LeastHeight, Space.MostHeight), Width = Math.Ceiling(b.Width), Fill = null, Items = [.. items.Select(i => i.Moved(-b.X, -b.Y))] };
    }

    public void Copy() { if (Part() is { } part) Copy(part, own: true); }

    /// <summary>Copies all of the space as one picture, for other programs.</summary>
    public void CopyAsPicture() { if (Part(all: true) is { } part) Copy(part, own: false); }

    /// <summary>The space as one picture, as wide as what is in it.</summary>
    internal System.Windows.Media.Imaging.BitmapSource Flat(Space part) => Flat(_editor!, part);

    private static System.Windows.Media.Imaging.BitmapSource Flat(NoteEditor of, Space part) =>
        SpaceArt.Flat(part, new Pictures(of), Math.Clamp(part.Items.Count == 0 ? 640 : part.Reach, 8, 4000), edges: false, 2, of.Look.Font);

    internal sealed class Pictures(NoteEditor e) : INoteImages
    {
        public byte[]? Get(string id) => e.PictureData(id);
        public string Add(byte[] data) => throw new NotSupportedException();
    }

    private void Copy(Space part, bool own) => Copy(_editor!, part, own);

    /// <summary>Copies something out of a note: for this app with all its pieces, and for others as one picture.</summary>
    internal static void Copy(NoteEditor from, Space part, bool own)
    {
        try
        {
            var data = new DataObject();
            if (own) data.SetData(NoteEditor.ClipboardFormat, DocXml.Write(new NoteDoc([new SpaceBlock { Space = part }])));
            if (own && string.Join("\n", part.Texts.Select(t => t.Text)) is { Length: > 0 } words) data.SetData(DataFormats.UnicodeText, words);
            var flat = Flat(from, part);
            data.SetData("PNG", new MemoryStream(DocReader.Png(flat)));
            // Programs that don't know what is see-through get it on white
            var white = new DrawingVisual();
            var all = new Rect(0, 0, flat.PixelWidth, flat.PixelHeight);
            using (var d = white.RenderOpen()) { d.DrawRectangle(Brushes.White, null, all); d.DrawImage(flat, all); }
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(flat.PixelWidth, flat.PixelHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(white);
            data.SetImage(bitmap);
            Clipboard.SetDataObject(data, true);
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.ExternalException or InvalidOperationException) { Core.Log.Warn("Something in a picture space couldn't be copied", e); }
    }

    /// <summary>Puts in what was copied: pieces of a space, a picture, or words as a text box.</summary>
    public void Paste(IDataObject? from)
    {
        if (from == null || _view is not { } view || _editor is not { } e) return;
        try
        {
            FinishWriting();
            _tool = null;
            if (from.GetData(NoteEditor.ClipboardFormat) as string is { Length: > 0 } own)
            {
                var doc = DocXml.Read(own);
                var pieces = doc.Blocks.OfType<SpaceBlock>().SelectMany(b => b.Space.Items).ToList();
                pieces.AddRange(doc.Images().Where(i => e.PictureData(i.Id) != null).Select(i => e.ItemOf(e.PictureData(i.Id)!)).OfType<SpaceItem>());
                if (pieces.Count > 0)
                {
                    // Not right on top of what it was copied from
                    double away = Space.Items.Any(i => pieces.Any(p => Math.Abs(p.X - i.X) < 2 && Math.Abs(p.Y - i.Y) < 2)) ? 18 : 0;
                    Add([.. pieces.Select(p => p.Moved(away, away))]);
                    return;
                }
            }
            if (NoteEditor.ImageIn(from) is { } picture) { AddPictures([picture]); return; }
            if (from.GetData(DataFormats.UnicodeText, true) as string is { Length: > 0 } text) AddWords(text.Replace("\r\n", "\n").Trim('\n'), null);
        }
        catch (Exception x) when (x is System.Runtime.InteropServices.ExternalException or System.Xml.XmlException or IOException or OutOfMemoryException) { Core.Log.Warn("Something couldn't be pasted in a picture space", x); }
    }

    /// <summary>Adds a text box, at a place in the space or where there is room.</summary>
    internal void AddWords(string text, Point? at)
    {
        if (_view is not { } view) return;
        var item = Fresh(SpaceKind.Text, new Rect(at ?? new Point(Math.Min(16, view.Room / 4), 12), new Size(Math.Min(260, view.Room), 20))) with { Text = DocXml.Clean(text) };
        Add([item with { Height = view.Art.HeightFor(item) }]);
    }

    // ---- Keys -------------------------------------------------------------------------------------------------------------

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _view == null) return;
        if (Writing != null) { if (e.Key == Key.Escape) { FinishWriting(); Focus(); e.Handled = true; } return; }
        var held = Held();
        double step = (held & ModifierKeys.Shift) != 0 ? 10 : 1;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Escape:
                if (IsHolding) LetGo(false);
                else if (_tool != null) Tool = null;
                else if (_cropping) Cropping = false;
                else if (_picked.Count > 0) Pick();
                else Stop();
                break;
            case Key.Back: Delete(); break; // Delete itself is a command
            case Key.Left when _picked.Count > 0: Nudge(-step, 0); break;
            case Key.Right when _picked.Count > 0: Nudge(step, 0); break;
            case Key.Up when _picked.Count > 0: Nudge(0, -step); break;
            case Key.Down when _picked.Count > 0: Nudge(0, step); break;
            case Key.Up: _editor?.WriteBeside(_view, below: false); break;
            case Key.Down: _editor!.CaretPosition = _editor.BesideSpace(_view, below: true).ContentStart; _editor.Focus(); break;
            case Key.Tab when Space.Items.Count > 0 && (held & ModifierKeys.Control) == 0:
                int by = (held & ModifierKeys.Shift) != 0 ? -1 : 1;
                Pick(_picked.Count == 0 ? by > 0 ? 0 : Space.Items.Count - 1 : (_picked[^1] + by + Space.Items.Count) % Space.Items.Count);
                break;
            case Key.Enter:
                if (_cropping) Cropping = false;
                else if (One is { Kind: SpaceKind.Text }) Write(_picked[0]);
                else if (_picked.Count == 0) _editor?.WriteBeside(_view, below: (held & ModifierKeys.Shift) == 0);
                break;
            case Key.Apps: case Key.F10 when held == ModifierKeys.Shift: MenuWanted?.Invoke(); break;
            case Key.D when held == ModifierKeys.Control: Duplicate(); break;
            case Key.B when held == ModifierKeys.Control: SetBold(!Picked.Any(i => i.Bold)); break;
            case Key.I when held == ModifierKeys.Control: SetItalic(!Picked.Any(i => i.Italic)); break;
            case Key.OemCloseBrackets when held == ModifierKeys.Control: Lift(1); break;
            case Key.OemOpenBrackets when held == ModifierKeys.Control: Lift(-1); break;
            default: e.Handled = false; break;
        }
    }

    private void Nudge(double dx, double dy)
    {
        if (_view is not { } view) return;
        var b = Around(Picked.Concat(Along(Space).Select(n => Space.Items[n])));
        dx = Math.Clamp(dx, Math.Min(0, -b.X), Math.Max(0, view.Room - b.Right));
        dy = Math.Clamp(dy, Math.Min(0, -b.Y), Math.Max(0, Space.Height - b.Bottom));
        if (dx != 0 || dy != 0) Commit(Carried(Space, Space with { Items = [.. Space.Items.Select((i, n) => _picked.Contains(n) ? i.Moved(dx, dy) : i)] }));
    }
}
