using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using ReadyNotes.Documents;

namespace ReadyNotes.Views;

/// <summary>A note's or binder's color as a brush.</summary>
public sealed class ColorConverter : IValueConverter
{
    public static readonly ColorConverter One = new();
    public object Convert(object? value, Type type, object? parameter, CultureInfo culture) => NoteColor.Brush(value as string) ?? Brushes.Transparent;
    public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
