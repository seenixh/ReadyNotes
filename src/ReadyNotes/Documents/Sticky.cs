namespace ReadyNotes.Documents;

/// <summary>
/// A post-it on a note, as it is kept with the note. It sticks beside words: when there is more or less text above them,
/// or the lines wrap elsewhere, it goes along.
/// </summary>
public sealed record Sticky
{
    public const double LeastWidth = 120, LeastHeight = 84, Most = 1200, UsualWidth = 210, UsualHeight = 165;

    /// <summary>The colors there are: the paper, and the strip along its upper edge.</summary>
    public static readonly (string Name, string Paper, string Strip)[] Colors =
        [("Yellow", "#FFF2A1", "#F6E27C"), ("Orange", "#FFDCB0", "#F8C88F"), ("Pink", "#FFCFDD", "#F8B4C9"), ("Purple", "#E4D6FA", "#D1BDF0"), ("Blue", "#C6E5FB", "#A8D3F2"), ("Green", "#D3F0C0", "#B8DF9F")];

    public string Id { get; init; } = NewId();
    public string Text { get; init; } = "";
    public string Color { get; init; } = Colors[0].Name;
    /// <summary>How far it is from the left edge of the paper, and its size, in 1/96 inch at a zoom of 100%.</summary>
    public double X { get; init; }
    public double Width { get; init; } = UsualWidth;
    public double Height { get; init; } = UsualHeight;
    /// <summary>The line it sticks beside: the number of the paragraph, and how many characters into it the line starts.</summary>
    public int Paragraph { get; init; }
    public int At { get; init; }
    /// <summary>How far below the top of that line its upper edge is.</summary>
    public double Below { get; init; }
    /// <summary>Where it is on the desktop, when it was pulled off the note and left there. It still belongs to the note.</summary>
    public DeskPlace? Desk { get; init; }

    public bool IsBlank => string.IsNullOrWhiteSpace(Text);

    public static string NewId() => Guid.NewGuid().ToString("N")[..8];

    public static string ColorNamed(string? name) => Colors.Any(c => c.Name == name) ? name! : Colors[0].Name;

    /// <summary>As it can be shown, whatever a file says.</summary>
    public Sticky Sound() => this with
    {
        Id = Id.Length > 0 ? Id : NewId(), Color = ColorNamed(Color), X = Math.Clamp(X, 0, 100_000),
        Width = Width > 0 ? Math.Clamp(Width, LeastWidth, Most) : UsualWidth, Height = Height > 0 ? Math.Clamp(Height, LeastHeight, Most) : UsualHeight,
        Paragraph = Math.Max(0, Paragraph), At = Math.Max(0, At), Below = Math.Clamp(Below, -100_000, 100_000),
        Desk = Desk is { } d && double.IsFinite(d.X) && double.IsFinite(d.Y) ? d : null,
    };
}

/// <summary>A place on the desktop: the upper left corner, in 1/96 inch, and whether other windows can't cover it.</summary>
public readonly record struct DeskPlace(double X, double Y, bool OnTop = false);
