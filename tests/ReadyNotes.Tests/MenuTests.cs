using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ReadyNotes.Controls;
using ReadyNotes.Core;
using ReadyNotes.Services;
using ReadyNotes.Views;

namespace ReadyNotes.Tests;

/// <summary>Menus show everything that is in them; none has to be scrolled.</summary>
public class MenuTests
{
    private static IEnumerable<T> Within<T>(DependencyObject e) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(e); i++)
        {
            var child = VisualTreeHelper.GetChild(e, i);
            if (child is T found) yield return found;
            foreach (var below in Within<T>(child)) yield return below;
        }
    }

    private static string Name(object item) => ((string)((MenuItem)item).Header).Replace("_", "");

    // Every item is seen whole, within the menu and the screen, and there is no scroll bar. Gives the number of columns
    private static int Whole(ItemsControl menu)
    {
        var root = (FrameworkElement)PresentationSource.FromVisual(menu.Items.OfType<MenuItem>().First(i => i.IsVisible))!.RootVisual;
        Assert.DoesNotContain(Within<ScrollBar>(root), b => b.IsVisible);
        double high = SystemParameters.WorkArea.Height + 1;
        Assert.True(root.ActualHeight <= high, $"{root.ActualHeight} high on a screen of {high}");
        var places = menu.Items.OfType<MenuItem>().Where(i => i.Visibility == Visibility.Visible).Select(i =>
        {
            Assert.True(i.ActualHeight > 12 && i.ActualWidth > 20, $"{i.Header} is {i.ActualWidth} x {i.ActualHeight}");
            return i.TransformToAncestor(root).TransformBounds(new Rect(i.RenderSize));
        }).ToList();
        Assert.All(places, p => Assert.True(p.Left >= -1 && p.Top >= -1 && p.Right <= root.ActualWidth + 1 && p.Bottom <= root.ActualHeight + 1, $"{p} in {root.RenderSize}"));
        for (int i = 1; i < places.Count; i++) Assert.True(places[i].Top >= places[i - 1].Bottom - 1 || places[i].Left >= places[i - 1].Right - 1, $"{places[i - 1]} {places[i]}");
        return Within<MenuColumns>(root).First().Count;
    }

    private static ContextMenu Open(UIElement on, int items)
    {
        var menu = new ContextMenu { PlacementTarget = on, Placement = PlacementMode.Center };
        for (int i = 1; i <= items; i++) { menu.Add("Item " + i); if (i % 7 == 0) menu.Line(); }
        menu.IsOpen = true;
        Ui.Pump();
        Ui.Wait(250);
        return menu;
    }

    [Fact]
    public void Items_go_on_in_a_second_column_when_there_is_no_room_below()
    {
        double[] ten = [.. Enumerable.Repeat(20.0, 10)];
        Assert.Equal([(0, 10)], MenuColumns.Split(ten, 200));
        Assert.Equal([(0, 10)], MenuColumns.Split(ten, double.PositiveInfinity));
        Assert.Equal([(0, 5), (5, 10)], MenuColumns.Split(ten, 199)); // about as high as each other
        Assert.Equal([(0, 4), (4, 8), (8, 10)], MenuColumns.Split(ten, 95));
        Assert.Equal(10, MenuColumns.Split(ten, 5).Count); // hardly any room: still all of them
        Assert.Equal([(0, 2), (3, 5)], MenuColumns.Split([20, 20, -3, 20, 20], 45)); // no line at the end of a column
        Assert.Equal([(0, 2), (3, 5)], MenuColumns.Split([20, 20, -3, 20, 20], 40)); // nor at the start
        Assert.Equal([(0, 0)], MenuColumns.Split([], 100));
        // Whatever is in it, nothing is left out but lines, and nothing is higher than the room
        var random = new Random(5);
        for (int n = 0; n < 300; n++)
        {
            var some = Enumerable.Range(0, random.Next(1, 60)).Select(i => i > 0 && random.Next(5) == 0 ? -3.0 : 18 + random.Next(6)).ToList();
            double room = random.Next(24, 700);
            var parts = MenuColumns.Split(some, room);
            var seen = parts.SelectMany(p => Enumerable.Range(p.From, p.To - p.From)).ToList();
            Assert.Equal(seen.Distinct().Order(), seen);
            Assert.All(Enumerable.Range(0, some.Count).Except(seen), i => Assert.True(some[i] < 0));
            Assert.All(parts, p => Assert.True(some.Skip(p.From).Take(p.To - p.From).Sum(Math.Abs) <= room + 0.5));
        }
    }

    [Fact]
    public void The_menu_of_a_picture_shows_everything_in_a_high_window() => Ui.Run(() =>
    {
        using var h = new SpaceTests.Hand();
        (h.Window.Left, h.Window.Top) = (0, 0);
        foreach (var high in new[] { 700.0, SystemParameters.WorkArea.Height })
        {
            h.Window.Height = high;
            Ui.Pump();
            h.S.Start(h.E.Spaces.First());
            h.S.Pick(0);
            h.Key(Key.Apps);
            Ui.Pump();
            Ui.Wait(250);
            var menu = h.Bar.Menu!;
            Assert.True(menu.IsOpen);
            Assert.Equal(PlacementMode.MousePoint, menu.Placement);
            Assert.True(menu.Items.Count > 20);
            Assert.Equal(1, Whole(menu));
            foreach (var name in new[] { "Delete", "Detach from picture space", "Insert line below" }) Assert.Contains(menu.Items.OfType<MenuItem>(), i => Name(i) == name);
            Assert.DoesNotContain(menu.Items.OfType<MenuItem>(), i => Name(i).StartsWith("Delete picture space"));
            Assert.IsNotType<Separator>(menu.Items[^1]);
            // The ones that open from it too
            var transparency = menu.Items.OfType<MenuItem>().Single(i => Name(i) == "Transparency");
            transparency.IsSubmenuOpen = true;
            Ui.Pump();
            Ui.Wait(250);
            Whole(transparency);
            menu.IsOpen = false;
            Ui.Wait(400);
        }
    });

    [Fact]
    public void A_picture_space_is_deleted_from_its_own_menu() => Ui.Run(() =>
    {
        using var h = new SpaceTests.Hand();
        // With nothing picked, the menu is that of the space
        h.S.Start(h.E.Spaces.First());
        h.S.Pick();
        Assert.Empty(h.S.Picked);
        h.Key(Key.Apps);
        Ui.Pump();
        Assert.Equal("Delete picture space...", Name(h.Bar.Menu!.Items[^1]));
        h.Bar.Menu.IsOpen = false;
        // The button with the dots always has it
        h.S.Pick(0);
        h.Push("More");
        Assert.Equal("Delete picture space...", Name(h.Bar.Menu!.Items[^1]));
        h.Bar.Menu.IsOpen = false;
    });

    [Fact]
    public void A_very_long_menu_gets_columns_in_every_theme() => Ui.Run(() =>
    {
        using var app = new TestApp();
        try
        {
            foreach (var theme in new[] { AppTheme.Dark, AppTheme.Letters, AppTheme.Parchment, AppTheme.Light })
            {
                Theme.Use(theme);
                Ui.Pump();
                var menu = Open(app.Window, 150);
                Assert.True(Whole(menu) > 1, theme.ToString());
                Assert.NotNull(menu.Background);
                Assert.True(menu.BorderThickness.Left > 0);
                menu.IsOpen = false;
                menu = Open(app.Window, 12);
                Assert.Equal(1, Whole(menu));
                menu.IsOpen = false;
                Ui.Pump();
            }
        }
        finally { Theme.Use(AppTheme.Light); }
    });

    [Fact]
    public void The_arrow_keys_go_from_one_column_to_the_next() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var menu = Open(app.Window, 150);
        var items = menu.Items.OfType<MenuItem>().ToList();
        int next = items.FindIndex(i => i.TranslatePoint(default, menu).X > 20);
        Assert.True(next > 10);
        void Press(MenuItem at, Key key)
        {
            FocusManager.SetFocusedElement(menu, null); // the window isn't the active one, so the keyboard itself stays elsewhere
            at.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(at)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        }
        Press(items[next - 1], Key.Down);
        Assert.Same(items[next], FocusManager.GetFocusedElement(menu));
        Press(items[next], Key.Up);
        Assert.Same(items[next - 1], FocusManager.GetFocusedElement(menu));
        Press(items[^1], Key.Down);
        Assert.Same(items[0], FocusManager.GetFocusedElement(menu));
        menu.IsOpen = false;
    });

    [Fact]
    public void Long_lists_in_a_menu_get_columns_too() => Ui.Run(() =>
    {
        using var app = new TestApp();
        var menu = new ContextMenu { PlacementTarget = app.Window, Placement = PlacementMode.Center };
        var more = menu.Add("Folders");
        for (int i = 1; i <= 150; i++) more.Add("Folder " + i, isChecked: i == 3);
        menu.IsOpen = true;
        Ui.Pump();
        more.IsSubmenuOpen = true;
        Ui.Pump();
        Ui.Wait(300);
        Assert.True(Whole(more) > 1);
        menu.IsOpen = false;
        Ui.Pump();
        // And those of the menu bar
        var list = (ListBox)app.Window.FindName("NoteList");
        using var mouse = new FolderTests.TestMouse(app.Window);
        var bar = app.Window.MainMenu.Items.OfType<MenuItem>().Where(m => m.HasItems).ToList();
        Assert.Equal(9, bar.Count);
        foreach (var top in bar)
        {
            var at = top.TranslatePoint(new Point(top.ActualWidth / 2, top.ActualHeight / 2), list);
            void Click() { mouse.Move(at.X, at.Y); mouse.Down(); mouse.Up(); Ui.Pump(); }
            Click();
            Ui.Wait(250);
            Assert.True(top.IsSubmenuOpen, top.Header.ToString()); // also those that are filled only now
            Whole(top);
            Click();
            Assert.False(top.IsSubmenuOpen);
        }
    });
}
