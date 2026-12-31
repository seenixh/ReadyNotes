using ReadyNotes.Data;

namespace ReadyNotes.Services;

// The notes that were opened last
public sealed partial class Workspace
{
    private const int Remembered = 40;

    /// <summary>Another note was opened, or one was taken off the list.</summary>
    public event Action? RecentChanged;

    /// <summary>A note was opened: it comes first now.</summary>
    public void Opened(Note n)
    {
        if (n.Place != NotePlace.Notes || RecentIds.FirstOrDefault() == n.Id) return;
        Settings.RecentNotes = [n.Id, .. RecentIds.Where(id => id != n.Id).Take(Remembered - 1)];
        SaveSettings();
        RecentChanged?.Invoke();
    }

    public void NotRecent(IReadOnlyCollection<string> ids)
    {
        if (!RecentIds.Any(ids.Contains)) return;
        Settings.RecentNotes = [.. RecentIds.Where(id => !ids.Contains(id))];
        SaveSettings();
        RecentChanged?.Invoke();
    }

    // Versions before 1.17 didn't remember them: then it starts with those that were written in last
    private List<string> RecentIds => Settings.RecentNotes ??= [.. Notes.Where(n => n.Place == NotePlace.Notes).OrderByDescending(n => n.Modified).Take(Remembered).Select(n => n.Id)];

    /// <summary>
    /// The notes opened last, for where others can see them too, outside the app. None in the archive or the bin, none without
    /// anything in it, and none in a binder with a password, whether it is open or not.
    /// </summary>
    public IEnumerable<Note> RecentForAll => RecentIds.Select(Find).OfType<Note>().Where(n => n.Place == NotePlace.Notes && !n.IsBlank && !BinderOf(n).HasPassword);
}
