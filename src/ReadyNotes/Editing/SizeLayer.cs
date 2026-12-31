using System.Windows;
using System.Windows.Media;

namespace ReadyNotes.Editing;

/// <summary>Drawn over a note while a line of a table is dragged: where the line is now.</summary>
public sealed class SizeLayer : FrameworkElement
{
    public static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(SizeLayer), new FrameworkPropertyMetadata(Brushes.SteelBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    private Rect? _line;

    public SizeLayer() => (IsHitTestVisible, ClipToBounds) = (false, true);

    public Brush Ink { get => (Brush)GetValue(InkProperty); set => SetValue(InkProperty, value); }
    public NoteEditor? Editor { get; set; }

    /// <summary>Where it is in the editor, or null when none is dragged.</summary>
    public Rect? Line { get => _line; set { if (_line == value) return; _line = value; InvalidateVisual(); } }

    protected override void OnRender(DrawingContext d)
    {
        if (_line is not { } line || Editor == null || Rect.Intersect(line, Editor.View) is not { IsEmpty: false } seen) return;
        d.DrawRectangle(Ink, null, seen);
    }
}
