using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using ReadyNotes.Editing;

namespace ReadyNotes.Views;

/// <summary>A place in the window for a note, with its post-its and stickers over it. There are two, for two notes side by side; then each has its note's name above it.</summary>
public sealed class NotePane : DockPanel
{
    private readonly Border _head, _bar;
    private readonly TextBlock _name = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12.5, Margin = new Thickness(11, 0, 4, 1) };

    public ContentControl Host { get; } = new() { Focusable = false };
    public StickyLayer PostIts { get; } = new();
    /// <summary>Where the note's picture spaces are worked in.</summary>
    public SpaceLayer Spaces { get; } = new();
    public SpaceBar SpaceBar { get; }
    public StickerLayer Stickers { get; } = new();
    /// <summary>The note that is in it now.</summary>
    public NotePage? Page { get; set; }

    /// <summary>The user is done with this side.</summary>
    public event Action<NotePane>? CloseWanted;

    private readonly Button _close;

    public bool IsOnClose(object source) => source is IInputElement e && e.IsIn(_close);

    public NotePane()
    {
        var close = _close = new Button { Content = "\uE711", FontSize = 9.5, Width = 22, MinWidth = 22, Height = 22, Padding = new Thickness(0), Margin = new Thickness(0, 0, 5, 0), ToolTip = "Close this side. The note stays in its tab." };
        AutomationProperties.SetName(close, "Close this side");
        close.SetResourceReference(StyleProperty, "FlatIcon");
        close.Click += (_, e) => { e.Handled = true; CloseWanted?.Invoke(this); };
        SetDock(close, Dock.Right);
        var line = new DockPanel();
        line.Children.Add(close);
        line.Children.Add(_name);
        _bar = new Border { Height = 2, VerticalAlignment = VerticalAlignment.Bottom };
        _bar.SetResourceReference(Border.BackgroundProperty, "App.Accent");
        var both = new Grid { Children = { line, _bar } };
        _head = new Border { Child = both, Height = 28, BorderThickness = new Thickness(0, 0, 0, 1), Visibility = Visibility.Collapsed };
        _head.SetResourceReference(Border.BackgroundProperty, "App.Strip");
        _head.SetResourceReference(Border.BorderBrushProperty, "App.Line");
        SetDock(_head, Dock.Top);
        Children.Add(_head);
        Spaces.Use(SpaceBar = new SpaceBar(Spaces));
        Stickers.KeepsOut = () => SpaceBar.IsVisible ? new Rect(Canvas.GetLeft(SpaceBar), Canvas.GetTop(SpaceBar), SpaceBar.ActualWidth, SpaceBar.ActualHeight) : Rect.Empty;
        Children.Add(new Grid { Children = { Host, Spaces, PostIts, Stickers } });
        ClipToBounds = true;
    }

    /// <summary>The name above the note, as long as there are two; the one that is written in stands out.</summary>
    public void ShowHead(bool two, bool now)
    {
        _head.Visibility = two ? Visibility.Visible : Visibility.Collapsed;
        _bar.Visibility = now ? Visibility.Visible : Visibility.Hidden;
        _name.Text = Page?.Note.Title ?? "Pick a note to show it here";
        _name.FontWeight = now ? FontWeights.SemiBold : FontWeights.Normal;
        _name.SetResourceReference(TextBlock.ForegroundProperty, now ? "App.Text" : "App.Dim");
        AutomationProperties.SetName(this, two ? _name.Text : "");
    }

    public string Head => _head.Visibility == Visibility.Visible ? _name.Text : "";
}
