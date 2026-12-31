using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using ReadyNotes.Documents;
using ReadyNotes.Services;

namespace ReadyNotes.Views;

/// <summary>Shows a note as the sheets of paper it is printed on.</summary>
public sealed class PagesView : ScrollViewer
{
    private const int Shown = 30;
    private readonly StackPanel _pages = new();
    private readonly DispatcherTimer _later = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
    private Func<NotePages>? _make;

    public PagesView()
    {
        Content = _pages;
        (VerticalScrollBarVisibility, HorizontalScrollBarVisibility, Padding) = (ScrollBarVisibility.Auto, ScrollBarVisibility.Auto, new Thickness(16));
        SetResourceReference(BackgroundProperty, "App.Strip");
        _later.Tick += (_, _) => { _later.Stop(); Draw(); };
        Unloaded += (_, _) => _later.Stop();
    }

    /// <summary>How large the sheets are drawn.</summary>
    public double Scale { get; init; } = 0.72;
    /// <summary>How many pages there are, whenever they were laid out.</summary>
    public event Action<string>? Counted;

    /// <summary>Shows these pages; with a pause first while somebody types.</summary>
    public void Show(Func<NotePages> make, bool soon = false)
    {
        _make = make;
        _later.Stop();
        if (soon) _later.Start(); else Draw();
    }

    private void Draw()
    {
        if (_make == null) return;
        var pages = _make();
        _pages.Children.Clear();
        for (int i = 0; i < Math.Min(Shown, pages.PageCount); i++)
            _pages.Children.Add(new Border
            {
                Background = Brushes.White, Margin = new Thickness(0, 0, 0, 14), HorizontalAlignment = HorizontalAlignment.Center, Width = pages.PageSize.Width * Scale, Height = pages.PageSize.Height * Scale,
                Child = new DocumentPageView { DocumentPaginator = pages, PageNumber = i, Stretch = Stretch.Uniform },
            });
        Counted?.Invoke($"{pages.PageCount} {(pages.PageCount == 1 ? "page" : "pages")}{(pages.PageCount > Shown ? $" (the first {Shown} are shown)" : "")}");
    }
}

/// <summary>The margins of a note, its paper, and what stands above and below the text on each page.</summary>
public sealed class PageWindow : SmallWindow
{
    private static readonly (string Name, double Points)[] Usual = [("Narrow", 36), ("Normal", 54), ("Wide", 72), ("Extra wide", 108)];
    private static readonly (string Name, ParaAlign Align)[] Sides = [("Left", ParaAlign.Left), ("Center", ParaAlign.Center), ("Right", ParaAlign.Right)];

    private readonly NoteDoc _doc;
    private readonly string _title;
    private readonly NoteLook _look;
    private readonly INoteImages _images;
    private readonly PagesView _view = new() { Scale = 0.62 };
    private readonly ComboBox _margins, _paper, _headerSide = SideBox(), _footerSide = SideBox();
    private readonly TextBox[] _sides;
    private readonly TextBox _header = new() { MaxLength = 300 }, _footer = new() { MaxLength = 300 };
    private readonly CheckBox _shows;
    private readonly TextBlock _problem = Words("");
    private bool _filling;

    public PageSetup Picked { get; private set; }
    public bool ShowsPages => _shows.IsChecked == true;

    public PageWindow(NoteDoc doc, string title, NoteLook look, INoteImages images, PageSetup now, PageSetup usual, bool showsPages) : base("Page setup", 980)
    {
        (_doc, _title, _look, _images, Picked) = (doc, title, look, images, now);
        SizeToContent = SizeToContent.Manual;
        (Height, MinHeight, MinWidth, ResizeMode) = (Math.Max(480, Math.Min(760, SystemParameters.WorkArea.Height - 40)), 480, 760, ResizeMode.CanResize);

        var side = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
        side.Children.Add(Words($"For the note \"{title}\". To use the same pages for all notes, choose Format > Set defaults afterwards.", dim: true));

        side.Children.Add(Head("Margins", 4));
        _margins = new ComboBox { ItemsSource = Usual.Select(u => $"{u.Name} ({Length(u.Points)} {NoteFormat.Unit})").Append("My own").ToList() };
        side.Children.Add(Row("All sides", _margins, 90));
        _sides = [.. Enumerable.Range(0, 4).Select(_ => new TextBox { Width = 62 })];
        var grid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 4) };
        foreach (var (name, box) in new[] { "Top", "Bottom", "Left", "Right" }.Zip(_sides)) grid.Children.Add(Row($"{name} ({NoteFormat.Unit})", box, 78));
        side.Children.Add(grid);
        _problem.SetResourceReference(TextBlock.ForegroundProperty, "App.Bad");
        _problem.Visibility = Visibility.Collapsed;
        side.Children.Add(_problem);
        _paper = new ComboBox { ItemsSource = PageSetup.Papers.Select(p => p.Name).ToList() };
        side.Children.Add(Row("Paper", _paper, 90));

        side.Children.Add(Head("Header", 8));
        side.Children.Add(LineRow(_header, _headerSide, "Header"));
        side.Children.Add(Head("Footer", 8));
        side.Children.Add(LineRow(_footer, _footerSide, "Footer"));
        side.Children.Add(Words("With no header or footer, a printed page has the note's title above and the page number below. You can turn those off when you print.", dim: true, top: 2));

        _shows = new CheckBox { Content = new TextBlock { Text = "Show page breaks while writing", TextWrapping = TextWrapping.Wrap }, IsChecked = showsPages, Margin = new Thickness(0, 8, 0, 8) };
        side.Children.Add(_shows);
        var back = new Button { Content = "Use the default pages", Margin = new Thickness(0, 4, 0, 0) };
        back.Click += (_, _) => { Fill(usual); Changed(); };
        side.Children.Add(back);

        var count = Words("", dim: true);
        var all = new DockPanel();
        var left = new DockPanel { Width = 330, Margin = new Thickness(0, 0, 8, 0) };
        DockPanel.SetDock(count, Dock.Bottom);
        left.Children.Add(count);
        left.Children.Add(new ScrollViewer { Content = side, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        DockPanel.SetDock(left, Dock.Left);
        all.Children.Add(left);
        all.Children.Add(_view);
        Lay(all);
        OkCancel("OK", () => !_problem.IsVisible);
        _view.Counted += text => count.Text = text;

        Fill(now);
        _margins.SelectionChanged += (_, _) =>
        {
            if (_filling || _margins.SelectedIndex < 0 || _margins.SelectedIndex >= Usual.Length) return;
            double m = Usual[_margins.SelectedIndex].Points;
            Fill(Picked with { Left = m, Top = m, Right = m, Bottom = m });
            Changed();
        };
        foreach (var box in _sides) box.TextChanged += (_, _) => Take();
        foreach (var box in new[] { _header, _footer }) box.TextChanged += (_, _) => Take();
        foreach (var box in new[] { _paper, _headerSide, _footerSide }) box.SelectionChanged += (_, _) => Take();
        Changed();
    }

    private static ComboBox SideBox() => new() { ItemsSource = Sides.Select(s => s.Name).ToList(), Width = 92 };

    // The text, on which side it stands, and a button for what is another thing on each page
    private static StackPanel LineRow(TextBox text, ComboBox side, string name)
    {
        System.Windows.Automation.AutomationProperties.SetName(text, name);
        System.Windows.Automation.AutomationProperties.SetName(side, $"Side of the {name.ToLowerInvariant()}");
        var all = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
        all.Children.Add(text);
        var under = new DockPanel { Margin = new Thickness(0, 6, 0, 0), LastChildFill = false };
        under.Children.Add(side);
        var add = new Button { Content = "Insert...", Margin = new Thickness(8, 0, 0, 0) };
        add.Click += (_, _) =>
        {
            var menu = new ContextMenu { PlacementTarget = add, Placement = PlacementMode.Bottom };
            foreach (var (field, what) in PageSetup.Fields) menu.Add(what, () => { text.SelectedText = field; text.CaretIndex = text.SelectionStart + text.SelectionLength; text.SelectionLength = 0; text.Focus(); });
            menu.IsOpen = true;
        };
        under.Children.Add(add);
        all.Children.Add(under);
        return all;
    }

    private static string Length(double points) => NoteFormat.FromPoints(points).ToString("0.##", CultureInfo.CurrentCulture);

    private void Fill(PageSetup p)
    {
        _filling = true;
        Picked = p;
        foreach (var (box, points) in _sides.Zip([p.Top, p.Bottom, p.Left, p.Right])) box.Text = Length(points);
        (_header.Text, _footer.Text) = (p.Header, p.Footer);
        _headerSide.SelectedIndex = Array.FindIndex(Sides, s => s.Align == p.HeaderAlign);
        _footerSide.SelectedIndex = Array.FindIndex(Sides, s => s.Align == p.FooterAlign);
        _paper.SelectedItem = p.PaperName;
        ShowMargins();
        _filling = false;
    }

    private void ShowMargins()
    {
        bool even = Picked.Left == Picked.Right && Picked.Top == Picked.Bottom && Picked.Left == Picked.Top;
        int at = even ? Array.FindIndex(Usual, u => Length(u.Points) == Length(Picked.Left)) : -1;
        _margins.SelectedIndex = at < 0 ? Usual.Length : at;
    }

    // What the boxes say now
    private void Take()
    {
        if (_filling) return;
        string? problem = null;
        double Side(TextBox box, double now)
        {
            if (box.Text == Length(now)) return now; // not rounded when it stays
            if (double.TryParse(box.Text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out var length) && NoteFormat.ToPoints(length) is >= PageSetup.LeastMargin and <= PageSetup.MostMargin and var points) return points;
            problem = $"A margin is a number from 0 to {Length(PageSetup.MostMargin)}.";
            return now;
        }
        Picked = new PageSetup
        {
            Top = Side(_sides[0], Picked.Top), Bottom = Side(_sides[1], Picked.Bottom), Left = Side(_sides[2], Picked.Left), Right = Side(_sides[3], Picked.Right),
            Header = _header.Text, Footer = _footer.Text,
            HeaderAlign = Sides[Math.Max(0, _headerSide.SelectedIndex)].Align, FooterAlign = Sides[Math.Max(0, _footerSide.SelectedIndex)].Align,
            Paper = _paper.SelectedItem is string name && name != PageSetup.UsualPaper ? name : "",
        }.Sound();
        _problem.Text = problem ?? "";
        _problem.Visibility = problem == null ? Visibility.Collapsed : Visibility.Visible;
        _filling = true;
        ShowMargins();
        _filling = false;
        Changed(soon: true);
    }

    private void Changed(bool soon = false) => _view.Show(() => new NotePages(_doc, _title, _look, _images, Picked, Picked.Sheet, new PrintSetup()), soon);
}
