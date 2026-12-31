using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ReadyNotes.Documents;
using ReadyNotes.Editing;

namespace ReadyNotes.Views;

// Stickers: picking one, stamping it on the note, and the menu of one that is there
public partial class MainWindow
{
    private readonly StickerPicker _stickers = new();
    private long _stickersClosed;
    private const int RecentStickers = 40;

    /// <summary>The stickers of the note that is written in.</summary>
    internal StickerLayer Stamps => _pane.Stickers;
    internal StickerPicker StickerPicker => _stickers;

    private void StartStickers()
    {
        foreach (var side in new[] { _first, _second })
        {
            var (layer, spaces, bar) = (side.Stickers, side.Spaces, side.SpaceBar);
            layer.MenuWanted += StickerMenu;
            layer.OtherWanted += from => _stickers.Open(from, PlacementMode.Top);
            layer.Changed += () => { bar.Stamps = layer.Stamping != null; if (layer == Stamps) ShowStamping(); };
            // Only one thing is worked with at a time
            layer.GotKeyboardFocus += (_, _) => { spaces.Stop(false); FollowSticky(); };
            layer.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(FollowSticky);
            side.PostIts.GotKeyboardFocus += (_, _) => layer.Pick(null);
            spaces.GotKeyboardFocus += (_, _) => layer.Pick(null);
            spaces.Changed += () => { if (spaces.Tool != null) layer.Stop(); };
            bar.StickersWanted += from => PickSticker(from);
            spaces.Detached += picture => { layer.Pick(picture); SayFor(8, "The picture is detached. Drag it anywhere in the note; hover over another picture to merge them."); };
            layer.Merged += (space, at) => { if (spaces.Start(space)) spaces.Pick(at); };
        }
        _stickers.Recent = () => _work.Settings.Stickers;
        _stickers.Picked += sticker =>
        {
            Stamps.Stamp(sticker);
            ShowStamping();
            _work.Settings.Stickers = [sticker.Name, .. _work.Settings.Stickers.Where(s => s != sticker.Name).Take(RecentStickers - 1)];
            _work.SaveSettings();
        };
        _stickers.Closed += () => { _stickersClosed = Environment.TickCount64; ShowStamping(); };
    }

    private void ShowStamping() => StickerButton.IsChecked = Stamps.Stamping != null || _stickers.IsOpen;

    /// <summary>Shows the stickers to pick one from, below a button. While one is being stamped, that is done instead.</summary>
    private void PickSticker(FrameworkElement? from = null)
    {
        // The click that closed the box was on its button
        if (Stamps.Stamping != null || Environment.TickCount64 - _stickersClosed < 250) { Stamps.Stop(); ShowStamping(); return; }
        if (Writable == null) { ShowStamping(); return; }
        from ??= StickerButton;
        if (from.IsVisible) _stickers.Open(from); else _stickers.Open(_pane, PlacementMode.Center);
        ShowStamping();
    }

    private void StickerMenu()
    {
        var layer = Stamps;
        if (layer.Picked is not { } s || layer.Editor is not { } e) return;
        var menu = new ContextMenu { PlacementTarget = layer, Placement = PlacementMode.MousePoint };
        bool picture = s.Look.IsPicture;
        if (picture)
        {
            menu.Add("Cu_t", () => { layer.Copy(); layer.Delete(); }, keys: "Ctrl+X");
            menu.Add("_Copy", layer.Copy, keys: "Ctrl+C");
        }
        menu.Add("D_uplicate", layer.Duplicate, keys: "Ctrl+D");
        if (!picture) menu.Add("_Stamp another", () => { if (Stickers.Of(s.Look.Name) is { } same) layer.Stamp(same); }, Stickers.Of(s.Look.Name) != null);
        menu.Add("_Delete", layer.Delete, keys: "Del");
        menu.Line();
        menu.Add("Rotate _left", () => layer.Change(l => l with { Angle = SpaceItem.Norm(l.Angle - 90) }));
        menu.Add("Rotate _right", () => layer.Change(l => l with { Angle = SpaceItem.Norm(l.Angle + 90) }));
        menu.Add("Reset rotati_on", () => layer.Change(l => l with { Angle = 0 }), s.Look.Angle != 0);
        bool flips = picture || Stickers.Of(s.Look.Name) is { HasWords: false };
        menu.Add("Flip _horizontally", () => layer.Flip(true), flips);
        menu.Add("Flip _vertically", () => layer.Flip(false), flips);
        menu.Line();
        menu.Add("Bring to _front", () => e.LiftStamp(s, true), e.Stamps.Count > 1 && e.Stamps[^1] != s, keys: "Ctrl+]");
        menu.Add("Send to _back", () => e.LiftStamp(s, false), e.Stamps.Count > 1 && e.Stamps[0] != s, keys: "Ctrl+[");
        var clear = menu.Add("_Transparency");
        foreach (var part in new[] { 0, 0.25, 0.5, 0.75 }) clear.Add(part == 0 ? "None" : $"{part:P0}", () => layer.Change(l => l with { Opacity = 1 - part }), isChecked: Math.Abs(s.Look.Opacity - (1 - part)) < 0.01);
        if (picture)
        {
            menu.Line();
            menu.Add("Sav_e picture as...", () => { if (e.PictureData(s.Look.Pieces[0].Id) is { } data) SavePicture(data); });
            menu.Add("Reset to original si_ze", layer.Original);
            menu.Line();
            menu.Add("_Merge with picture space", layer.Merge, layer.CanMerge);
            menu.Add("_New picture space from picture", layer.ToSpace);
        }
        // The sticker stays picked, so that the keys go on being for it
        menu.Closed += (_, _) => { if (layer.Picked != null && layer.IsVisible) layer.Focus(); };
        StickerMenuShown = menu;
        menu.IsOpen = true;
    }

    internal ContextMenu? StickerMenuShown { get; private set; }
}
