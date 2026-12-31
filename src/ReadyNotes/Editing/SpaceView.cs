using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

/// <summary>
/// A picture space in the note's text. It only draws what the block around it says (<see cref="NoteStyles.SpaceProperty"/>):
/// that is what the text box undoes, copies and puts back. Everything done with the mouse is up to <see cref="SpaceLayer"/>.
/// </summary>
public sealed class SpaceView : FrameworkElement
{
    /// <summary>Under this name a document has the place its pictures come from.</summary>
    public const string PicturesKey = "Note.Pictures";
    public const double BarWidth = 46, BarHeight = 7;

    public static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(SpaceView), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((SpaceView)d)._art = null));
    public static readonly DependencyProperty LineProperty = DependencyProperty.Register(nameof(Line), typeof(Brush), typeof(SpaceView), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(nameof(Accent), typeof(Brush), typeof(SpaceView), new FrameworkPropertyMetadata(Brushes.SteelBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush Ink { get => (Brush)GetValue(InkProperty); set => SetValue(InkProperty, value); }
    public Brush Line { get => (Brush)GetValue(LineProperty); set => SetValue(LineProperty, value); }
    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }

    private readonly Dictionary<string, BitmapSource?> _pictures = [];
    private string? _xml;
    private Space _space = new();
    private Space? _tried;
    private SpaceArt? _art;
    private FontFamily? _font;
    private int _silent = -1;
    private readonly TranslateTransform _shift = new();

    public SpaceView()
    {
        ClipToBounds = false;
        UseLayoutRounding = true;
        HorizontalAlignment = HorizontalAlignment.Left;
        RenderTransform = _shift;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    internal BlockUIContainer? Block => (Parent as FrameworkElement)?.Parent as BlockUIContainer;

    /// <summary>
    /// The view in a block. When a deleted block is put back, Windows makes it anew with an empty grid in it: it doesn't
    /// trust kinds that aren't its own. So the view is always in a grid, and one that is empty gets another view.
    /// </summary>
    public static SpaceView? In(BlockUIContainer? block)
    {
        if (block?.Child is not Grid grid || NoteStyles.GetSpace(block) == null) return null;
        if (grid.Children.Count == 0) grid.Children.Add(new SpaceView());
        return grid.Children[0] as SpaceView;
    }

    internal NoteEditor? Editor
    {
        get
        {
            for (DependencyObject? e = Parent; e != null; e = LogicalTreeHelper.GetParent(e)) if (e is NoteEditor editor) return editor;
            return null;
        }
    }

    /// <summary>What it shows now: what the note says, or what the mouse is making of it.</summary>
    internal Space Shown => _tried ?? Space;

    /// <summary>What the note says.</summary>
    internal Space Space { get { Follow(); return _space; } }

    // Undo and redo change the block, or put another one with a new view there
    private void Follow()
    {
        if (Block is not { } block || NoteStyles.GetSpace(block) is not { } xml || xml == _xml) return;
        _xml = xml;
        _space = Space.Read(xml);
        _tried = null;
    }

    /// <summary>The block says something else.</summary>
    internal void Changed()
    {
        Follow();
        InvalidateMeasure();
        InvalidateVisual();
        Other?.Invoke();
    }

    internal event Action? Other;

    /// <summary>Shows what a change would look like, without changing the note. Null shows what the note says.</summary>
    internal void Try(Space? space)
    {
        bool sizes = Shown.Height != (space ?? Space).Height || Shown.Width != (space ?? Space).Width;
        _tried = space;
        if (sizes) InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>The words of this one are being written, so they aren't drawn.</summary>
    internal int Silent { get => _silent; set { if (_silent == value) return; _silent = value; InvalidateVisual(); } }

    /// <summary>The text boxes in which the search found something, and the one it is at.</summary>
    internal (HashSet<int> All, int Now) Found { get => _found; set { if (_found.Now == value.Now && _found.All.SetEquals(value.All)) return; _found = value; InvalidateVisual(); } }
    private (HashSet<int> All, int Now) _found = ([], -1);

    /// <summary>How far it is moved to the right, to stay in sight.</summary>
    internal double Shift => _shift.X;

    /// <summary>The note was scrolled sideways this far. In a table a space stays in its cell.</summary>
    internal void Follow(double across) { if (NoteEditor.InCell(Block)) across = 0; if (_shift.X != across) _shift.X = across; }

    /// <summary>How much smaller everything is shown, because the note is narrower than it was.</summary>
    internal double Scale => ScaleAt(ActualWidth);
    private double ScaleAt(double width) => Math.Clamp(width / Math.Max(1, Shown.Width), 0.05, 1);

    /// <summary>How wide the space is for what lies in it.</summary>
    internal double Room => ActualWidth / Scale;

    internal SpaceArt Art
    {
        get
        {
            var font = (FontFamily)GetValue(TextElement.FontFamilyProperty);
            if (_art == null || !font.Equals(_font)) (_art, _font) = (new SpaceArt(Picture, Ink, font), font);
            return _art;
        }
    }

    internal BitmapSource? Picture(string id)
    {
        if (_pictures.TryGetValue(id, out var known)) return known;
        var picture = TryFindResource(PicturesKey) is INoteImages images ? SpaceArt.Load(images.Get(id)) : null;
        if (picture != null) _pictures[id] = picture; // one that is behind a password can come later
        return picture;
    }

    protected override Size MeasureOverride(Size available)
    {
        var editor = Editor;
        double width = Math.Min(double.IsInfinity(available.Width) ? Math.Max(200, Shown.Width) : available.Width, editor?.SpaceRoom ?? double.PositiveInfinity);
        Follow(editor?.SpaceShift ?? 0);
        return new Size(width, Math.Round(Shown.Height * ScaleAt(width)) + 2 * SpaceArt.Edge);
    }

    protected override Size ArrangeOverride(Size size) { InvalidateVisual(); return size; }

    /// <summary>Where the middle of the bars is: that of the part of the note that can be seen, when lines don't wrap.</summary>
    internal double BarAt => Math.Min(ActualWidth, Editor is { ViewportWidth: > 0 } e ? Math.Max(80, e.ViewportWidth) : ActualWidth) / 2;

    /// <summary>The bar at a place in this element: 1 the upper one, 2 the lower one, 0 none.</summary>
    internal int BarUnder(Point p) =>
        Math.Abs(p.X - BarAt) > BarWidth / 2 + 6 ? 0 : p.Y is >= -3 && p.Y <= SpaceArt.Edge + 1 ? 1 : p.Y >= ActualHeight - SpaceArt.Edge - 1 && p.Y <= ActualHeight + 3 ? 2 : 0;

    protected override void OnRender(DrawingContext d)
    {
        var space = Shown;
        var all = new Rect(0, 0, ActualWidth, ActualHeight);
        if (all.Width <= 0 || all.Height <= 2 * SpaceArt.Edge) return;
        d.DrawRectangle(Brushes.Transparent, null, all); // the mouse finds all of it
        SpaceArt.Ground(d, space, all, SpaceArt.Edge / 2);
        // The lines above and below it, and its bars, show while it is worked in: SpaceLayer draws them. Only one with nothing in it keeps the lines, or nobody would find it again
        if (space.Items.Count == 0 && space.Fill == null)
            foreach (double y in new[] { SpaceArt.Edge / 2, all.Height - SpaceArt.Edge / 2 }) d.DrawRectangle(Line, null, new Rect(0, y - 0.5, all.Width, 1));
        d.PushClip(new RectangleGeometry(new Rect(0, SpaceArt.Edge / 2, all.Width, all.Height - SpaceArt.Edge)));
        d.PushTransform(new MatrixTransform(Scale, 0, 0, Scale, 0, SpaceArt.Edge));
        Art.Silent = _silent;
        Art.Draw(d, space);
        foreach (int n in _found.All.Where(n => n < space.Items.Count))
        {
            var i = space.Items[n];
            d.PushTransform(new RotateTransform(i.Angle, i.Middle.X, i.Middle.Y));
            if (TryFindResource(n == _found.Now ? "Note.FoundNow" : "Note.Found") is Brush mark) d.DrawRoundedRectangle(mark, null, i.Box, 3, 3);
            d.Pop();
        }
        d.Pop();
        d.Pop();
    }

    // ---- The mouse ----------------------------------------------------------------------------------------------------

    protected override void OnQueryCursor(QueryCursorEventArgs e)
    {
        e.Cursor = Cursors.Arrow;
        e.Handled = true;
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        // Else the text box would put its caret beside it
        if (Editor is { } editor && e.ChangedButton is MouseButton.Left or MouseButton.Right) { e.Handled = true; editor.Press(this, e); }
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters p) => new Rect(RenderSize).Contains(p.HitPoint) ? new PointHitTestResult(this, p.HitPoint) : null;
}
