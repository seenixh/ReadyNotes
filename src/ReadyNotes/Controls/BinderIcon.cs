using System.Globalization;
using System.Windows;
using System.Windows.Media;
using ReadyNotes.Documents;

namespace ReadyNotes.Controls;

/// <summary>A little binder in the binder's color, filled for the one that is shown.</summary>
public sealed class BinderIcon : FrameworkElement
{
    private static DependencyProperty Drawn<T>(string name, T usual) => DependencyProperty.Register(name, typeof(T), typeof(BinderIcon), new FrameworkPropertyMetadata(usual, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ColorProperty = Drawn<string?>(nameof(Color), null);
    public static readonly DependencyProperty FilledProperty = Drawn(nameof(Filled), false);
    public static readonly DependencyProperty UsualProperty = Drawn<Brush?>(nameof(Usual), null);
    public static readonly DependencyProperty SpineProperty = Drawn<Brush?>(nameof(Spine), null);

    public static readonly DependencyProperty LetterOfProperty = Drawn<string?>(nameof(LetterOf), null);

    /// <summary>A name: the icon is a large one then, with the first letter on it, so that binders of the same color can be told apart.</summary>
    public string? LetterOf { get => (string?)GetValue(LetterOfProperty); set => SetValue(LetterOfProperty, value); }
    public string? Color { get => (string?)GetValue(ColorProperty); set => SetValue(ColorProperty, value); }
    public bool Filled { get => (bool)GetValue(FilledProperty); set => SetValue(FilledProperty, value); }
    /// <summary>For a binder without a color.</summary>
    public Brush? Usual { get => (Brush?)GetValue(UsualProperty); set => SetValue(UsualProperty, value); }
    /// <summary>The spine and label of a filled one: the color of what is behind it.</summary>
    public Brush? Spine { get => (Brush?)GetValue(SpineProperty); set => SetValue(SpineProperty, value); }

    public BinderIcon()
    {
        SetResourceReference(UsualProperty, "App.Accent");
        SetResourceReference(SpineProperty, "App.Back");
        VerticalAlignment = VerticalAlignment.Center;
    }

    // Whether it is a large one never changes for an icon
    protected override Size MeasureOverride(Size available) => LetterOf == null ? new(13, 15) : new(22, 25);

    protected override void OnRender(DrawingContext c)
    {
        var brush = NoteColor.Brush(Color) ?? Usual;
        if (LetterOf is { } name)
        {
            c.DrawRoundedRectangle(Filled ? brush : null, new Pen(brush, 1.5), new Rect(1, 1, 20, 23), 2.5, 2.5);
            c.DrawLine(new Pen(Filled ? Spine : brush, 1.5), new Point(5.5, 1.8), new Point(5.5, 23.2));
            var letter = new FormattedText(StringInfo.GetNextTextElement(name.Trim()).ToUpper(CultureInfo.CurrentCulture), CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 12, Filled ? Spine : brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            c.DrawText(letter, new Point(13.2 - letter.Width / 2, 12.5 - letter.Height / 2));
            return;
        }
        c.DrawRoundedRectangle(Filled ? brush : null, new Pen(brush, 1.3), new Rect(0.9, 0.8, 11.4, 13.4), 1.6, 1.6);
        var inside = new Pen(Filled ? Spine : brush, 1.3);
        c.DrawLine(inside, new Point(4.2, 1.4), new Point(4.2, 13.6));
        c.DrawLine(inside, new Point(7, 4.4), new Point(10, 4.4));
    }
}
