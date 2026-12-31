using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace ReadyNotes.Data;

public abstract class Watched : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Changed(name);
        return true;
    }

    protected void Changed(string? name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>A set of notes with tabs of its own. One is shown at a time.</summary>
public sealed class Binder : Watched
{
    private string _name = "";
    private string? _color;
    private bool _hasPassword, _isLocked;

    public required string Id { get; init; }
    public string Name { get => _name; set => Set(ref _name, value); }
    public string? Color { get => _color; set => Set(ref _color, value); }
    public int Position { get; set; }
    /// <summary>Its notes are sealed in the file, and can only be read with its password.</summary>
    public bool HasPassword { get => _hasPassword; set => Set(ref _hasPassword, value); }
    /// <summary>The password wasn't given yet: the app doesn't know its notes.</summary>
    public bool IsLocked { get => _isLocked; set => Set(ref _isLocked, value); }
    /// <summary>The tab that was shown last.</summary>
    public string? ActiveNote { get; set; }
}

/// <summary>A folder in the list of notes. It opens and closes there; a note can be in one.</summary>
public sealed class NoteFolder
{
    public required string Id { get; init; }
    public required string BinderId { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Its place in the list among the folders and the notes beside them; without one it is new and stands on top.</summary>
    public int? Order { get; set; }
    public bool Folded { get; set; }
}

public enum NotePlace { Notes, Archive, Bin }

/// <summary>One note, without its formatted contents (those are read when it is shown).</summary>
public sealed class Note : Watched
{
    private string? _customTitle;
    private string _autoTitle = "";
    private string? _color;
    private bool _pinned;
    private DateTime _modified;
    private DateTime? _archived, _deleted;

    public required string Id { get; init; }
    public required string BinderId { get; set; }

    /// <summary>The name it was given; without one it goes by its first line.</summary>
    public string? CustomTitle { get => _customTitle; set { if (Set(ref _customTitle, string.IsNullOrWhiteSpace(value) ? null : value.Trim())) Changed(nameof(Title)); } }
    public string AutoTitle { get => _autoTitle; set { if (Set(ref _autoTitle, value) && _customTitle == null) Changed(nameof(Title)); } }
    public string Title => _customTitle ?? (_autoTitle.Length > 0 ? _autoTitle : Untitled);
    public const string Untitled = "New note";

    /// <summary>What it says, as plain text: for searching and for the list.</summary>
    public string Text { get; set; } = "";
    public string? Color { get => _color; set => Set(ref _color, value); }
    public bool Pinned { get => _pinned; set => Set(ref _pinned, value); }
    public DateTime Created { get; init; } = DateTime.UtcNow;
    public DateTime Modified { get => _modified; set => Set(ref _modified, value); }
    /// <summary>Its place among the tabs; null when it isn't open in one.</summary>
    public int? Tab { get; set; }
    /// <summary>The folder it is in, if any. An archived or deleted note remembers it.</summary>
    public string? FolderId { get; set; }
    /// <summary>Its place in the list, in its folder or beside the folders, when the user arranges the list; without one it is new and stands on top.</summary>
    public int? Order { get; set; }
    public int Caret { get; set; }
    public double Scroll { get; set; }
    public DateTime? Archived { get => _archived; set { if (Set(ref _archived, value)) Changed(nameof(Place)); } }
    public DateTime? Deleted { get => _deleted; set { if (Set(ref _deleted, value)) Changed(nameof(Place)); } }

    public NotePlace Place => _deleted != null ? NotePlace.Bin : _archived != null ? NotePlace.Archive : NotePlace.Notes;
    public bool IsBlank => _customTitle == null && string.IsNullOrWhiteSpace(Text);

    public static string NewId() => Guid.NewGuid().ToString("N");
}

public sealed record NoteVersion(long Id, DateTime Taken, string Text);
