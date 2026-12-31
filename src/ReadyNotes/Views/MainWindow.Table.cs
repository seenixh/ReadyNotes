using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using ReadyNotes.Documents;
using ReadyNotes.Editing;

namespace ReadyNotes.Views;

// The Table menu: at the top, from the toolbar, and in the menu of the editor
public partial class MainWindow
{
    /// <summary>Colors to go behind cells. See-through, so words on them can be read in every theme; the later ones are stronger.</summary>
    public static readonly (string Name, string Color)[] Shades =
        [("Gray", "#2E808088"), ("Yellow", "#40FFC800"), ("Orange", "#40FF8A00"), ("Red", "#38F0383C"), ("Pink", "#38F0469A"), ("Purple", "#38A05CF0"), ("Blue", "#382F8CFF"), ("Green", "#3830B95A"),
         ("Strong gray", "#66808088"), ("Strong yellow", "#80FFC800"), ("Strong orange", "#80FF8A00"), ("Strong red", "#73F0383C"), ("Strong pink", "#73F0469A"), ("Strong purple", "#73A05CF0"), ("Strong blue", "#732F8CFF"), ("Strong green", "#7330B95A")];

    public static readonly (string Name, double Width)[] LineWidths = [("Hairline", 0.5), ("Thin (usual)", 1), ("Medium", 1.5), ("Thick", 2), ("Thicker", 3), ("Heavy", 4), ("Very heavy", 6)];

    public static readonly (string Name, TableLines Lines)[] LineChoices =
        [("All lines", TableLines.All), ("Outline only", TableLines.Outside), ("Row lines only", TableLines.Rows), ("Column lines only", TableLines.Columns), ("No lines", TableLines.None)];

    private void OpenTableMenu(NoteEditor e)
    {
        var menu = new ContextMenu { PlacementTarget = TableButton, Placement = PlacementMode.Bottom };
        FillTableMenu(menu, e);
        menu.Closed += (_, _) => { if (!e.IsKeyboardFocusWithin && IsActive) e.Focus(); };
        menu.IsOpen = true;
    }

    /// <summary>Everything that can be done with a table. Without an editor, or outside a table, only a new one can be made.</summary>
    private void FillTableMenu(ItemsControl menu, NoteEditor? e)
    {
        bool here = e != null && e.CellsHere().Count > 0;
        MenuItem Item(string text, Action<NoteEditor> action, bool enabled = true) => menu.Add(text, () => { action(e!); e!.Focus(); }, here && enabled);

        menu.Add("_Insert a table...", () => Do("table"), e != null);
        menu.Line();
        Item("Add a row _above", x => x.AddRow(above: true));
        Item("Add a row _below", x => x.AddRow());
        Item("Add a column to the _left", x => x.AddColumn(left: true));
        Item("Add a column to the _right", x => x.AddColumn());
        menu.Line();
        Item("_Split the cell...", SplitCell);
        Item("_Merge the selected cells", x => x.MergeCells(), e?.CanMerge == true);
        FillAlignMenu(Item("Cell ali_gnment", _ => { }), here ? e : null);
        var sizes = Item("Column and row si_zes", _ => { });
        var (full, heights) = here ? e!.SizesHere : (true, false);
        void Size(string text, Action<NoteEditor> action, bool enabled = true) => sizes.Add(text, () => { action(e!); e!.Focus(); }, here && enabled);
        Size("_Columns as wide as their text", x => x.FitColumns());
        Size("Columns _equally wide", x => x.EvenColumns());
        Size("Table as _wide as the page", x => x.FillAcross(), !full);
        Size("_Rows as high as their text", x => x.FitRows(), heights);
        sizes.Line();
        sizes.Add("Or drag a line of the table with the mouse", null, false);
        menu.Line();

        var look = here ? e!.TableLookHere : null;
        var width = Item("Line _thickness", _ => { });
        foreach (var (name, w) in LineWidths) Choice(width, name, look?.Width == w, x => x.SetTableLook(l => l with { Width = w, Lines = Shown(l) }), Line(w));
        var ink = Item("Line c_olor", _ => { });
        foreach (var (name, color) in Inks) Choice(ink, color == null ? "Like the theme" : name, look != null && look.Color == color, x => x.SetTableLook(l => l with { Color = color, Lines = Shown(l) }), Swatch(color));
        var lines = Item("Lines to s_how", _ => { });
        foreach (var (name, shown) in LineChoices) Choice(lines, name, look?.Lines == shown, x => x.SetTableLook(l => l with { Lines = shown }));
        menu.Line();

        foreach (var (text, part) in new[] { ("Shade the _cell", TablePart.Cell), ("Shade the ro_w", TablePart.Row), ("Shade the col_umn", TablePart.Column), ("Shade the whole tabl_e", TablePart.Table) })
        {
            var shade = Item(text, _ => { });
            var now = here ? e!.FillHere(part) : null;
            Choice(shade, "No shading", here && now == null, x => x.Shade(part, null), Swatch(null));
            for (int i = 0; i < Shades.Length; i++)
            {
                if (i % 8 == 0) shade.Line();
                var (name, color) = Shades[i];
                Choice(shade, name, now == color, x => x.Shade(part, color), Swatch(color));
            }
        }
        menu.Line();
        Item("_Delete the row", x => x.DeleteRow());
        Item("Delete the colum_n", x => x.DeleteColumn());
        Item("Delete the table", x => x.DeleteTable());

        // Who picks a thickness or a color wants to see lines
        static TableLines Shown(TableLook l) => l.Lines == TableLines.None ? TableLines.All : l.Lines;

        void Choice(MenuItem on, string name, bool isOn, Action<NoteEditor> action, UIElement? sample = null) => TableChoice(on, name, isOn, () => { action(e!); e!.Focus(); }, sample);

        Border Swatch(string? color)
        {
            var box = new Border { Width = 22, Height = 14, CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1), Background = NoteColor.Brush(color) ?? Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center };
            box.SetResourceReference(Border.BorderBrushProperty, "App.Line");
            return box;
        }

        Grid Line(double w)
        {
            var line = new Border { Height = Math.Max(1, w), Opacity = w < 1 ? 0.5 : 1, VerticalAlignment = VerticalAlignment.Center };
            line.SetResourceReference(Border.BackgroundProperty, "App.Text");
            return new Grid { Width = 26, Height = 14, Children = { line } };
        }
    }

    private static void TableChoice(MenuItem on, string name, bool isOn, Action action, UIElement? sample)
    {
        object header = name;
        if (sample != null)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(sample);
            row.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 0, 0) });
            header = row;
        }
        var item = new MenuItem { Header = header, IsCheckable = true, IsChecked = isOn };
        System.Windows.Automation.AutomationProperties.SetName(item, name);
        item.Click += (_, a) => { a.Handled = true; action(); };
        on.Items.Add(item);
    }

    /// <summary>Where the text of the selected cells is, from left to right and from top to bottom.</summary>
    private void FillAlignMenu(MenuItem menu, NoteEditor? e)
    {
        var (across, down) = (e?.AcrossHere, e?.DownHere);
        void Choice(string name, ParaAlign? x, CellAlign? y) =>
            TableChoice(menu, name, e != null && (x == null || across == x) && (y == null || down == y), () => { e!.AlignCells(x, y); UpdateToolbar(); e.Focus(); }, Sample(x, y));
        Choice("Left", ParaAlign.Left, null);
        Choice("Center horizontally", ParaAlign.Center, null);
        Choice("Right", ParaAlign.Right, null);
        menu.Line();
        Choice("Top", null, CellAlign.Top);
        Choice("Center vertically", null, CellAlign.Middle);
        Choice("Bottom", null, CellAlign.Bottom);
        menu.Line();
        Choice("Center both ways", ParaAlign.Center, CellAlign.Middle);

        // A small cell with two lines of text in that place
        static Border Sample(ParaAlign? x, CellAlign? y)
        {
            var lines = new StackPanel { Margin = new Thickness(2, 2, 2, 0.5), VerticalAlignment = y switch { CellAlign.Middle => VerticalAlignment.Center, CellAlign.Bottom => VerticalAlignment.Bottom, _ => VerticalAlignment.Top } };
            foreach (double wide in new[] { 13d, 8 })
            {
                var line = new Border { Width = wide, Height = 1.5, Margin = new Thickness(0, 0, 0, 1.5), HorizontalAlignment = x switch { ParaAlign.Center => HorizontalAlignment.Center, ParaAlign.Right => HorizontalAlignment.Right, _ => HorizontalAlignment.Left } };
                line.SetResourceReference(Border.BackgroundProperty, "App.Text");
                lines.Children.Add(line);
            }
            var box = new Border { Width = 24, Height = 17, CornerRadius = new CornerRadius(2), BorderThickness = new Thickness(1), Child = lines, VerticalAlignment = VerticalAlignment.Center };
            box.SetResourceReference(Border.BorderBrushProperty, "App.Line");
            return box;
        }
    }

    private void SplitCell(NoteEditor e)
    {
        var (columns, rows) = e.SpanHere;
        if (new SplitWindow(columns, rows) { Owner = this } is var w && w.ShowDialog() == true) e.SplitCell(w.ColumnCount, w.Rows);
    }
}
