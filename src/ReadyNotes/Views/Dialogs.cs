using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;
using ReadyNotes.Editing;
using ReadyNotes.Services;

namespace ReadyNotes.Views;

/// <summary>What the app's small windows have in common: contents above, buttons at the lower right.</summary>
public class SmallWindow : Window
{
    protected StackPanel Body { get; } = new();
    protected StackPanel Buttons { get; } = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };

    public SmallWindow(string title, double width)
    {
        Title = title;
        Width = width;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        UseLayoutRounding = true;
        FontSize = 13;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "App.Back");
        SetResourceReference(ForegroundProperty, "App.Text");
        Lay(Body);
        SourceInitialized += (_, _) => Theme.Frame(this);
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; if (!Escaped()) Close(); } };
    }

    /// <summary>Esc was pressed; true when that means something else here than closing the window.</summary>
    protected virtual bool Escaped() => false;

    /// <summary>Fills the window with this, above the buttons.</summary>
    protected void Lay(UIElement contents)
    {
        if (Buttons.Parent is DockPanel old) old.Children.Clear();
        var all = new DockPanel { Margin = new Thickness(20, 18, 20, 18) };
        DockPanel.SetDock(Buttons, Dock.Bottom);
        Buttons.Margin = new Thickness(0, 18, 0, 0);
        all.Children.Add(Buttons);
        all.Children.Add(contents);
        Content = all;
    }

    protected Button AddButton(string text, Action click, bool main = false, bool cancel = false)
    {
        var b = new Button { Content = text, MinWidth = 88, Padding = new Thickness(12, 5, 12, 6), Margin = new Thickness(8, 0, 0, 0), IsDefault = main, IsCancel = cancel };
        b.Click += (_, _) => click();
        Buttons.Children.Add(b);
        return b;
    }

    protected void OkCancel(string ok, Func<bool>? check = null)
    {
        AddButton(ok, () => { if (check == null || check()) DialogResult = true; }, main: true);
        AddButton("Cancel", Close, cancel: true);
    }

    protected static TextBlock Words(string text, bool dim = false, double top = 0)
    {
        var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 8) };
        t.SetResourceReference(TextBlock.ForegroundProperty, dim ? "App.Dim" : "App.Text");
        if (dim) t.FontSize = 12;
        return t;
    }

    protected static TextBlock Head(string text, double top = 0)
    {
        var t = Words(text, top: top);
        (t.FontSize, t.FontWeight) = (15, FontWeights.SemiBold);
        return t;
    }

    protected static DockPanel Row(string label, FrameworkElement control, double width = 190)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        row.Children.Add(new Label { Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap }, Width = width, Padding = new Thickness(0, 4, 8, 4), VerticalAlignment = VerticalAlignment.Center, Target = control });
        System.Windows.Automation.AutomationProperties.SetName(control, label);
        row.Children.Add(control);
        return row;
    }
}

public static class Dialogs
{
    private sealed class Box : SmallWindow
    {
        public readonly TextBox? Input;

        public Box(string title, string text, string? input, string ok, bool cancel) : base(title, 440)
        {
            Body.Children.Add(Words(text));
            if (input != null)
            {
                Input = new TextBox { Text = input, Margin = new Thickness(0, 4, 0, 0) };
                System.Windows.Automation.AutomationProperties.SetName(Input, title);
                Body.Children.Add(Input);
                Loaded += (_, _) => { Input.Focus(); Input.SelectAll(); };
            }
            if (cancel) OkCancel(ok); else AddButton(ok, () => DialogResult = true, main: true, cancel: true);
        }
    }

    public static void Tell(Window owner, string title, string text) => new Box(title, text, null, "OK", false) { Owner = owner }.ShowDialog();
    public static bool Confirm(Window owner, string title, string text, string ok) => new Box(title, text, null, ok, true) { Owner = owner }.ShowDialog() == true;
    public static string? Ask(Window owner, string title, string text, string value) => new Box(title, text, value, "OK", true) { Owner = owner } is var b && b.ShowDialog() == true ? b.Input!.Text.Trim() : null;
}

/// <summary>A binder's name and color.</summary>
public sealed class BinderWindow : SmallWindow
{
    private readonly TextBox _name;
    public string BinderName => _name.Text.Trim();
    public string? Color { get; private set; }

    public BinderWindow(string name, string? color, bool isNew) : base(isNew ? "New binder" : "Change the binder", 440)
    {
        Color = color;
        if (isNew) Body.Children.Add(Words("A binder is a set of notes with tabs of its own, for example one for each project."));
        _name = new TextBox { Text = name, MaxLength = 60 };
        Body.Children.Add(Row("Name", _name, 70));
        var colors = new WrapPanel();
        foreach (var c in Workspace.Colors)
        {
            var b = new RadioButton { Style = (Style)Application.Current.FindResource("Flat"), GroupName = "Color", IsChecked = c == color, Focusable = true, Content = new System.Windows.Shapes.Ellipse { Width = 18, Height = 18, Fill = NoteColor.Brush(c) } };
            b.Checked += (_, _) => Color = c;
            colors.Children.Add(b);
        }
        Body.Children.Add(Row("Color", colors, 70));
        OkCancel(isNew ? "Create" : "OK", () => { if (BinderName.Length > 0) return true; _name.Focus(); return false; });
        Loaded += (_, _) => { _name.Focus(); _name.SelectAll(); };
    }
}

/// <summary>Picks one of the binders.</summary>
public sealed class PickWindow : SmallWindow
{
    public Binder? Picked { get; private set; }

    public PickWindow(string title, string text, List<Binder> binders, string ok) : base(title, 460)
    {
        Body.Children.Add(Words(text));
        var box = new ComboBox { ItemsSource = binders, DisplayMemberPath = nameof(Binder.Name), SelectedIndex = 0 };
        box.SelectionChanged += (_, _) => Picked = box.SelectedItem as Binder;
        Picked = binders[0];
        Body.Children.Add(Row("Move the notes to", box, 130));
        OkCancel(ok);
    }
}

public enum BringIn { Cancel, OwnTab, ThisTab }

/// <summary>Asks where the text of files that were dropped or pasted goes: once for all of them.</summary>
public sealed class BringInWindow : SmallWindow
{
    public BringIn Choice { get; private set; }

    public BringInWindow(IReadOnlyList<string> files, string tab) : base(files.Count == 1 ? "Add a text file" : $"Add {files.Count} text files", 500)
    {
        bool one = files.Count == 1;
        Body.Children.Add(Words(one ? $"Where should the text of \"{Path.GetFileName(files[0])}\" go?" : $"Where should the text of these {files.Count} files go?\n\n{string.Join("\n", files.Take(6).Select(Path.GetFileName))}{(files.Count > 6 ? $"\nand {files.Count - 6} more" : "")}"));
        Body.Children.Add(Words($"This tab is \"{tab}\". The {(one ? "file itself stays as it is" : "files themselves stay as they are")}.", dim: true));
        AddButton(one ? "Make it its own tab" : "Make each its own tab", () => { Choice = BringIn.OwnTab; DialogResult = true; }, main: true);
        AddButton("Add to this tab", () => { Choice = BringIn.ThisTab; DialogResult = true; });
        AddButton("Cancel", Close, cancel: true);
    }
}

public sealed class LinkWindow : SmallWindow
{
    private readonly TextBox _words, _address;
    public string LinkText => _words.Text;
    public string? Address { get; private set; }

    public LinkWindow(string words, string? address, bool hasWords) : base(address == null ? "Link" : "Change the link", 460)
    {
        _words = new TextBox { Text = words, IsEnabled = !hasWords };
        _address = new TextBox { Text = address ?? "" };
        Body.Children.Add(Row("Text", _words, 90));
        Body.Children.Add(Row("Web address", _address, 90));
        var problem = Problem("This isn't a web or mail address.");
        problem.Visibility = Visibility.Collapsed;
        Body.Children.Add(problem);
        OkCancel("OK", () =>
        {
            Address = Whole(_address.Text);
            if (Address != null) return true;
            problem.Visibility = Visibility.Visible;
            _address.Focus();
            return false;
        });
        Loaded += (_, _) => { _address.Focus(); _address.SelectAll(); };
    }

    private static TextBlock Problem(string text) { var t = Words(text); t.SetResourceReference(TextBlock.ForegroundProperty, "App.Bad"); return t; }

    /// <summary>What was typed as a whole address: "example.com" → "https://example.com". Null when it isn't one.</summary>
    public static string? Whole(string text)
    {
        text = text.Trim();
        if (text.Length == 0 || text.Any(char.IsWhiteSpace)) return null;
        if (!text.Contains("://") && !text.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) text = text.Contains('@') && !text.Contains('/') ? "mailto:" + text : "https://" + text;
        return Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "mailto" && (uri.Scheme == "mailto" || uri.Host.Length > 0) ? text : null;
    }
}

public sealed class TableWindow : SmallWindow
{
    private readonly ComboBox _rows = Numbers(20, 3), _columns = Numbers(10, 3);
    public int Rows => _rows.SelectedIndex + 1;
    public int ColumnCount => _columns.SelectedIndex + 1;

    public TableWindow() : base("Insert a table", 300)
    {
        Body.Children.Add(Row("Rows", _rows, 90));
        Body.Children.Add(Row("Columns", _columns, 90));
        OkCancel("Insert");
    }

    internal static ComboBox Numbers(int to, int now) => new() { ItemsSource = Enumerable.Range(1, to).ToList(), SelectedIndex = now - 1 };
}

public sealed class SplitWindow : SmallWindow
{
    private readonly ComboBox _columns, _rows;
    public int ColumnCount => _columns.SelectedIndex + 1;
    public int Rows => _rows.SelectedIndex + 1;

    /// <summary>Asks into how many cells one is split. One that was merged falls apart into as many as it was.</summary>
    public SplitWindow(int columns, int rows) : base("Split the cell", 330)
    {
        bool merged = columns > 1 || rows > 1;
        _columns = TableWindow.Numbers(10, merged ? Math.Min(10, columns) : 2);
        _rows = TableWindow.Numbers(20, merged ? Math.Min(20, rows) : 1);
        Body.Children.Add(Row("Columns", _columns, 90));
        Body.Children.Add(Row("Rows", _rows, 90));
        Body.Children.Add(Words("What is written in the cell stays in the first part.", dim: true, top: 2));
        OkCancel("Split", () => ColumnCount * Rows > 1);
    }
}

public sealed class SaveAllWindow : SmallWindow
{
    private readonly ComboBox _format = new() { ItemsSource = Exporter.Formats.Select(f => f.Name).ToList(), SelectedIndex = 1 };
    private readonly CheckBox _binders = new() { Content = "Notes of all binders", IsChecked = true }, _archive = new() { Content = "Archived notes too", IsChecked = true, Margin = new Thickness(0, 6, 0, 0) };
    public string Extension => Exporter.Formats[_format.SelectedIndex].Extension;
    public bool AllBinders => _binders.IsChecked == true;
    public bool WithArchive => _archive.IsChecked == true;

    public SaveAllWindow(Workspace work) : base("Save all notes to files", 420)
    {
        Body.Children.Add(Words("Writes each note to a file of its own. To be able to bring notes back into the app, make a backup instead."));
        Body.Children.Add(Row("Kind of file", _format, 100));
        _binders.Visibility = work.Binders.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        Body.Children.Add(_binders);
        Body.Children.Add(_archive);
        OkCancel("Choose a folder...");
    }
}

public sealed class RestoreWindow : SmallWindow
{
    private readonly RadioButton _missing, _all;
    public bool Everything => _all.IsChecked == true;

    public RestoreWindow(Backup.Contents inside, int now) : base("Restore from a backup", 480)
    {
        Body.Children.Add(Words($"This backup has {inside.Notes} notes in {inside.Binders} {(inside.Binders == 1 ? "binder" : "binders")}{(inside.Newest is { } at ? $", last changed {at:f}" : "")}."));
        _missing = new RadioButton { Content = Words($"Bring back the {inside.Missing} notes that aren't in the app any more. The {now} notes in the app stay as they are."), IsChecked = inside.Missing > 0, IsEnabled = inside.Missing > 0, VerticalContentAlignment = VerticalAlignment.Top };
        _all = new RadioButton { Content = Words($"Replace everything in the app with the backup. The {now} notes in the app now are put in a safety copy first."), IsChecked = inside.Missing == 0, VerticalContentAlignment = VerticalAlignment.Top };
        if (inside.Missing == 0) Body.Children.Add(Words("Every note in it is in the app too.", dim: true));
        Body.Children.Add(_missing);
        Body.Children.Add(_all);
        OkCancel("Restore");
    }
}

/// <summary>The words the user added to the spell checker.</summary>
public sealed class WordsWindow : SmallWindow
{
    public WordsWindow(SpellDictionary words) : base("My words", 380)
    {
        Body.Children.Add(Words("The spell checker takes these words as right. Right-click a word in a note to add it here."));
        var add = new TextBox();
        var addRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var addButton = new Button { Content = "Add", Margin = new Thickness(8, 0, 0, 0), IsDefault = true };
        DockPanel.SetDock(addButton, Dock.Right);
        addRow.Children.Add(addButton);
        addRow.Children.Add(add);
        System.Windows.Automation.AutomationProperties.SetName(add, "New word");
        Body.Children.Add(addRow);
        var list = new ListBox { Height = 240, SelectionMode = SelectionMode.Extended };
        void Fill() => list.ItemsSource = words.Words.ToList();
        Fill();
        addButton.Click += (_, _) => { foreach (var w in add.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) words.Add(w); add.Clear(); add.Focus(); Fill(); };
        Body.Children.Add(list);
        AddButton("Remove", () => { foreach (var w in list.SelectedItems.Cast<string>().ToList()) words.Remove(w); Fill(); });
        AddButton("Close", Close, cancel: true);
        Loaded += (_, _) => add.Focus();
    }
}

public sealed class KeysWindow : SmallWindow
{
    private static readonly (string Head, (string Keys, string What)[] Rows)[] Groups =
    [
        ("Notes and tabs", [("Ctrl+T", "New note"), ("Ctrl+W", "Close the tab (the note stays)"), ("Ctrl+Shift+T", "Reopen the closed tab"), ("Ctrl+Tab", "Next tab"), ("Ctrl+1 to 9", "Go to a tab"), ("Alt+1 to 9", "Switch to a binder"), ("F2", "Rename the note, folder or binder"), ("Alt+Up, Alt+Down", "Move it up or down in the list"), ("F9", "List of notes on or off"), ("Shift+F9", "Tab bar on or off"), ("F4", "Two notes side by side, or one")]),
        ("Finding", [("Ctrl+F", "Find in this note"), ("F3, Shift+F3", "Next, previous"), ("Ctrl+H", "Replace"), ("Ctrl+M", "Mark this row"), ("Ctrl+Shift+M", "Go to the next marked row"), ("Ctrl+Shift+F", "Search all notes")]),
        ("Copying", [("Ctrl+Shift+V", "Paste as plain text"), ("Ctrl+Alt+V", "Paste Markdown as formatted text"), ("Ctrl+S", "Save to a file"), ("Ctrl+P", "Print"), ("Ctrl+O", "Open files as notes")]),
        ("Text", [("Ctrl+B, I, U", "Bold, italic, underline"), ("Ctrl+Shift+S", "Strikethrough"), ("Ctrl+E", "Code font"), ("Ctrl+Alt+1 to 3", "Headings"), ("Ctrl+Alt+4, 5", "Quote, code block"), ("Ctrl+Alt+0", "Ordinary text"), ("Ctrl+Space", "Clear formatting"), ("Ctrl+K", "Link"), ("Ctrl+Shift+K, [[", "Link to a note"), ("F6", "Put a post-it on the note"), ("Shift+F6", "Stamp stickers")]),
        ("Lists", [("Ctrl+Shift+L", "Bullets"), ("Ctrl+Shift+N", "Numbering"), ("Ctrl+Shift+X", "Checklist"), ("Tab, Shift+Tab", "Move in, move out")]),
        ("In a picture space", [("Arrow keys", "Move what is selected (Shift: 10 steps)"), ("Shift while dragging", "Straight, square, or steps of 15 degrees"), ("Alt while dragging", "Don't snap to the others"), ("Ctrl+D, Del", "Duplicate, delete"), ("Ctrl+], Ctrl+[", "Bring forward, send backward"), ("Enter", "Edit the text box, or insert a line below the space"), ("Esc", "Back to the text, step by step")]),
        ("View and tools", [("Ctrl+wheel", "Zoom"), ("Alt+Z", "Word wrap"), ("F8", "Line numbers"), ("Ctrl+Shift+P", "Page breaks"), ("Ctrl+F9", "Headings of the note"), ("Ctrl+Shift+R", "Remind me of this note"), ("F7", "Spell check"), ("F5, Shift+F5", "Date and time, date"), ("Ctrl+Shift+H", "Version history"), ("Ctrl+Shift+D", "Compare notes"), ("Ctrl+,", "Settings")]),
    ];

    public KeysWindow() : base("Keyboard shortcuts", 760)
    {
        var columns = new UniformGrid { Columns = 2 };
        foreach (var side in new[] { Groups.Where((_, i) => i % 2 == 0), Groups.Where((_, i) => i % 2 == 1) })
        {
            var stack = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
            foreach (var (head, rows) in side)
            {
                stack.Children.Add(Head(head, stack.Children.Count == 0 ? 0 : 10));
                foreach (var (keys, what) in rows)
                {
                    var row = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
                    var k = new TextBlock { Text = keys, Width = 120, FontSize = 12.5 };
                    k.SetResourceReference(TextBlock.ForegroundProperty, "App.Dim");
                    row.Children.Add(k);
                    row.Children.Add(new TextBlock { Text = what, FontSize = 12.5 });
                    stack.Children.Add(row);
                }
            }
            columns.Children.Add(stack);
        }
        Body.Children.Add(columns);
        Body.Children.Add(Words("At the start of a line, \"# \", \"- \", \"1. \", \"[] \" and \"> \" turn into a heading, bullet, number, box and quote. Three ` and Enter start a code block, three - and Enter draw a line.", dim: true, top: 12));
        AddButton("Close", Close, main: true, cancel: true);
    }
}

/// <summary>The app's log, to look at and to save for a report.</summary>
public sealed class LogsWindow : SmallWindow
{
    public LogsWindow(Workspace work) : base("Logs", 860)
    {
        SizeToContent = SizeToContent.Manual;
        Height = 560;
        ResizeMode = ResizeMode.CanResize;
        var all = new DockPanel();
        var intro = Words("What the app did and what went wrong, for reporting a problem. Names, addresses and folders are masked, and what your notes say is never in here.");
        DockPanel.SetDock(intro, Dock.Top);
        all.Children.Add(intro);
        var text = new TextBox { Text = Log.ReadAll(), IsReadOnly = true, FontFamily = new FontFamily("Consolas"), FontSize = 12, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, AcceptsReturn = true, VerticalContentAlignment = VerticalAlignment.Top };
        System.Windows.Automation.AutomationProperties.SetName(text, "Log");
        all.Children.Add(text);
        Lay(all);
        AddButton("Save logs...", () => SaveLogs(this, work), main: true);
        AddButton("Refresh", () => { text.Text = Log.ReadAll(); text.ScrollToEnd(); });
        AddButton("Close", Close, cancel: true);
        Loaded += (_, _) => text.ScrollToEnd();
    }

    public static void SaveLogs(Window owner, Workspace work)
    {
        var d = new Microsoft.Win32.SaveFileDialog { Title = "Save logs", FileName = LogReport.FileName, Filter = "Text file (*.txt)|*.txt", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) };
        if (d.ShowDialog(owner) != true) return;
        try
        {
            LogReport.Save(d.FileName, work, owner);
            Dialogs.Tell(owner, "Save logs", $"The logs were saved to:\n{d.FileName}\n\nPersonal details are masked. You can look through the file before you send it.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("The logs couldn't be saved", e);
            Dialogs.Tell(owner, "Save logs", $"The logs couldn't be saved there.\n\n{e.Message}");
        }
    }
}

/// <summary>What a note said before, to look at and to go back to.</summary>
public sealed class HistoryWindow : SmallWindow
{
    public NoteDoc? Picked { get; private set; }
    public bool AsNewNote { get; private set; }

    public HistoryWindow(Workspace work, Note note) : base("Version history", 900)
    {
        SizeToContent = SizeToContent.Manual;
        Height = 600;
        ResizeMode = ResizeMode.CanResize;
        var versions = work.Store.Versions(note.Id);
        var all = new DockPanel();
        var intro = Words(versions.Count == 0 ? "There are no older versions of this note yet. One is kept every few minutes while you write, and whenever much of a note is deleted at once."
            : $"Older versions of \"{note.Title}\". Going back keeps what the note says now as a version too.");
        DockPanel.SetDock(intro, Dock.Top);
        all.Children.Add(intro);
        var list = new ListBox { Width = 230, Margin = new Thickness(0, 0, 12, 0) };
        foreach (var v in versions) list.Items.Add(new ListBoxItem { Content = $"{v.Taken.ToLocalTime():g}\n{MainWindow.Words(v.Text):N0} words", Tag = v });
        DockPanel.SetDock(list, Dock.Left);
        all.Children.Add(list);
        var view = new NoteEditor(work.Store, work.LookOf(note)) { IsReadOnly = true };
        var paper = new Grid();
        paper.Children.Add(view);
        paper.Children.Add(new StickyLayer { Editor = view });
        paper.Children.Add(new StickerLayer { Editor = view });
        all.Children.Add(new Border { Child = paper, BorderThickness = new Thickness(1), BorderBrush = (Brush)Application.Current.FindResource("App.Line") });
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is not ListBoxItem { Tag: NoteVersion v }) return;
            try { Picked = DocXml.Read(work.Store.VersionDoc(v.Id)); }
            catch (System.Xml.XmlException) { Picked = NoteDoc.FromText(v.Text); }
            view.Load(Picked);
        };
        Lay(all);
        var back = AddButton("Go back to this version", () => DialogResult = true);
        var copy = AddButton("Open as a new note", () => { AsNewNote = true; DialogResult = true; });
        AddButton("Close", () => { Picked = null; Close(); }, cancel: true);
        back.IsEnabled = copy.IsEnabled = versions.Count > 0;
        if (versions.Count > 0) list.SelectedIndex = 0;
    }
}

/// <summary>How a note will look on paper, and the button that prints it.</summary>
public sealed class PrintWindow : SmallWindow
{
    private readonly NoteDoc _doc, _withStickies;
    private readonly string _title;
    private readonly NoteLook _look;
    private readonly INoteImages _images;
    private readonly PagesView _view = new();
    private PageSetup _page;
    private readonly CheckBox _withTitle = new() { Content = "Title on each page", IsChecked = true }, _numbers = new() { Content = "Page numbers", IsChecked = true, Margin = new Thickness(0, 6, 0, 0) };
    private readonly CheckBox _stickies = new() { Content = "Post-its, below the text", IsChecked = true, Margin = new Thickness(0, 6, 0, 0) };
    private readonly ComboBox _scale = new() { ItemsSource = new[] { "70%", "80%", "90%", "100%", "110%", "125%", "150%" }, SelectedIndex = 3 };
    private readonly TextBlock _count = Words("", dim: true);
    private static readonly double[] Scales = [0.7, 0.8, 0.9, 1, 1.1, 1.25, 1.5];

    /// <param name="change">Lets the user change the note's pages; gives the new ones, or null when they stay.</param>
    public PrintWindow(NoteDoc doc, string title, NoteLook look, INoteImages images, PageSetup page, Func<Window, PageSetup?>? change = null) : base("Print", 900)
    {
        (_doc, _title, _look, _images, _page) = (doc, title, look, images, page);
        _withStickies = doc.WithStickiesBelow();
        SizeToContent = SizeToContent.Manual;
        Height = 700;
        ResizeMode = ResizeMode.CanResize;
        var all = new DockPanel();
        var side = new StackPanel { Width = 190, Margin = new Thickness(0, 0, 16, 0) };
        DockPanel.SetDock(side, Dock.Left);
        side.Children.Add(_withTitle);
        side.Children.Add(_numbers);
        if (_withStickies != doc) side.Children.Add(_stickies);
        var size = Row("Text size", _scale, 80);
        size.Margin = new Thickness(0, 12, 0, 10);
        side.Children.Add(size);
        if (change != null)
        {
            var setup = new Button { Content = "Page setup...", ToolTip = "Margins, paper, header and footer", Margin = new Thickness(0, 0, 0, 12) };
            setup.Click += (_, _) => { if (change(this) is { } changed) { _page = changed; Preview(); } };
            side.Children.Add(setup);
        }
        side.Children.Add(_count);
        side.Children.Add(Words("The next window lets you pick the printer. For a PDF file, use File > Save as PDF.", dim: true));
        all.Children.Add(side);
        _view.Counted += text => _count.Text = text;
        all.Children.Add(_view);
        Lay(all);
        AddButton("Print...", Print, main: true);
        AddButton("Close", Close, cancel: true);
        _withTitle.Click += (_, _) => Preview();
        _numbers.Click += (_, _) => Preview();
        _stickies.Click += (_, _) => Preview();
        _scale.SelectionChanged += (_, _) => Preview();
        Preview();
    }

    private NoteDoc Printed => _stickies.IsChecked == true ? _withStickies : _doc;

    private PrintSetup Setup => new(_withTitle.IsChecked == true, _numbers.IsChecked == true, Scales[_scale.SelectedIndex]);

    private void Preview()
    {
        // The note's own header stands where the title would, and its footer in place of the number
        (_withTitle.IsEnabled, _numbers.IsEnabled) = (_page.Header.Length == 0, _page.Footer.Length == 0);
        _withTitle.ToolTip = _withTitle.IsEnabled ? null : "This note has a header of its own";
        _numbers.ToolTip = _numbers.IsEnabled ? null : "This note has a footer of its own";
        var (page, setup, doc) = (_page, Setup, Printed);
        _view.Show(() => new NotePages(doc, _title, _look, _images, page, page.Sheet, setup));
    }

    private static System.Printing.PageMediaSizeName SizeOf(string paper) => paper switch
    {
        "A4" => System.Printing.PageMediaSizeName.ISOA4, "A5" => System.Printing.PageMediaSizeName.ISOA5, "Legal" => System.Printing.PageMediaSizeName.NorthAmericaLegal, _ => System.Printing.PageMediaSizeName.NorthAmericaLetter,
    };

    private void Print()
    {
        try
        {
            var d = new PrintDialog { UserPageRangeEnabled = true };
            try { d.PrintTicket.PageMediaSize = new System.Printing.PageMediaSize(SizeOf(_page.PaperName)); }
            catch (Exception e) when (e is System.Printing.PrintSystemException or InvalidOperationException) { Log.Warn("The usual printer has no settings", e); }
            if (d.ShowDialog() != true) return;
            var paper = d.PrintableAreaWidth > 100 && d.PrintableAreaHeight > 100 ? new Size(d.PrintableAreaWidth, d.PrintableAreaHeight) : _page.Sheet;
            System.Windows.Documents.DocumentPaginator pages = new NotePages(Printed, _title, _look, _images, _page, paper, Setup);
            if (d.PageRangeSelection == PageRangeSelection.UserPages) pages = new SomePages(pages, d.PageRange);
            d.PrintDocument(pages, _title);
            Log.Info($"Printed a note: {pages.PageCount} pages");
            Close();
        }
        catch (Exception e) when (e is System.Printing.PrintSystemException or System.Runtime.InteropServices.COMException or InvalidOperationException or IOException or System.ComponentModel.Win32Exception or ArgumentException)
        {
            Log.Error("Printing went wrong", e);
            Dialogs.Tell(this, "Print", $"The note couldn't be printed.\n\n{e.Message}");
        }
    }

    private sealed class SomePages(System.Windows.Documents.DocumentPaginator all, PageRange range) : System.Windows.Documents.DocumentPaginator
    {
        private readonly int _from = Math.Clamp(range.PageFrom - 1, 0, Math.Max(0, all.PageCount - 1)), _to = Math.Clamp(range.PageTo - 1, 0, Math.Max(0, all.PageCount - 1));
        public override System.Windows.Documents.DocumentPage GetPage(int number) => all.GetPage(_from + number);
        public override bool IsPageCountValid => true;
        public override int PageCount => _to - _from + 1;
        public override Size PageSize { get => all.PageSize; set => all.PageSize = value; }
        public override System.Windows.Documents.IDocumentPaginatorSource Source => all.Source;
    }
}

/// <summary>Picks the note a link goes to: some letters of its name find it, and a name that no note has can become a new one.</summary>
public sealed class NotePickWindow : SmallWindow
{
    private readonly TextBox _words = new() { MaxLength = 200 };
    private readonly ListBox _list = new() { Height = 300, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Workspace _work;
    private readonly Note? _from;

    public Note? Picked { get; private set; }
    /// <summary>The name of a note to make, when none was picked.</summary>
    public string? NewTitle { get; private set; }

    private readonly bool _compares;
    private bool _wantsFile;

    /// <summary>Asks which note to compare with another one, or whether a file is wanted instead.</summary>
    internal static (Note? Note, bool File) ForComparing(Workspace work, Note? other, Window owner)
    {
        var w = new NotePickWindow(work, "", other, compares: true) { Owner = owner };
        return w.ShowDialog() == true ? (w.Picked, w._wantsFile) : default;
    }

    public NotePickWindow(Workspace work, string words, Note? from, bool compares = false) : base(compares ? "Choose a note to compare" : "Link to a note", 480)
    {
        (_work, _from, _compares) = (work, from, compares);
        System.Windows.Automation.AutomationProperties.SetName(_words, "Name of the note");
        System.Windows.Automation.AutomationProperties.SetName(_list, "Notes");
        Body.Children.Add(Words(compares ? "Type some letters of the note's name, or open a file." : "Type some letters of the note's name. Its name goes into this note, and a click on it goes there."));
        Body.Children.Add(_words);
        Body.Children.Add(_list);
        _words.TextChanged += (_, _) => Fill();
        _words.PreviewKeyDown += (_, e) =>
        {
            int by = e.Key switch { Key.Down => 1, Key.Up => -1, Key.PageDown => 8, Key.PageUp => -8, _ => 0 };
            if (by == 0 || _list.Items.Count == 0) return;
            _list.SelectedIndex = Math.Clamp(_list.SelectedIndex + by, 0, _list.Items.Count - 1);
            _list.ScrollIntoView(_list.SelectedItem);
            e.Handled = true;
        };
        _list.MouseDoubleClick += (_, e) => { if (e.ChangedButton == MouseButton.Left && Pick()) DialogResult = true; };
        if (compares) AddButton("Open file...", () => { _wantsFile = true; DialogResult = true; });
        OkCancel(compares ? "Compare" : "Link", Pick);
        // Words that no note is called by are only the words of the link
        _words.Text = Found(words).Count > 0 ? words : "";
        Fill();
        Loaded += (_, _) => { _words.Focus(); _words.SelectAll(); };
    }

    /// <summary>The notes with all of these words in their names: first those that start with them, then the ones written in last.</summary>
    private List<Note> Found(string text)
    {
        var words = MainWindow.SearchWords(text);
        return [.. _work.Notes.Where(n => n != _from && n.Place == NotePlace.Notes && words.All(w => n.Title.Contains(w, StringComparison.CurrentCultureIgnoreCase)))
            .OrderByDescending(n => words.Length > 0 && n.Title.StartsWith(text.Trim(), StringComparison.CurrentCultureIgnoreCase)).ThenByDescending(n => n.Modified).Take(200)];
    }

    private void Fill()
    {
        var found = Found(_words.Text);
        var name = _words.Text.Trim();
        _list.Items.Clear();
        foreach (var n in found)
        {
            var line = new DockPanel();
            var where = new TextBlock { Text = _work.Binders.Count > 1 ? _work.BinderOf(n).Name : "", FontSize = 11.5, Margin = new Thickness(12, 1, 0, 0) };
            where.SetResourceReference(TextBlock.ForegroundProperty, "App.Dim");
            DockPanel.SetDock(where, Dock.Right);
            line.Children.Add(where);
            line.Children.Add(new TextBlock { Text = n.Title, TextTrimming = TextTrimming.CharacterEllipsis });
            _list.Items.Add(Item(line, n, n.Title));
        }
        if (!_compares && name.Length > 0 && !found.Any(n => n.Title.Equals(name, StringComparison.CurrentCultureIgnoreCase))) _list.Items.Add(Item(new TextBlock { Text = $"New note \"{name}\"", TextTrimming = TextTrimming.CharacterEllipsis, FontStyle = FontStyles.Italic }, name, $"New note {name}"));
        _list.SelectedIndex = 0;
    }

    private static ListBoxItem Item(object shown, object tag, string name)
    {
        var item = new ListBoxItem { Content = shown, Tag = tag, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(9, 4, 9, 5), Focusable = false };
        System.Windows.Automation.AutomationProperties.SetName(item, name);
        return item;
    }

    private bool Pick()
    {
        (Picked, NewTitle) = ((_list.SelectedItem as ListBoxItem)?.Tag as Note, (_list.SelectedItem as ListBoxItem)?.Tag as string);
        return Picked != null || NewTitle != null;
    }
}
