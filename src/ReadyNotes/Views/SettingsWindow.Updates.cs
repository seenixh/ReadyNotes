using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using ReadyNotes.Core;
using ReadyNotes.Services;

namespace ReadyNotes.Views;

// The card about new versions
public sealed partial class SettingsWindow
{
    private void UpdatesCard()
    {
        var updates = _main.Updates;
        CheckBox itself = null!, alone = null!;
        Card("Updates", "new version upgrade github download install");
        Caption("New versions of Ready Notes are published on GitHub. The app can look for them and install one for you. Your notes and settings stay as they are.");

        var status = Words("", dim: true);
        status.Margin = new Thickness(0);
        var version = Words($"This is version {Releases.Text(updates.Current)}");
        (version.FontWeight, version.Margin) = (FontWeights.SemiBold, new Thickness(0, 0, 0, 1));
        var check = new Button { Content = "Check for updates", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        check.Click += async (_, _) => await updates.Check();
        var words = new StackPanel();
        words.Children.Add(version);
        words.Children.Add(status);
        var row = new DockPanel();
        DockPanel.SetDock(check, Dock.Right);
        row.Children.Add(check);
        row.Children.Add(words);
        Setting("Check for updates", row, "version now look");

        // A new version: what is new in it, and what can be done about it
        var title = Words("");
        (title.FontWeight, title.FontSize) = (FontWeights.SemiBold, 15);
        var notes = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 210, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 0, 0, 10) };
        AutomationProperties.SetName(notes, "What is new");
        var progress = new ProgressBar { Height = 4, Maximum = 1, Margin = new Thickness(0, 0, 0, 10) };
        AutomationProperties.SetName(progress, "Download");
        var install = new Button { Margin = new Thickness(0, 0, 8, 6) };
        install.SetResourceReference(StyleProperty, "AccentButtonStyle");
        install.Click += (_, _) => { if (updates.IsDownloading) updates.CancelDownload(); else _main.Install(); };
        var page = new Button { Content = "Release page", ToolTip = "Its page on GitHub, with the installer", Margin = new Thickness(0, 0, 8, 6) };
        page.Click += (_, _) => { if (updates.Available is { } a) MainWindow.Browse(a.Page); };
        var skip = new Button { ToolTip = "It isn't mentioned any more, and is never installed by itself", Margin = new Thickness(0, 0, 8, 6) };
        skip.Click += (_, _) => updates.Skip(!updates.IsSkipped);
        var buttons = new WrapPanel();
        foreach (var b in new[] { install, page, skip }) buttons.Children.Add(b);
        var how = Words("", dim: true);
        how.Margin = new Thickness(0);
        var inside = new StackPanel();
        foreach (var e in new UIElement[] { title, notes, progress, buttons, how }) inside.Children.Add(e);
        var box = new Border { Child = inside, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 4, 0, 10) };
        box.SetResourceReference(Border.BorderBrushProperty, "App.Line");
        box.SetResourceReference(Border.BackgroundProperty, "App.Hover");
        _card.Children.Add(box);
        var problem = Words("");
        problem.SetResourceReference(TextBlock.ForegroundProperty, "App.Bad");
        _card.Children.Add(problem);

        itself = Check("Check for updates automatically", _s.CheckForUpdates, on => { _s.CheckForUpdates = on; Show(); }, "background daily");
        Caption("About once a day, in the background.", 24);
        alone = Check("Install updates by themselves", _s.InstallUpdates, on => { _s.InstallUpdates = on; Show(); }, "automatic background silent");
        Caption("A new version is downloaded, checked, and put in with nothing to click: when you close the app, as Windows starts it, or when the PC wasn't touched for 15 minutes and the app isn't in front. It waits while a binder with a password is open, another window of the app is open, or a reminder is due. Off: the bottom of the window says that there is a new version, and nothing is downloaded until you choose to here.", 24);
        var sends = Words("What a check sends: only a request to GitHub for the newest release, like opening its page in a browser. Nothing about you, this PC or your notes. The app uses the internet for nothing else.", dim: true);
        Caption(sends);
        ButtonRow(("Ready Notes on GitHub", "The source, open for anyone to read and build", () => MainWindow.Browse(Updates.Repository)), ("All releases", "Every version, with what changed", () => MainWindow.Browse(Updates.AllReleases)));

        updates.Changed += Show;
        Closed += (_, _) => updates.Changed -= Show;
        Show();

        void Show()
        {
            static Visibility If(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;
            status.Text = updates.Status + (updates is { IsChecking: false, Available: null } && _s.LastUpdateCheck != null && updates.Status.StartsWith("Last", StringComparison.Ordinal) ? " This is the newest version." : "");
            check.IsEnabled = !updates.IsChecking && !updates.IsDownloading;
            alone.IsEnabled = itself.IsChecked == true;
            (problem.Text, problem.Visibility) = (updates.Problem ?? "", If(updates.Problem != null));
            box.Visibility = If(updates.Available != null);
            if (updates.Available is not { } a) return;
            title.Text = $"Version {a.Name} is available" + (updates.IsSkipped ? " (skipped)" : "");
            var plain = Releases.Plain(a.Notes);
            if (notes.Text != plain) notes.Text = plain;
            notes.Visibility = If(plain.Length > 0);
            (progress.Value, progress.Visibility) = (updates.Progress, If(updates.IsDownloading));
            install.Content = updates.IsDownloading ? $"Cancel ({updates.Progress:P0})" : !updates.IsInstalled ? "Get it from GitHub" : updates.Ready?.Version == a.Version ? "Install and restart" : "Download and install";
            skip.Content = updates.IsSkipped ? "Don't skip it" : "Skip this version";
            skip.IsEnabled = !updates.IsDownloading;
            how.Text = !updates.IsInstalled ? "This copy wasn't put here by the installer, so it can't update itself."
                : updates.MayGoInByItself(a.Version) ? "It goes in by itself later, or now with the button. The app closes for a few seconds and opens again." : "The app closes for a few seconds and opens again.";
        }
    }
}
