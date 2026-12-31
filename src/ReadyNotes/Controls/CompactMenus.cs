using System.Windows;
using System.Windows.Controls;

namespace ReadyNotes.Controls;

/// <summary>
/// Windows' menus and drop-down lists leave a lot of room around each item. This takes most of it away, everywhere in the
/// app. The room is fixed inside the look Windows gives them, so it is changed there as soon as an item gets its size,
/// before it shows. Menus that open from an item don't scroll either (see MenuColumns).
/// </summary>
internal static class CompactMenus
{
    private static readonly Thickness Around = new(4, 0, 4, 0), Inside = new(8, 1, 8, 2), AroundInBar = new(1, 3, 1, 3), InsideInBar = new(7, 5, 7, 5), AroundInList = new(3, 0, 3, 0), InsideInList = new(10, 2, 8, 2);
    private const double CheckRoom = 26;
    private static bool _started;

    public static void Start()
    {
        if (_started) return;
        _started = true;
        EventManager.RegisterClassHandler(typeof(MenuItem), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler((s, _) => Fit((MenuItem)s)));
        EventManager.RegisterClassHandler(typeof(MenuItem), MenuItem.SubmenuOpenedEvent, new RoutedEventHandler((s, _) => Unscroll((MenuItem)s)));
        EventManager.RegisterClassHandler(typeof(ComboBoxItem), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler((s, _) => Fit((ComboBoxItem)s)));
    }

    private static void Fit(ComboBoxItem item)
    {
        if (item.Padding != InsideInList) item.SetCurrentValue(Control.PaddingProperty, InsideInList);
        if (item.Template?.FindName("ContentBorder", item) is Border border) border.Margin = AroundInList;
    }

    private static void Unscroll(MenuItem item)
    {
        if (item.Role is not (MenuItemRole.SubmenuHeader or MenuItemRole.TopLevelHeader) || item.Template?.FindName("SubmenuBorder", item) is not Border { Child: ScrollViewer view }) return;
        if (view.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled) view.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        if (item.TryFindResource("MenuColumns") is ItemsPanelTemplate columns && item.ItemsPanel != columns) item.ItemsPanel = columns;
    }

    private static void Fit(MenuItem item)
    {
        Unscroll(item);
        if (item.Template?.FindName("Border", item) is not Border { Child: FrameworkElement inner } border) return;
        if (item.Role is MenuItemRole.TopLevelHeader or MenuItemRole.TopLevelItem)
        {
            border.Margin = AroundInBar;
            if ((item.Template.FindName("HeaderPresenter", item) as FrameworkElement)?.Parent is FrameworkElement words) words.Margin = InsideInBar;
            return;
        }
        border.Margin = Around;
        // An item that opens another menu has no room for a check mark, and would stand further left than the others
        bool besideChecks = item.Role == MenuItemRole.SubmenuHeader && ItemsControl.ItemsControlFromItemContainer(item) is { } menu && menu.Items.OfType<MenuItem>().Any(m => m.IsCheckable && m.IsVisible);
        inner.Margin = besideChecks ? Inside with { Left = Inside.Left + CheckRoom } : Inside;
        if (item.Template.FindName("CheckBoxIconBorder", item) is Border check) check.Height = 17;
    }
}
