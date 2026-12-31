using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using ReadyNotes.Core;
using ReadyNotes.Data;

namespace ReadyNotes.Views;

/// <summary>What the windows that ask for a password have in common: the boxes, and a line that says what is wrong.</summary>
public abstract class PasswordAsking : SmallWindow
{
    private readonly TextBlock _wrong = Words("");

    protected PasswordAsking(string title) : base(title, 460)
    {
        _wrong.SetResourceReference(TextBlock.ForegroundProperty, "App.Bad");
        AutomationProperties.SetLiveSetting(_wrong, AutomationLiveSetting.Assertive);
        ShowInTaskbar = false;
        PreviewKeyUp += (_, _) => ShowCaps();
        Loaded += (_, _) => ShowCaps();
    }

    /// <summary>What it says about what was typed; empty when nothing is wrong.</summary>
    public string Wrong => _wrong.Text;

    protected PasswordBox Box(string label)
    {
        var box = new PasswordBox { MaxLength = 200 };
        box.PasswordChanged += (_, _) => { if (box.Password.Length > 0) ShowCaps(); };
        Body.Children.Add(Row(label, box, 130));
        return box;
    }

    protected void SayBelow() => Body.Children.Add(_wrong);

    protected bool Say(string wrong, PasswordBox box)
    {
        _wrong.Text = wrong;
        box.Focus();
        box.SelectAll();
        return false;
    }

    private void ShowCaps()
    {
        const string caps = "Caps Lock is on.";
        if (Keyboard.IsKeyToggled(Key.CapsLock)) { if (_wrong.Text.Length == 0) _wrong.Text = caps; }
        else if (_wrong.Text == caps) _wrong.Text = "";
    }
}

/// <summary>Asks for the password of a binder until it is the right one, or that is given up.</summary>
public sealed class UnlockWindow : PasswordAsking
{
    public PasswordBox Password { get; }

    public UnlockWindow(string binder, Func<string, bool> open) : base("Unlock the binder")
    {
        Body.Children.Add(Words($"\"{binder}\" is locked. Its notes can be seen with its password."));
        Password = Box("Password");
        SayBelow();
        OkCancel("Unlock", () => Try(open));
        Loaded += (_, _) => Password.Focus();
    }

    internal bool Try(Func<string, bool> open)
    {
        if (Password.Password.Length == 0) return Say("Type the password.", Password);
        Mouse.OverrideCursor = Cursors.Wait; // it takes a moment on purpose, so that nobody can try many of them quickly
        try { if (open(Password.Password)) return true; }
        finally { Mouse.OverrideCursor = null; }
        return Say("That isn't the password.", Password);
    }
}

/// <summary>Asks for the first password of a binder or a new one, and says what that means; or for the password it has, to take it off.</summary>
public sealed class PasswordWindow : PasswordAsking
{
    private readonly Func<string, bool> _fits;
    /// <summary>The password it has now, asked for before it is changed or taken off.</summary>
    public PasswordBox? Now { get; }
    public PasswordBox? First { get; }
    public PasswordBox? Again { get; }
    /// <summary>That the user knows there is no way back without the password; only asked for the first one.</summary>
    public CheckBox? Known { get; }
    /// <summary>What was decided on; null to take it off.</summary>
    public string? Password => First?.Password;

    public PasswordWindow(Binder b, bool remove, Func<string, bool> fits) : base(remove ? "Take the password off" : b.HasPassword ? "Change the password" : "Set a password")
    {
        _fits = fits;
        if (remove) Body.Children.Add(Words($"The notes in \"{b.Name}\" can then be seen by everyone who uses this PC with your Windows sign-in, and are in new backups as they are."));
        else if (!b.HasPassword)
        {
            Body.Children.Add(Words($"The notes in \"{b.Name}\" can then only be seen with the password: in the app, in its file on this PC, in searches, older versions, reminders and new backups. The name of the binder stays readable."));
            if (!b.HasPassword) Body.Children.Add(Words("If you pinned one of them in the menu of the taskbar icon, unpin it there: Windows keeps its title.", dim: true));
            Body.Children.Add(Words("The binder is locked when you close the app, and after a while without use."));
            var warning = Words("Nobody can find out or reset the password. If you forget it, these notes are gone for good.");
            warning.FontWeight = FontWeights.SemiBold;
            Body.Children.Add(warning);
        }
        if (b.HasPassword) Now = Box("Password now");
        if (!remove)
        {
            First = Box(b.HasPassword ? "New password" : "Password");
            Again = Box("Once more");
            Body.Children.Add(Words("A few words in a row are easy to remember and hard to guess.", dim: true));
            if (!b.HasPassword)
            {
                Known = new CheckBox { Content = new TextBlock { Text = "I'll remember it, or keep it in a safe place", TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(0, 2, 0, 8) };
                Body.Children.Add(Known);
            }
        }
        SayBelow();
        OkCancel(remove ? "Take it off" : b.HasPassword ? "Change it" : "Set the password", Check);
        Loaded += (_, _) => (Now ?? First)!.Focus();
    }

    /// <summary>Whether what was typed will do; says what is wrong when not.</summary>
    public bool Check()
    {
        if (First is { } first)
        {
            if (Now is { Password.Length: 0 }) return Say("Type the password it has now.", Now);
            if (first.Password.Length == 0) return Say("Type a password.", first);
            if (Again!.Password != first.Password) return Say(Again.Password.Length == 0 ? "Type the password once more, so that a slip of the finger doesn't lock you out." : "The two aren't the same.", Again);
            if (Known is { IsChecked: not true }) { Say("Without the password these notes can't be brought back. Tick the box when you're sure.", Again); Known.Focus(); return false; }
        }
        if (Now == null) return true;
        Mouse.OverrideCursor = Cursors.Wait;
        try { if (_fits(Now.Password)) return true; }
        finally { Mouse.OverrideCursor = null; }
        return Say("That isn't the password it has now.", Now);
    }
}

/// <summary>Says that older backups still have the notes of a binder that has a password now.</summary>
public sealed class OldBackupsWindow : SmallWindow
{
    public OldBackupsWindow(string binder, int count, string folder) : base("The binder has a password now", 480)
    {
        Body.Children.Add(Words($"The notes in \"{binder}\" are sealed, and the binder is open until you lock it."));
        Body.Children.Add(Words($"{(count == 1 ? "There is a backup" : $"There are {count} backups")} from before, where these notes can still be read without the password. The app leaves {(count == 1 ? "it" : "them")} as {(count == 1 ? "it is" : "they are")}. If nobody should read them, make a new backup and then delete the older ones in the backup folder yourself."));
        AddButton("Open the folder", () => OpenFolder(this, folder));
        AddButton("OK", Close, main: true, cancel: true);
    }

    /// <summary>Shows a folder in File Explorer, or says why that can't be.</summary>
    public static void OpenFolder(Window owner, string folder)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { Log.Warn("A folder couldn't be opened", e); Dialogs.Tell(owner, "Open the folder", "The folder couldn't be opened: " + e.Message); }
    }
}
