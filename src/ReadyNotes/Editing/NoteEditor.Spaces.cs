using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using ReadyNotes.Documents;

namespace ReadyNotes.Editing;

// Picture spaces in the text. What is done in them with the mouse and keys is in SpaceLayer.
public sealed partial class NoteEditor
{
    /// <summary>A mouse button went down on a picture space.</summary>
    internal event Action<SpaceView, MouseButtonEventArgs>? SpacePressed;
    /// <summary>A picture space is to be worked in, as if it was clicked.</summary>
    internal event Action<SpaceView>? SpaceWanted;

    internal void Press(SpaceView view, MouseButtonEventArgs e) => SpacePressed?.Invoke(view, e);

    public IEnumerable<SpaceView> Spaces => Places.Spaces(Document.Blocks).Select(SpaceView.In).OfType<SpaceView>();

    /// <summary>How wide the text is, on the screen at its usual size.</summary>
    public double TextWidth
    {
        get
        {
            if (Unwrapped) return Window > 100 ? SpaceRoom : 640;
            double width = double.IsNaN(Document.PageWidth) ? ViewportWidth : Document.PageWidth;
            return width > 100 ? Math.Max(80, width - Document.PagePadding.Left - Document.PagePadding.Right) : 640;
        }
    }

    private double _room = double.PositiveInfinity, _across;

    /// <summary>
    /// How wide a picture space can be. When lines don't wrap, the page is as wide as the longest one, which can be many
    /// times what the window shows. A space as wide as that would be mostly out of sight, so it is as wide as the window.
    /// </summary>
    internal double SpaceRoom => Unwrapped && Window > 0 ? Math.Max(80, Window - Document.PagePadding.Left - Document.PagePadding.Right) : double.PositiveInfinity;

    /// <summary>How far picture spaces are moved to the right, to stay in sight when long lines are scrolled sideways.</summary>
    internal double SpaceShift => Unwrapped ? HorizontalOffset : 0;

    /// <summary>The picture spaces were moved sideways, without the text being laid out again.</summary>
    internal event Action? SpacesShifted;

    // After the window, the zoom, the wrapping or the place across changed. Tables are as wide as the window too
    private void FitSpaces()
    {
        double room = SpaceRoom, across = SpaceShift;
        bool sized = room != _room, moved = across != _across;
        if (!sized && !moved) return;
        (_room, _across) = (room, across);
        if (sized && Unwrapped) SetWidth();
        foreach (var space in Spaces)
        {
            if (sized) space.InvalidateMeasure();
            space.Follow(across);
        }
        if (moved) SpacesShifted?.Invoke();
    }

    // The text box scrolls to where its caret is. Beside a picture space that is at the end of the page, so with long lines
    // that don't wrap far off to the right, where there is nothing: then it goes back to where it was. Called while the
    // window is laid out, so the jump is never seen. Scrolling by hand is left alone.
    private void StayWithSpaces(ScrollChangedEventArgs e)
    {
        if (!Unwrapped || e.HorizontalChange <= 0 || Mouse.Captured is Thumb or RepeatButton || !(BesideSpace(Selection.Start) || BesideSpace(Selection.End))) return;
        ScrollToHorizontalOffset(e.HorizontalOffset - e.HorizontalChange);

        // The caret was brought just into view: it is at the right edge, or the page is at its end. Of a selection the end that doesn't move can be beside a space too
        bool BesideSpace(TextPointer end) => end.Parent is BlockUIContainer block && NoteStyles.GetSpace(block) != null
            && end.GetCharacterRect(LogicalDirection.Forward) is { IsEmpty: false } caret && View.Right - caret.X is var left && left >= -2 && (left <= 14 * Zoom || e.HorizontalOffset + e.ViewportWidth >= e.ExtentWidth - 1);
    }

    /// <summary>Changes what a picture space shows, as one step that can be undone.</summary>
    internal void SetSpace(SpaceView view, Space space)
    {
        if (IsReadOnly || view.Block is not { } block) return;
        var xml = space.Xml();
        if (xml == NoteStyles.GetSpace(block)) { view.Try(null); return; }
        BeginChange();
        try { NoteStyles.SetSpace(block, xml); }
        finally { EndChange(); }
    }

    /// <summary>Puts a new picture space in the text at the caret, and starts to work in it.</summary>
    internal SpaceView? InsertSpace(Space space, bool starts = true)
    {
        if (IsReadOnly) return null;
        var before = Spaces.ToHashSet();
        Insert(new NoteDoc([new SpaceBlock { Space = space }]));
        var made = Spaces.FirstOrDefault(s => !before.Contains(s));
        if (Unwrapped) ScrollToHorizontalOffset(0); // back from the end of a long line, to where the space and the notes are
        if (made == null || !starts) return made;
        UpdateLayout();
        SpaceWanted?.Invoke(made);
        return made;
    }

    /// <summary>Puts pictures in the note: together in a space of their own, as high as they need.</summary>
    public void InsertPictures(IEnumerable<byte[]> pictures)
    {
        double room = TextWidth;
        Space? space = null;
        foreach (var data in pictures)
            if (ItemOf(data) is { } item) space = space == null ? Documents.Space.Around(item, room) : space.Adding(item, room);
        if (space != null) InsertSpace(space);
    }

    /// <summary>Keeps a picture with the note's, as a piece for a picture space in its own size.</summary>
    internal SpaceItem? ItemOf(byte[] data)
    {
        if (SpaceArt.Load(data) is not { } picture) return null;
        var (width, height) = SizeOf(data) ?? (picture.Width, picture.Height);
        double angle = TurnOf(data);
        return new SpaceItem { Kind = SpaceKind.Picture, Id = _images.Add(data), Width = width, Height = height, Angle = angle };
    }

    /// <summary>Takes a picture out of the text and puts it in a space of its own, below what it was in.</summary>
    internal void SpaceFrom(Image image)
    {
        if (IsReadOnly || image.Parent is not InlineUIContainer inline || ImageData(image) is not { } data || ItemOf(data) is not { } item) return;
        BeginChange();
        SpaceView? made;
        try
        {
            CaretPosition = inline.ElementEnd.GetInsertionPosition(LogicalDirection.Forward);
            inline.SiblingInlines.Remove(inline);
            made = InsertSpace(Documents.Space.Around(item, TextWidth), starts: false);
        }
        finally { EndChange(); }
        if (made != null) { UpdateLayout(); SpaceWanted?.Invoke(made); }
    }

    internal byte[]? PictureData(string id) => _images.Get(id);

    // As large as it means to be; the one that is shown may have been read smaller
    private static (double, double)? SizeOf(byte[] data)
    {
        try
        {
            var frame = BitmapFrame.Create(new MemoryStream(data), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            return frame.Width > 0 && frame.Height > 0 && frame.Width / frame.Height is > 0.0005 and < 2000 ? (Math.Max(1, frame.Width), Math.Max(1, frame.Height)) : null;
        }
        catch (Exception e) when (e is NotSupportedException or IOException or FileFormatException or ArgumentException or InvalidOperationException or OverflowException or System.Runtime.InteropServices.COMException) { return null; }
    }

    // A phone that was held upright writes down that its photo has to be turned
    private static double TurnOf(byte[] data)
    {
        try
        {
            var about = BitmapFrame.Create(new MemoryStream(data), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Metadata as BitmapMetadata;
            return about?.GetQuery("System.Photo.Orientation") is ushort turn ? turn switch { 3 => 180, 6 => 90, 8 => -90, _ => 0 } : 0;
        }
        catch (Exception e) when (e is NotSupportedException or IOException or FileFormatException or ArgumentException or InvalidOperationException or OverflowException or System.Runtime.InteropServices.COMException) { return 0; }
    }

    /// <summary>Takes a picture space out of the note, with what is in it. The caret goes where it was.</summary>
    internal void RemoveSpace(SpaceView view)
    {
        if (IsReadOnly || view.Block is not { } block) return;
        BeginChange();
        try
        {
            CaretPosition = BesideSpace(view, below: true).ContentStart;
            block.SiblingBlocks.Remove(block);
        }
        finally { EndChange(); }
    }

    /// <summary>The line right below or above a picture space, made when there is none.</summary>
    internal Paragraph BesideSpace(SpaceView view, bool below)
    {
        var block = view.Block!;
        if ((below ? block.NextBlock : block.PreviousBlock) is Paragraph p && KindOf(p) != ParaKind.Rule) return p;
        return NewLineBeside(block, below);
    }

    /// <summary>Makes an empty line below or above a picture space, to write there.</summary>
    internal void WriteBeside(SpaceView view, bool below)
    {
        if (IsReadOnly || view.Block is not { } block) return;
        CaretPosition = NewLineBeside(block, below).ContentStart;
        Focus();
    }

    private Paragraph NewLineBeside(BlockUIContainer block, bool below)
    {
        var made = new Paragraph();
        BeginChange();
        if (below) block.SiblingBlocks.InsertAfter(block, made); else block.SiblingBlocks.InsertBefore(block, made);
        EndChange();
        return made;
    }

    // With the arrow keys the caret can come to stand beside a picture space, where there is no line. What is written there gets one.
    private Paragraph? LineAtCaret()
    {
        if (CaretPosition.Paragraph is { } here) return here;
        if (CaretPosition.Parent is not BlockUIContainer block) return null;
        var line = NewLineBeside(block, CaretPosition.CompareTo(block.ContentStart) > 0);
        CaretPosition = line.ContentStart;
        return line;
    }

    // Backspace or Delete beside a picture space: all that is in it doesn't go with one key, it is only picked
    private bool DeletesBeside(bool back)
    {
        if (!Selection.IsEmpty) return false;
        if (CaretPosition.Parent is BlockUIContainer here)
        {
            // Right beside it, where there is no line
            bool behind = CaretPosition.CompareTo(here.ContentStart) > 0;
            if (behind == back) return PickSpace(here);
            if ((back ? here.PreviousBlock : here.NextBlock) is not Paragraph line) return true;
            if (new TextRange(line.ContentStart, line.ContentEnd).IsEmpty) { BeginChange(); line.SiblingBlocks.Remove(line); EndChange(); }
            else CaretPosition = back ? line.ContentEnd : line.ContentStart;
            return true;
        }
        if (CaretPosition.Paragraph is not { } p || KindOf(p) != ParaKind.Text && back || (back ? p.PreviousBlock : p.NextBlock) is not BlockUIContainer space) return false;
        if (!(back ? new TextRange(p.ContentStart, CaretPosition) : new TextRange(CaretPosition, p.ContentEnd)).IsEmpty) return false;
        // An empty line goes, as long as there is another one to write in
        if ((back ? p.NextBlock : p.PreviousBlock) != null && new TextRange(p.ContentStart, p.ContentEnd).IsEmpty) { BeginChange(); CaretPosition = back ? space.ContentEnd : space.ContentStart; p.SiblingBlocks.Remove(p); EndChange(); }
        return PickSpace(space);
    }

    private bool PickSpace(Block? beside)
    {
        if (SpaceView.In(beside as BlockUIContainer) is not { } view) return false;
        SpaceWanted?.Invoke(view);
        return SpaceWanted != null;
    }
}
