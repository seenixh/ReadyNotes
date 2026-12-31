using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace ReadyNotes.Editing;

/// <summary>Gives the scroll bars on a note a color of their own, for a theme whose paper is light while the rest is dark.</summary>
public static class PaperBar
{
    public static readonly DependencyProperty ColorProperty = DependencyProperty.RegisterAttached("Color", typeof(Brush), typeof(PaperBar), new PropertyMetadata(null, Changed));

    public static Brush? GetColor(DependencyObject d) => (Brush?)d.GetValue(ColorProperty);
    public static void SetColor(DependencyObject d, Brush? value) => d.SetValue(ColorProperty, value);

    private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var own = ((ScrollBar)d).Resources;
        foreach (var key in new[] { "ScrollBarThumbFill", "ScrollBarButtonArrowForeground", "ScrollBarTrackFillPointerOver" }) own.Remove(key);
        if (e.NewValue is not Brush color) return;
        own["ScrollBarThumbFill"] = own["ScrollBarButtonArrowForeground"] = color;
        own["ScrollBarTrackFillPointerOver"] = Brushes.Transparent;
    }
}
