using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ReadyNotes.Controls;
using ReadyNotes.Views;

namespace ReadyNotes.Tests;

/// <summary>The settings on their cards, keep on top, and how close the lists are.</summary>
public class SettingsTests
{
    private static IEnumerable<T> All<T>(DependencyObject from) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is T t) yield return t;
            foreach (var inner in All<T>(child)) yield return inner;
        }
    }

    private static SettingsWindow Open(TestApp app, string? section = null)
    {
        var w = new SettingsWindow(app.Work, section, app.Window) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
        w.Changed += () => app.Work.SaveSettings();
        w.Show(); Ui.Pump(); Ui.Wait(50);
        return w;
    }

    private static readonly string[] Sections = ["Look", "Format of the notes", "Pages", "Tabs", "Writing", "Passwords", "Backup", "Updates", "Logs", "About"];

    [Fact]
    public void Sections_and_search_lead_to_each_setting() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var w = Open(app);
        Assert.Equal(Sections, w.Listed);
        Assert.Equal("Look", w.Current);
        var scroller = All<ScrollViewer>(w).First(s => s.Content is StackPanel { Children.Count: 10 });
        var list = All<ListBox>(w).First();
        // Clicking a section goes to its card, and scrolling moves the list along
        list.SelectedIndex = 6; Ui.Pump(); Ui.Wait(50);
        var card = (FrameworkElement)((StackPanel)scroller.Content).Children[6];
        Assert.InRange(card.TranslatePoint(new Point(), scroller).Y, -2, 200);
        Assert.Equal("Backup", w.Current);
        scroller.ScrollToTop(); Ui.Pump(); Ui.Wait(50); Assert.Equal("Look", w.Current);
        scroller.ScrollToEnd(); Ui.Pump(); Ui.Wait(50); Assert.Equal("About", w.Current);
        // The search finds words of a setting, of what it is about, and says so when there is nothing
        w.SearchBox.Text = "spell"; Ui.Pump(); Assert.Equal("Check spelling", w.Listed[0]);
        w.SearchBox.Text = "dark"; Ui.Pump(); Assert.Equal("Theme", w.Listed[0]);
        w.SearchBox.Text = "margins"; Ui.Pump(); Assert.Contains(w.Listed, l => l.StartsWith("Margins, header"));
        w.SearchBox.Text = "backup folder"; Ui.Pump(); Assert.Contains("Folder", w.Listed);
        list.SelectedIndex = w.Listed.ToList().IndexOf("Folder"); Ui.Pump(); Ui.Wait(50);
        Assert.True(scroller.VerticalOffset > 100);
        w.SearchBox.Text = "qqqq"; Ui.Pump(); Assert.Empty(w.Listed);
        w.SearchBox.Text = ""; Ui.Pump(); Assert.Equal(Sections, w.Listed);
        w.Close();
        w = Open(app, "Backup"); Assert.Equal("Backup", w.Current); w.Close();
    });

    [Fact]
    public void Each_box_changes_its_setting_at_once() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var s = app.Work.Settings;
        var w = Open(app);
        CheckBox Box(string text) => All<CheckBox>(w).First(c => (c.Content as TextBlock)?.Text.StartsWith(text) == true || c.Content as string == text);
        void Flip(string text, Func<bool> now)
        {
            bool before = now();
            var box = Box(text);
            Assert.Equal(before, box.IsChecked);
            box.IsChecked = !before; box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Ui.Pump();
            Assert.Equal(!before, now());
            box.IsChecked = before; box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Ui.Pump();
            Assert.Equal(before, now());
        }
        Flip("Keep the app on top", () => s.OnTop); Flip("Show the toolbar", () => s.ShowToolbar); Flip("Show the list", () => s.ShowList); Flip("Show page breaks", () => s.ShowPages); Flip("Show the tab bar", () => s.ShowTabs);
        Flip("Check spelling", () => s.SpellCheck); Flip("Wrap long", () => s.WordWrap); Flip("Number the rows", () => s.LineNumbers); Flip("Red dots", () => s.LineDots); Flip("Format as I type", () => s.FormatAsTyped); Flip("In a picture space", () => s.PiecesGoAlong); Flip("Back up automatically", () => s.AutoBackup); Flip("Also put each note", () => s.BackupReadable);
        ComboBox Pick(string name) => All<ComboBox>(w).First(c => System.Windows.Automation.AutomationProperties.GetName(c) == name);
        Pick("Tabs in each row").SelectedIndex = 7; Assert.Equal(7, s.TabsPerRow);
        Pick("Rows before they scroll").SelectedIndex = 1; Assert.Equal(2, s.TabRowsShown);
        Pick("Backups to keep").SelectedIndex = 0; Assert.Equal(5, s.BackupsKept);
        Pick("Font").SelectedItem = "Arial"; Pick("Text size").SelectedItem = "14";
        Assert.Equal(("Arial", 14), (s.Font, s.FontSize)); Assert.Single(app.Work.FormatHistory);
        w.Close();
    });

    [Fact]
    public void Keep_on_top_is_one_click_away() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var pin = (ToggleButton)app.Window.FindName("PinButton");
        foreach (var n in app.Work.Tabs.ToList()) app.Window.CloseTab(n);
        Ui.Pump(); Assert.True(pin.IsVisible); Assert.True(pin.IsEnabled); // also without a note
        void Click() { pin.IsChecked = pin.IsChecked != true; pin.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Ui.Pump(); }
        Click(); Assert.True(app.Window.Topmost); Assert.True(pin.IsChecked); Assert.True(((MenuItem)app.Window.FindName("OnTopItem")).IsChecked);
        Click(); Assert.False(app.Window.Topmost); Assert.False(pin.IsChecked);
        app.Window.Do("ontop"); Assert.True(pin.IsChecked); app.Window.Do("ontop");
    });

    [Fact]
    public void Lists_that_drop_down_are_close_together() => Ui.Run(() =>
    {
        using var app = new TestApp();
        app.Window.Do("new"); Ui.Pump();
        foreach (var name in new[] { "KindBox", "FontBox", "SizeBox" })
        {
            var box = (ComboBox)app.Window.FindName(name);
            box.IsDropDownOpen = true; Ui.Pump(); Ui.Wait(100);
            var rows = Enumerable.Range(0, 6).Select(i => (FrameworkElement)box.ItemContainerGenerator.ContainerFromIndex(i)).Where(r => r != null).ToList();
            Assert.True(rows.Count >= 5);
            foreach (var r in rows) Assert.InRange(r.ActualHeight + r.Margin.Top + r.Margin.Bottom, 18, 25);
            box.IsDropDownOpen = false; Ui.Pump();
        }
    });
}
