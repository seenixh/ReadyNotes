using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using ReadyNotes.Core;
using ReadyNotes.Documents;
using ReadyNotes.Editing;

namespace ReadyNotes.Views;

// Picture spaces: what the window adds to them, like files, questions and their menu
public partial class MainWindow
{
    internal SpaceLayer Spaces => _pane.Spaces;

    private void StartSpaces()
    {
        foreach (var side in new[] { _first, _second })
        {
            var layer = side.Spaces;
            layer.MenuWanted += () => SpaceMenu(null);
            side.SpaceBar.MoreWanted += SpaceMenu;
            side.SpaceBar.PicturesWanted += InsertPictures;
            side.PostIts.GotKeyboardFocus += (_, _) => layer.Stop(false);
            layer.GotKeyboardFocus += (_, _) => FollowSticky();
            layer.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(FollowSticky);
            layer.Changed += () => { if (layer == Spaces) FollowSticky(); };
        }
    }

    /// <summary>Whether what is typed goes to a picture space, also while a menu is open.</summary>
    private bool InSpace => Spaces.IsActive && FocusManager.GetFocusedElement(this).IsIn(Spaces);

    /// <summary>What a key or menu item does while a picture space is worked in. True when it was dealt with.</summary>
    private bool DoOnSpace(string command)
    {
        if (!InSpace) return false;
        var box = Spaces.Writing;
        switch (command)
        {
            case "pastetext" or "pastemd":
                if (box != null) box.Paste();
                else if (Clipboard.GetText() is { Length: > 0 } text) Spaces.AddWords(text.Replace("\r\n", "\n").Trim('\n'), null);
                return true;
            case "datetime" or "date":
                var now = DateTime.Now.ToString(command == "date" ? "D" : "g");
                if (box != null) box.Put(now); else Spaces.AddWords(now, null);
                return true;
            case "bold": Spaces.SetBold(!Spaces.Picked.Any(i => i.Bold)); return true;
            case "italic": Spaces.SetItalic(!Spaces.Picked.Any(i => i.Italic)); return true;
            case "underline" or "strike" or "super" or "sub" or "codetext" or "clear" or "bullets" or "numbers" or "checks" or "indent" or "outdent" or "left" or "center" or "right" or "justify"
                or "kind0" or "kind1" or "kind2" or "kind3" or "kind4" or "kind5" or "rule" or "table" or "tablebutton" or "splitcell" or "link" or "notelink" or "mark":
                SayFor(5, "That is for the text of the note. Click in the text to do it there.");
                return true;
            default: return false;
        }
    }

    /// <summary>Puts an empty picture space in the note, to add pictures and shapes to.</summary>
    public void AddSpace() => Writable?.InsertSpace(new Space());

    private void SpaceMenu(UIElement? below)
    {
        var s = Spaces;
        if (!s.IsActive) return;
        // By a right click it opens at the mouse. Below the whole space there would be hardly any room for it
        if (below == null) _pane.SpaceBar.OpenMenu(s, m => FillSpaceMenu(m, byClick: true), PlacementMode.MousePoint);
        else _pane.SpaceBar.OpenMenu(below, m => FillSpaceMenu(m, byClick: false));
    }

    private void FillSpaceMenu(ItemsControl menu, bool byClick)
    {
        var s = Spaces;
        var picked = s.Picked.ToList();
        bool any = picked.Count > 0;
        if (any)
        {
            if (s.One is { Kind: SpaceKind.Text }) menu.Add("_Edit text", () => s.Write(s.PickedAt[0]), keys: "Enter");
            menu.Add("Cu_t", () => { s.Copy(); s.Delete(); }, keys: "Ctrl+X");
            menu.Add("_Copy", s.Copy, keys: "Ctrl+C");
        }
        menu.Add("_Paste", () => ApplicationCommands.Paste.Execute(null, s), keys: "Ctrl+V");
        if (any)
        {
            menu.Add("D_uplicate", s.Duplicate, keys: "Ctrl+D");
            menu.Add("_Delete", s.Delete, keys: "Del");
            menu.Line();
            _pane.SpaceBar.FillOrder(menu.Add("_Order"));
            var align = menu.Add(picked.Count > 1 ? "Ali_gn objects" : "Ali_gn in space");
            foreach (var (name, across, to) in new[] { ("_Left", true, -1), ("_Center", true, 0), ("_Right", true, 1), ("_Top", false, -1), ("_Middle", false, 0), ("_Bottom", false, 1) })
            {
                if (name == "_Top") align.Line();
                align.Add(name, () => s.Align(across, to));
            }
            var clear = menu.Add("_Transparency");
            foreach (var part in new[] { 0, 0.25, 0.5, 0.75 }) clear.Add(part == 0 ? "None" : $"{part:P0}", () => s.SetOpacity(1 - part), isChecked: picked.All(i => Math.Abs(i.Opacity - (1 - part)) < 0.01));
            if (picked.Any(i => i.Kind == SpaceKind.Picture))
            {
                if (s.One is { Kind: SpaceKind.Picture } one)
                {
                    menu.Add("C_rop picture", () => s.Cropping = true);
                    menu.Add("Sa_ve picture as...", () => SavePicture(one));
                }
                menu.Add("Reset to original si_ze", s.Original);
                menu.Add("Detac_h from picture space", s.Detach);
            }
        }
        menu.Line();
        menu.Add("_Select all", s.PickAll, s.Space.Items.Count > 0, keys: "Ctrl+A");
        menu.Add("Arrange pictures in ro_ws", s.LineUp, s.Space.Items.Count(i => i.Kind == SpaceKind.Picture) > 1);
        menu.Add("_Fit space to contents", s.FitHeight, s.Space.Items.Count > 0);
        menu.Add("_Move annotations with picture", () => { _work.Settings.PiecesGoAlong = !_work.Settings.PiecesGoAlong; Changed(); }, isChecked: s.Carries);
        menu.Line();
        menu.Add("Copy space as _image", s.CopyAsPicture, s.Space.Items.Count > 0);
        menu.Add("E_xport space as image...", SaveSpace, s.Space.Items.Count > 0);
        menu.Add("F_latten to single image...", MergeSpace, s.Space.Items.Count > 0);
        menu.Line();
        menu.Add("Insert line a_bove", () => Editor?.WriteBeside(s.View!, below: false), keys: "Shift+Enter");
        menu.Add("I_nsert line below", () => Editor?.WriteBeside(s.View!, below: true), keys: "Enter");
        // Not in the menu of a picture, where it is too close to deleting only that
        if (byClick && any) return;
        menu.Line();
        menu.Add("Delete picture space...", DeleteSpace);
    }

    private void DeleteSpace()
    {
        if (Spaces.Space.Items.Count > 0 && !Sure("Delete picture space", "Delete this picture space and everything in it?\n\nYou can undo this with Ctrl+Z while the note is open.", "Delete")) return;
        Spaces.RemoveSpace();
    }

    private void MergeSpace()
    {
        if (Sure("Flatten to single image", "Flatten everything in this picture space to a single image?\n\nBlurred and covered areas can't be uncovered in this note afterwards, and objects can't be moved separately. Earlier versions of the note (Ctrl+Shift+H) and backups still contain the separate pictures.", "Flatten")) Spaces.Merge();
    }

    private void SavePicture(SpaceItem item)
    {
        if (Editor?.PictureData(item.Id) is { } data) SavePicture(data);
    }

    private void SaveSpace()
    {
        if (Spaces.Part(all: true) is not { } part) return;
        var d = new SaveFileDialog { Title = "Export space as image", FileName = "Picture.png", Filter = "Picture (*.png)|*.png" };
        if (d.ShowDialog(this) == true) TryFile("The image couldn't be saved", () => File.WriteAllBytes(d.FileName, DocReader.Png(Spaces.Flat(part))));
    }

    /// <summary>Puts pictures in the note: in the space that is worked in, or else in a new one where the caret is.</summary>
    private void AddPictures(IEnumerable<string> files)
    {
        var read = new List<byte[]>();
        var problems = new List<string>();
        foreach (var file in files)
            try
            {
                var data = File.ReadAllBytes(file);
                // Checked before it goes in, so that a file that only calls itself a picture doesn't
                var frame = System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(data), System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                read.Add(Path.GetExtension(file).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" ? data : DocReader.Png(frame));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or System.Runtime.InteropServices.COMException or ArgumentException or OverflowException or InvalidOperationException)
            {
                Log.Warn("A picture couldn't be read", e);
                problems.Add(Path.GetFileName(file));
            }
        if (read.Count > 0) { if (Spaces.IsActive) Spaces.AddPictures(read); else Writable?.InsertPictures(read); }
        if (problems.Count > 0) Dialogs.Tell(this, "Insert a picture", $"{(problems.Count == 1 ? "This picture" : "These pictures")} couldn't be read:\n{string.Join("\n", problems.Take(8))}");
    }
}
