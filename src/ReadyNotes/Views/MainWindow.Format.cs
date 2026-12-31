using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ReadyNotes.Documents;
using ReadyNotes.Editing;

namespace ReadyNotes.Views;

// The toolbar and the menu of the editor
public partial class MainWindow
{
    public static readonly (string Name, string? Color)[] Inks =
        [("Automatic", null), ("Red", "#E5484D"), ("Orange", "#E2700C"), ("Yellow", "#C99700"), ("Green", "#3F9B52"), ("Teal", "#0F9C8C"), ("Blue", "#3B82E6"), ("Purple", "#9A5FD0"), ("Pink", "#DB4A92"), ("Gray", "#85858F")];

    // See-through, so the text on them can be read in the light and the dark theme
    public static readonly (string Name, string? Color)[] Highlights =
        [("None", null), ("Yellow", "#66FFD600"), ("Green", "#594CD964"), ("Blue", "#5938A3FF"), ("Pink", "#59FF5C9E"), ("Orange", "#66FF9500"), ("Purple", "#59AF6BFF"), ("Gray", "#50909099")];

    private static readonly double[] Sizes = [8, 9, 10, 11, 12, 14, 16, 18, 20, 24, 28, 32, 36, 48, 60, 72];
    private readonly Popup _inkPopup = new() { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom };
    private readonly Popup _highlightPopup = new() { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom };

    public static List<string> FontNames() => Fonts.SystemFontFamilies.Select(f => f.Source).Where(f => !f.StartsWith('#')).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToList();

    private void StartToolbar()
    {
        FontBox.ItemsSource = FontNames();
        SizeBox.ItemsSource = Sizes.Select(s => s.ToString(CultureInfo.CurrentCulture)).ToList();
        KindBox.SelectionChanged += (_, _) => { if (!_updating && KindBox.SelectedIndex >= 0 && Writable is { } e) { e.SetKind((ParaKind)KindBox.SelectedIndex); e.Focus(); UpdateToolbar(); } };
        FontBox.SelectionChanged += (_, _) => { if (!_updating && FontBox.SelectedItem is string font && Writable is { } e) { e.Selection.ApplyPropertyValue(TextElement.FontFamilyProperty, NoteStyles.Font(font)); if (!FontBox.IsDropDownOpen) e.Focus(); } };
        FontBox.DropDownClosed += (_, _) => Editor?.Focus();
        SizeBox.SelectionChanged += (_, _) => { if (!_updating && SizeBox.SelectedItem is string text) { SetSize(text); Editor?.Focus(); } };
        SizeBox.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { SetSize(SizeBox.Text); Editor?.Focus(); e.Handled = true; } };

        Fill(_inkPopup, InkButton, Inks, color => Writable?.SetInk(color));
        Fill(_highlightPopup, HighlightButton, Highlights, color => Writable?.SetHighlight(color));
    }

    private void Fill(Popup popup, ToggleButton button, (string Name, string? Color)[] colors, Action<string?> pick)
    {
        popup.PlacementTarget = button;
        popup.Closed += (_, _) => button.IsChecked = false;
        button.Click += (_, _) =>
        {
            var grid = new UniformGrid { Columns = 5 };
            foreach (var (name, color) in colors)
            {
                var swatch = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(5), Background = NoteColor.Brush(color) ?? Brushes.Transparent, BorderBrush = (Brush)FindResource("App.Dim"), BorderThickness = new Thickness(color == null ? 1 : 0) };
                if (color == null) swatch.Child = new TextBlock { Text = colors == Inks ? "A" : "\uE711", FontFamily = colors == Inks ? FontFamily : (FontFamily)FindResource("Icons"), FontSize = colors == Inks ? 14 : 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var b = new Button { Style = (Style)FindResource("Flat"), Content = swatch, Padding = new Thickness(3), Height = 32, ToolTip = name };
                System.Windows.Automation.AutomationProperties.SetName(b, name);
                b.Click += (_, _) => { popup.IsOpen = false; pick(color); Editor?.Focus(); };
                grid.Children.Add(b);
            }
            popup.Child = Boxed(grid);
            popup.IsOpen = true;
        };
    }

    private void SetSize(string text)
    {
        if (Writable is { } e && double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var size) && size is >= 4 and <= 400)
            e.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, size * NoteLook.PxPerPt);
        UpdateToolbar();
    }

    /// <summary>Shows how the text at the caret looks.</summary>
    private void UpdateToolbar()
    {
        if (_updating) return;
        _updating = true;
        try
        {
            NoteBar.IsEnabled = _page != null;
            Toolbar.IsEnabled = Writable != null;
            if (_page?.Editor is not { } editor) { KindBox.SelectedIndex = -1; return; }
            var s = editor.Selection;
            object Get(DependencyProperty p) => s.GetPropertyValue(p);
            BoldButton.IsChecked = Get(TextElement.FontWeightProperty) is FontWeight w && w.ToOpenTypeWeight() >= 600;
            ItalicButton.IsChecked = Get(TextElement.FontStyleProperty) is FontStyle i && i != FontStyles.Normal;
            UnderlineButton.IsChecked = editor.IsUnderlined;
            StrikeButton.IsChecked = editor.IsStruck;
            var align = Get(Block.TextAlignmentProperty);
            LeftButton.IsChecked = align is TextAlignment.Left;
            CenterButton.IsChecked = align is TextAlignment.Center;
            RightButton.IsChecked = align is TextAlignment.Right;
            var marker = (s.Start.Paragraph?.Parent as ListItem)?.List.MarkerStyle;
            BulletsButton.IsChecked = marker is TextMarkerStyle.Disc or TextMarkerStyle.Circle or TextMarkerStyle.Square or TextMarkerStyle.Box;
            NumbersButton.IsChecked = marker is { } m && BulletsButton.IsChecked != true && m != TextMarkerStyle.None;
            KindBox.SelectedIndex = editor.KindHere is var kind && (int)kind < KindBox.Items.Count ? (int)kind : 0;
            FontBox.SelectedItem = Get(TextElement.FontFamilyProperty) is FontFamily f ? ((List<string>)FontBox.ItemsSource).FirstOrDefault(n => n.Equals(NoteStyles.NameOf(f), StringComparison.OrdinalIgnoreCase)) : null;
            if (!SizeBox.IsKeyboardFocusWithin)
            {
                SizeBox.SelectedItem = null;
                SizeBox.Text = Get(TextElement.FontSizeProperty) is double px ? Math.Round(px / NoteLook.PxPerPt, 1).ToString(CultureInfo.CurrentCulture) : "";
            }
        }
        finally { _updating = false; }
    }

    private void Format(string command)
    {
        if (command == "rename") { if (NoteList.IsKeyboardFocusWithin && NoteList.SelectedItem is ListRow row) { if (row is BinderRow b) ChangeBinder(b.Binder); else if (row is FolderRow f) RenameFolder(f.Folder); else Rename(((NoteRow)row).Note); } else if (_page is { Editor.IsReadOnly: false } p) Rename(p.Note); return; }
        if (Writable is not { } e) return;
        switch (command)
        {
            case "bold": EditingCommands.ToggleBold.Execute(null, e); break;
            case "italic": EditingCommands.ToggleItalic.Execute(null, e); break;
            case "underline": e.ToggleUnderline(); break;
            case "strike": e.ToggleStrike(); break;
            case "super": e.ToggleScript(true); break;
            case "sub": e.ToggleScript(false); break;
            case "codetext": e.ToggleCodeText(); break;
            case "clear": e.ClearFormatting(); break;
            case "bullets": EditingCommands.ToggleBullets.Execute(null, e); break;
            case "numbers": EditingCommands.ToggleNumbering.Execute(null, e); break;
            case "checks": e.ToggleChecklist(); break;
            case "indent": EditingCommands.IncreaseIndentation.Execute(null, e); break;
            case "outdent": EditingCommands.DecreaseIndentation.Execute(null, e); break;
            case "left": EditingCommands.AlignLeft.Execute(null, e); break;
            case "center": EditingCommands.AlignCenter.Execute(null, e); break;
            case "right": EditingCommands.AlignRight.Execute(null, e); break;
            case "kind0" or "kind1" or "kind2" or "kind3" or "kind4" or "kind5": e.SetKind((ParaKind)(command[4] - '0')); break;
            case "rule": e.InsertRule(); break;
            case "datetime": e.InsertText(DateTime.Now.ToString("g")); break;
            case "date": e.InsertText(DateTime.Now.ToString("D")); break;
            case "tablebutton" when e.CellsHere().Count > 0: OpenTableMenu(e); return;
            case "table" or "tablebutton": if (new TableWindow { Owner = this } is var t && t.ShowDialog() == true) e.InsertTable(t.Rows, t.ColumnCount); break;
            case "splitcell": SplitCell(e); break;
            case "picture": InsertPictures(); UpdateToolbar(); return; // the space has the keyboard then
            case "space": AddSpace(); UpdateToolbar(); return;
            case "link": EditLink(e); break;
            case "notelink": LinkToNote(e, typed: false); break;
        }
        e.Focus();
        UpdateToolbar();
    }

    private void EditLink(NoteEditor e)
    {
        var old = e.LinkAt(e.Selection.Start);
        if (NoteLink.IdOf(old?.NavigateUri?.OriginalString) != null) { LinkToNote(e, typed: false); return; }
        var words = old != null ? new TextRange(old.ContentStart, old.ContentEnd).Text : e.Selection.Text.Replace("\r\n", " ");
        var w = new LinkWindow(words, old?.NavigateUri?.OriginalString, old != null || words.Length > 0) { Owner = this };
        if (w.ShowDialog() == true) e.SetLink(w.Address, w.LinkText);
    }

    // ---- The editor's own menu ------------------------------------------------------------------------------------------

    private void EditorMenuOpening(object sender, ContextMenuEventArgs args)
    {
        if (sender is not NoteEditor e) return;
        var menu = e.ContextMenu;
        menu.Items.Clear();
        var point = Mouse.GetPosition(e);
        bool byMouse = args.CursorLeft >= 0;
        if (byMouse && e.Selection.IsEmpty && e.GetPositionFromPoint(point, true) is { } at) e.CaretPosition = at;

        if (!e.IsReadOnly && e.Selection.IsEmpty && e.GetSpellingError(e.CaretPosition) is { } error)
        {
            var range = e.GetSpellingErrorRange(e.CaretPosition);
            var suggestions = error.Suggestions.Take(6).ToList();
            foreach (var one in suggestions) menu.Add(MenuHelp.Plain(one), () => error.Correct(one)).FontWeight = FontWeights.SemiBold;
            if (suggestions.Count == 0) menu.Add("No suggestions", enabled: false);
            menu.Line();
            if (range?.Text.Trim() is { Length: > 0 } word) menu.Add($"Add \"{MenuHelp.Plain(word)}\" to my words", () => _work.Words.Add(word));
            menu.Add("Ignore in this note", error.IgnoreAll);
            menu.Line();
        }

        var address = byMouse ? e.AddressAt(point) : null;
        if (NoteLink.IdOf(address) != null)
        {
            menu.Add("Go to this note", () => e.Follow(address, false), keys: "Click");
            menu.Add("Open it beside this one", () => e.Follow(address, true), keys: "Ctrl+Click");
        }
        else if (address != null)
        {
            menu.Add("Open link", () => NoteEditor.OpenLink(address), keys: "Ctrl+Click");
            menu.Add("Copy link", () => Copy(address));
        }
        if (!e.IsReadOnly && e.LinkAt(e.CaretPosition) != null)
        {
            menu.Add("Change link...", () => EditLink(e));
            menu.Add("Remove link", () => e.SetLink(null));
        }
        menu.Line();

        if (byMouse && e.ImageAt(point) is { } image)
        {
            if (!e.IsReadOnly)
            {
                var size = menu.Add("Picture size");
                foreach (var part in new[] { 0.25, 0.5, 0.75, 1.0, 1.5, 2.0 }) size.Add($"{part:P0}", () => e.SizeImage(image, part));
            }
            if (!e.IsReadOnly) menu.Add("Move to picture space", () => e.SpaceFrom(image));
            menu.Add("Save picture as...", () => { if (e.ImageData(image) is { } data) SavePicture(data); });
            menu.Line();
        }
        if (!e.IsReadOnly && e.CellsHere().Count > 0)
        {
            FillAlignMenu(menu.Add("Cell alignment"), e);
            FillTableMenu(menu.Add("Table"), e);
            menu.Line();
        }

        void Command(string header, RoutedUICommand command) { menu.Items.Add(new MenuItem { Header = header, Command = command, CommandTarget = e }); }
        if (!e.IsReadOnly)
        {
            Command("Undo", ApplicationCommands.Undo);
            Command("Redo", ApplicationCommands.Redo);
            menu.Line();
            Command("Cut", ApplicationCommands.Cut);
        }
        Command("Copy", ApplicationCommands.Copy);
        if (!e.IsReadOnly)
        {
            Command("Paste", ApplicationCommands.Paste);
            menu.Add("Paste as plain text", e.PasteText, keys: "Ctrl+Shift+V");
            menu.Add("Paste Markdown as formatted text", e.PasteMarkdown, keys: "Ctrl+Alt+V");
        }
        if (!e.IsReadOnly) { menu.Line(); menu.Add("Stick a post-it here", () => AddSticky(byMouse ? point : null), keys: byMouse ? null : "F6"); menu.Add("Stamp a sticker...", () => PickSticker(), keys: "Shift+F6"); }
        menu.Line();
        Command("Select all", ApplicationCommands.SelectAll);
        if (!e.IsReadOnly && !e.Selection.IsEmpty) menu.Add("Move the selection to a new note", () => MoveSelection(e));
    }

    private void MoveSelection(NoteEditor e)
    {
        var part = e.ReadSelection();
        e.Selection.Text = "";
        Show(_work.NewNote(part));
    }
}
