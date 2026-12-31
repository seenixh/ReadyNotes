using System.Diagnostics;
using System.Windows;
using ReadyNotes.Core;
using ReadyNotes.Services;

namespace ReadyNotes.Views;

// New versions of the app, and its page on GitHub
public partial class MainWindow
{
    public Updates Updates { get; }
    /// <summary>The user wants the new version now.</summary>
    public event Action? InstallWanted;
    internal void Install() => InstallWanted?.Invoke();

    /// <summary>Something is going on that shouldn't be cut off.</summary>
    public bool IsBusy => _backingUp;

    private void StartUpdates()
    {
        Updates.Changed += ShowUpdate;
        Closed += (_, _) => Updates.Changed -= ShowUpdate;
        ShowUpdate();
    }

    // At the bottom of the window, as long as there is one
    private void ShowUpdate()
    {
        bool shown = Updates.Available != null && !Updates.IsSkipped;
        UpdateButton.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        if (shown) UpdateButton.Content = $"Version {Updates.Available!.Name} is available";
    }

    /// <summary>Says something at the bottom of the window for a while.</summary>
    public void Tell(string text) => SayFor(20, text);

    /// <summary>Opens a page in the browser.</summary>
    public static void Browse(string address)
    {
        if (!address.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return;
        try { Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { Log.Warn("A page couldn't be opened in the browser", e); }
    }

    /// <summary>What GitHub's form for a new problem starts with: only the versions of the app and of Windows.</summary>
    internal static string ReportAddress => $"{Updates.NewIssue}?body=" + Uri.EscapeDataString($"What happened:\n\n\nWhat I did before that:\n\n\nReady Notes {Log.Version}, {Log.WindowsText}\n(If it helps, attach the file from Help > Save logs.)\n");

    /// <summary>Opens GitHub's form for a new problem. Nothing is sent until the user does that there.</summary>
    internal static void ReportProblem(Window owner)
    {
        if (Dialogs.Confirm(owner, "Report a problem", "This opens a form on GitHub in your browser. It only has the versions of Ready Notes and Windows filled in, and nothing is sent until you send it there.\n\nAnyone can read what you write in it, and a free GitHub account is needed. The file from Help > Save logs can be attached; personal details are masked in it.", "Open the form"))
            Browse(ReportAddress);
    }
}
