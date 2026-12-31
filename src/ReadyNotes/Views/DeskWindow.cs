using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ReadyNotes.Documents;
using ReadyNotes.Editing;

namespace ReadyNotes.Views;

/// <summary>A post-it on the desktop. It still belongs to its note: what is written on it is saved there.</summary>
public sealed class DeskWindow : Window
{
    /// <summary>Around the paper, for its shadow.</summary>
    internal const double Room = 18;

    private readonly Desk _desk;
    private readonly Grid _around = new() { Margin = new Thickness(Room) };
    private bool _held, _sizing;
    private Point _pressedAt;
    private Size _sizeBefore;

    public NotePage Page { get; private set; } = null!;
    public StuckNote Sticky { get; private set; } = null!;
    public StickyView View { get; private set; } = null!;

    internal DeskWindow(Desk desk, NotePage page, StuckNote sticky)
    {
        _desk = desk;
        ThemeMode = ThemeMode.None; // the window itself isn't seen, only the paper
        (WindowStyle, AllowsTransparency, Background, ResizeMode) = (WindowStyle.None, true, Brushes.Transparent, ResizeMode.NoResize);
        (ShowInTaskbar, ShowActivated, SizeToContent, UseLayoutRounding, FontSize) = (false, false, SizeToContent.WidthAndHeight, true, 13);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Content = _around;
        Use(page, sticky);
        var at = sticky.Desk!.Value;
        (Left, Top) = (at.X - Room, at.Y - Room);
        SourceInitialized += (_, _) =>
        {
            // Not among the programs that Alt+Tab goes through
            var handle = new WindowInteropHelper(this).Handle;
            SetWindowLong(handle, -20, GetWindowLong(handle, -20) | 0x80);
        };
        Loaded += (_, _) => KeepOnScreen();
    }

    /// <summary>Shows this post-it. (After something was undone, or an older version came back, it can be another object that stands for the same one.)</summary>
    internal void Use(NotePage page, StuckNote sticky)
    {
        Topmost = sticky.Desk?.OnTop == true;
        if (Sticky == sticky) { View.ShowColor(); return; }
        (Page, Sticky) = (page, sticky);
        Title = "Post-it: " + page.Note.Title;
        var view = View = new StickyView(sticky, (Style)FindResource("StickyText"), (Style)FindResource("StickyButton"), (Brush)FindResource("Sticky.Dim"), readOnly: false, desk: true) { Width = sticky.Width, Height = sticky.Height };
        _around.Children.Clear();
        _around.Children.Add(view);
        view.Box.TextChanged += (_, _) => Page.Editor.Say(Sticky, view.Box.Text);
        view.TakeIn.Click += (_, e) => { e.Handled = true; _desk.TakeIn(Page, Sticky); };
        view.Across.Click += (_, e) => { e.Handled = true; _desk.Back(Page, Sticky); };
        view.More.Click += (_, e) => { e.Handled = true; _desk.Menu(this, view.More); };
        view.ContextMenuOpening += (_, e) => { e.Handled = true; _desk.Menu(this, null); };
        Dress();
    }

    internal void Dress()
    {
        View.ShowFont(Page.Editor.Look);
        bool spell = Page.Editor.SpellCheck.IsEnabled;
        if (View.Box.SpellCheck.IsEnabled != spell) { View.Box.SpellCheck.IsEnabled = spell; if (spell) _desk.Attach(View.Box); }
    }

    /// <summary>Starts writing on it.</summary>
    public void Write()
    {
        Activate();
        View.Box.Focus();
        View.Box.CaretIndex = View.Box.Text.Length;
    }

    /// <summary>Goes along with the mouse, whose button is still down from pulling it off the note.</summary>
    internal void Carry()
    {
        if (Mouse.LeftButton != MouseButtonState.Pressed || _desk.AnyPlace) return;
        View.Lift(true);
        try { DragMove(); }
        catch (InvalidOperationException) { } // let go of just now
        View.Lift(false);
        KeepPlace();
    }

    private void KeepPlace() => Page.Editor.SetDesk(Sticky, new DeskPlace(Math.Round(Left + Room), Math.Round(Top + Room), Topmost));

    // ---- The mouse ----------------------------------------------------------------------------------------------------

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        if (e.OriginalSource is not DependencyObject from || from == _around || !((IInputElement)from).IsIn(View) || View.TakesMouse(from)) return;
        (_held, _sizing, _pressedAt, _sizeBefore) = (true, View.Grip.IsMouseOver, e.GetPosition(this), new Size(View.Width, View.Height));
        e.Handled = true;
        if (!CaptureMouse()) _held = false;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_held) return;
        if (e.LeftButton != MouseButtonState.Pressed) { Finish(e.GetPosition(View.Box)); return; }
        var by = e.GetPosition(this) - _pressedAt;
        if (_sizing)
        {
            View.Width = Math.Clamp(_sizeBefore.Width + by.X, Documents.Sticky.LeastWidth, Documents.Sticky.Most);
            View.Height = Math.Clamp(_sizeBefore.Height + by.Y, Documents.Sticky.LeastHeight, Documents.Sticky.Most);
            return;
        }
        if (Math.Abs(by.X) < 4 && Math.Abs(by.Y) < 4) return;
        _held = false;
        ReleaseMouseCapture();
        Carry();
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonUp(e);
        if (!_held) return;
        e.Handled = true;
        Finish(e.GetPosition(View.Box));
    }

    // Made larger, or only clicked: then it is written on, where it was clicked
    private void Finish(Point at)
    {
        bool sized = _sizing;
        (_held, _sizing) = (false, false);
        ReleaseMouseCapture();
        if (sized) { Page.Editor.SetSize(Sticky, new Size(View.Width, View.Height)); return; }
        View.Box.Focus();
        int index = at.Y < 0 ? -1 : View.Box.GetCharacterIndexFromPoint(at, true);
        View.Box.CaretIndex = index < 0 ? View.Box.Text.Length : Math.Min(View.Box.Text.Length, index + (at.X > View.Box.GetRectFromCharacterIndex(index).X + 4 ? 1 : 0));
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        // Closed like a window, it goes back to its note
        if (e.Key == Key.System && e.SystemKey == Key.F4) { e.Handled = true; _desk.Back(Page, Sticky); }
    }

    // One whose screen isn't there any more comes to where it can be seen
    private void KeepOnScreen()
    {
        if (!GetWindowRect(new WindowInteropHelper(this).Handle, out var box)) return;
        // What is held it by has to be on a screen
        var strip = new Box { Left = box.Left + (int)Room, Top = box.Top + (int)Room, Right = box.Right - (int)Room, Bottom = box.Top + (int)Room + 24 };
        if (MonitorFromRect(ref strip, 0) != IntPtr.Zero || _desk.AnyPlace) return;
        var area = SystemParameters.WorkArea;
        (Left, Top) = (area.Right - ActualWidth - 20, area.Top + 20);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Box { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromRect(ref Box box, int otherwise);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Box box);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int what);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int what, int value);
}
