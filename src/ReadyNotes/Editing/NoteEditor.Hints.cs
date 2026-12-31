using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;

namespace ReadyNotes.Editing;

// What can be done with the line of a table that the mouse is on, said beside it
public sealed partial class NoteEditor
{
    public const string CellHint = "Ctrl + drag to resize cell";
    private static readonly TimeSpan HintAfter = TimeSpan.FromMilliseconds(450), HintFor = TimeSpan.FromSeconds(8);

    private ToolTip? _hint;
    private DispatcherTimer? _hintTimer;
    private (Table Table, int At)? _hintLine; // the line the mouse is on: the hint comes once for each time it gets there

    /// <summary>What is said beside the mouse now, if anything.</summary>
    internal string? Hint => _hint is { IsOpen: true } h ? h.Content as string : null;

    // The mouse is on this line now, or on none. Only lines with a cell on each side can be moved for one row alone
    private void HintAt(TableLine? line)
    {
        (Table, int)? on = line is { IsColumn: true } ? (line.Table, line.At) : null;
        if (on == _hintLine) return;
        HideHint();
        _hintLine = on;
        if (on == null) return;
        _hintTimer ??= new DispatcherTimer(DispatcherPriority.Input, Dispatcher);
        _hintTimer.Tick -= HintTick;
        _hintTimer.Tick += HintTick;
        _hintTimer.Interval = HintAfter;
        _hintTimer.Start();
    }

    private void HintTick(object? sender, EventArgs e)
    {
        bool shown = Hint != null;
        HideHint();
        if (shown) return; // it was there long enough
        var at = Mouse.GetPosition(this);
        if (!IsMouseOver || IsSizing || TableLineAt(at) is not { IsColumn: true } line || Take(line, at, alone: true) is not { Alone: true }) { _hintLine = null; return; }
        _hint ??= new ToolTip { Content = CellHint, PlacementTarget = this, Placement = PlacementMode.Mouse };
        _hint.IsOpen = true;
        _hintTimer!.Interval = HintFor;
        _hintTimer.Start();
    }

    private void HideHint()
    {
        _hintTimer?.Stop();
        if (_hint != null) _hint.IsOpen = false;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        HintAt(null);
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        HideHint();
        base.OnPreviewMouseDown(e);
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        HideHint();
        base.OnPreviewMouseWheel(e);
    }

}
