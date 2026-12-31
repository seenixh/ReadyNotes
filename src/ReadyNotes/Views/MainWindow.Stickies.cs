using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ReadyNotes.Documents;
using ReadyNotes.Editing;

namespace ReadyNotes.Views;

// The post-its on the note
public partial class MainWindow
{
    private void StartStickies()
    {
        foreach (var layer in new[] { _first.PostIts, _second.PostIts })
        {
            layer.TakeIn += TakeIn;
            layer.MenuWanted += StickyMenu;
            layer.PulledOff += (s, at) => PullOff(layer, s, at);
            layer.DueOf = s => Sides.FirstOrDefault(p => p.PostIts == layer)?.Page is { } page ? _work.ReminderOf(page.Note, s.Id)?.Due.ToLocalTime() : null;
            layer.SpellChecked += _work.Words.Attach;
            // Undo, redo and the toolbar are about what is being written on
            layer.GotKeyboardFocus += (_, _) => FollowSticky();
            layer.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(FollowSticky);
        }
    }

    // The post-it that is written on, also while one of the window's menus is open and has the keyboard
    private TextBox? StickyBox => FocusManager.GetFocusedElement(this) is TextBox box && PostIts.Views.Any(v => v.Box == box) ? box : null;

    private void FollowSticky()
    {
        bool space = InSpace;
        var box = StickyBox ?? (space ? Spaces.Writing : null);
        if (UndoButton.CommandTarget != (IInputElement?)box && (box != null || UndoButton.CommandTarget is TextBox)) Undoes((Control?)box ?? Editor);
        foreach (UIElement e in Toolbar.Children) if (e != UndoButton && e != RedoButton && e != PostItButton && e != StickerButton && e != WrapButton) e.IsEnabled = box == null && !space || space && e == PictureButton;
    }

    /// <summary>Puts a new post-it on the note that is shown, to write on at once.</summary>
    public StuckNote? AddSticky(Point? at = null)
    {
        if (Writable is not { } e || e.AddSticky(_work.Settings.StickyColor, at) is not { } made) return null;
        PostIts.Write(made);
        return made;
    }

    private void TakeIn(StuckNote s)
    {
        if (Writable is not { } e) return;
        bool said = _work.TakeIn(_page!, s);
        e.Focus();
        if (said) SayFor(8, "Added to the top of the note. Ctrl+Z puts the post-it back.");
    }

    private void StickyBack(StuckNote s, bool back) { if (_page is { } page) _work.TakenBack(page, s, back); }

    /// <summary>Takes a post-it off the note without adding it to the text, after a question when something is on it.</summary>
    public void ThrowAway(StuckNote s)
    {
        if (Writable is not { } e || !Desk.ThrowAway(_page!, s, Sure)) return;
        e.Focus();
    }

    // Off the note and onto the desktop: where the mouse has it, or a little beside where it is
    private void PullOff(StickyLayer layer, StuckNote s, Point? at)
    {
        if (Sides.FirstOrDefault(p => p.PostIts == layer)?.Page is not { Editor.IsReadOnly: false } page || layer.ViewOf(s) is not { } view) return;
        bool held = at != null;
        var corner = at ?? view.TranslatePoint(new Point(26, -14), this);
        corner = PointToScreen(corner);
        var dpi = VisualTreeHelper.GetDpi(this);
        Desk.Put(page, s, new Point(corner.X / dpi.DpiScaleX, corner.Y / dpi.DpiScaleY), held);
        SayFor(12, "The post-it is on the desktop, and stays there when this window is closed. The arrow on it puts it back.");
    }

    private void StickyMenu(StickyView view, UIElement? below) { if (_page is { } page) Desk.MenuOf(this, page, view, below, () => TakeIn(view.Note), () => ThrowAway(view.Note)).IsOpen = true; }

    /// <summary>What a key or menu item does while a post-it is written on. It has plain text, so what is for the look of the note's text does nothing then. True when it was dealt with.</summary>
    private bool DoOnSticky(string command)
    {
        if (StickyBox is not { } box) return false;
        switch (command)
        {
            case "remind": Desk.Remind(this, _page!.Note, PostIts.Focused?.Note ?? PostIts.Views.First(v => v.Box == box).Note); return true;
            case "pastetext" or "pastemd": box.Paste(); return true;
            case "datetime": box.Put(DateTime.Now.ToString("g")); return true;
            case "date": box.Put(DateTime.Now.ToString("D")); return true;
            case "bold" or "italic" or "underline" or "strike" or "super" or "sub" or "codetext" or "clear" or "bullets" or "numbers" or "checks" or "indent" or "outdent" or "left" or "center" or "right" or "justify"
                or "kind0" or "kind1" or "kind2" or "kind3" or "kind4" or "kind5" or "rule" or "table" or "tablebutton" or "splitcell" or "picture" or "link" or "notelink" or "mark":
                SayFor(5, "A post-it has plain text only. Click in the note to do that there.");
                return true;
            default: return false;
        }
    }
}

internal static class BoxHelp
{
    /// <summary>Writes something at the caret, or over what is selected.</summary>
    public static void Put(this TextBox box, string text)
    {
        box.SelectedText = text;
        box.CaretIndex = box.SelectionStart + box.SelectionLength;
    }

    public static bool IsIn(this IInputElement? what, Visual around) => what is Visual v && (v == around || v.IsDescendantOf(around));
}
