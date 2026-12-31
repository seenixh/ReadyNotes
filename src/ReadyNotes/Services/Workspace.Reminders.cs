using ReadyNotes.Data;
using ReadyNotes.Documents;

namespace ReadyNotes.Services;

/// <summary>What a reminder says: about which note, and what is on the post-it it is for.</summary>
public sealed record Reminding(Reminder Reminder, Note? Note, string Title, string Text);

// Reminders: a time for a note, or for a post-it on it
public sealed partial class Workspace
{
    private readonly Dictionary<(string Note, string Sticky), Reminder> _reminders = [];

    public event Action? RemindersChanged;
    public IReadOnlyCollection<Reminder> Reminders => _reminders.Values;

    private void LoadReminders()
    {
        _reminders.Clear();
        foreach (var r in Store.LoadReminders()) _reminders[(r.NoteId, r.Sticky)] = r;
        RemindersChanged?.Invoke();
    }

    /// <summary>The reminder of a note itself, or of the post-it on it with this name.</summary>
    public Reminder? ReminderOf(Note n, string sticky = "") => _reminders.GetValueOrDefault((n.Id, sticky));
    /// <summary>The next time there is a reminder about a note or one of its post-its.</summary>
    public DateTime? NextOf(Note n) => _reminders.Values.Where(r => r.NoteId == n.Id).Min(r => (DateTime?)r.Due);

    /// <summary>Sets when there is a reminder, or with null takes it away.</summary>
    public void Remind(string note, string sticky, DateTime? due)
    {
        if (due is { } at)
        {
            var r = new Reminder(note, sticky, at.ToUniversalTime());
            if (_reminders.GetValueOrDefault((note, sticky)) == r) return;
            Store.SaveReminder(_reminders[(note, sticky)] = r);
        }
        else if (_reminders.Remove((note, sticky))) Store.RemoveReminder(note, sticky);
        else return;
        RemindersChanged?.Invoke();
    }

    private void ForgetReminders(Note n) // the store removes them with the note
    {
        foreach (var key in _reminders.Keys.Where(k => k.Note == n.Id).ToList()) _reminders.Remove(key);
        RemindersChanged?.Invoke();
    }

    /// <summary>What there is to be reminded of now. Reminders about notes that aren't there any more, or are in the recycle bin, are dropped.</summary>
    public List<Reminding> Due(DateTime now)
    {
        var due = new List<Reminding>();
        Dictionary<string, string>? all = null;
        foreach (var r in _reminders.Values.Where(r => r.Due <= now.ToUniversalTime()).OrderBy(r => r.Due).ToList())
        {
            if (Find(r.NoteId) is { } n)
            {
                var sticky = r.Sticky.Length == 0 ? null : Read(n).Stickies.FirstOrDefault(s => s.Id == r.Sticky);
                if (n.Place == NotePlace.Bin) { Remind(r.NoteId, r.Sticky, null); continue; }
                due.Add(new Reminding(r, n, n.Title, sticky != null ? sticky.Text.Trim() : AfterTitle(n)));
                continue;
            }
            // Of a locked binder nothing is said but its name
            all ??= Store.AllNotes();
            if (all.TryGetValue(r.NoteId, out var id) && Binders.FirstOrDefault(b => b.Id == id) is { IsLocked: true } binder)
                due.Add(new Reminding(r, null, $"A note in the binder \"{binder.Name}\"", "The binder is locked. Open it with its password to see what this is about."));
            else Remind(r.NoteId, r.Sticky, null);
        }
        return due;
    }

    // What a note says, without the line it goes by
    private static string AfterTitle(Note n)
    {
        var text = n.Text.Trim();
        if (n.CustomTitle == null) text = text.IndexOf('\n') is >= 0 and var end ? text[end..].Trim() : "";
        return text;
    }

    /// <summary>The binder a note is in, also when that is locked.</summary>
    public Binder? BinderOfId(string note) => Find(note) is { } n ? BinderOf(n) : Store.AllNotes().TryGetValue(note, out var id) ? Binders.FirstOrDefault(b => b.Id == id) : null;
}
