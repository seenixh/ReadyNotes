using System.Windows;
using System.Windows.Controls;
using ReadyNotes.Data;

namespace ReadyNotes.Views;

// Comparing two notes
public partial class MainWindow
{
    /// <summary>The window in which notes are compared, while it is open.</summary>
    internal CompareWindow? Comparing { get; private set; }

    // The two that stand side by side, or else the one that is shown and one that is still to be chosen
    private void Compare() { if (Two) Compare(_first.Page?.Note, _second.Page?.Note); else Compare(_page?.Note, null); }

    private void Compare(Note? left, Note? right)
    {
        if (Comparing == null)
        {
            Comparing = new CompareWindow(_work, (a, b) => { Show(a); ShowBeside(b); }) { Owner = this };
            Comparing.Closed += (_, _) => { Comparing = null; if (IsVisible) Activate(); };
        }
        Comparing.Show(left, right);
        Comparing.Show();
        if (Comparing.WindowState == WindowState.Minimized) Comparing.WindowState = WindowState.Normal;
        Comparing.Activate();
    }

    // In the menus of notes
    private void AddCompare(ContextMenu menu, List<Note> notes)
    {
        if (notes is [var a, var b]) menu.Add("Compare the two notes", () => Compare(a, b));
        else if (notes is [var one])
        {
            if (_page?.Note is { } shown && shown != one) menu.Add("Compare with open note", () => Compare(shown, one));
            else menu.Add("Compare with...", () => Compare(one, null));
        }
    }
}
