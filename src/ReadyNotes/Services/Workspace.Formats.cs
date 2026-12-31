using System.Text.Json;
using System.Text.Json.Serialization;
using ReadyNotes.Core;
using ReadyNotes.Data;
using ReadyNotes.Documents;

namespace ReadyNotes.Services;

/// <summary>The settings for all notes were changed: when, for which binder (null for the entire app), and from what to what.</summary>
public sealed record FormatChange(DateTime When, [property: JsonPropertyName("Profile")] string? Binder, NoteFormat Before, NoteFormat After);

// How notes look that weren't given a look of their own: the same in the entire app, or another way in a binder
public sealed partial class Workspace
{
    private const string FormatsKey = "formats";
    private const int ChangesKept = 200;

    private sealed class Formats
    {
        public NoteFormat App { get; set; } = NoteFormat.Original;
        [JsonPropertyName("Profiles")] public Dictionary<string, NoteFormat> Binders { get; set; } = [];
        public List<FormatChange> History { get; set; } = [];
    }

    private Formats _formats = new();

    private void LoadFormats(bool fromBackup = false)
    {
        var json = Store.Setting(FormatsKey);
        Formats? read = null;
        try { read = string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<Formats>(json); }
        catch (JsonException e) { Log.Warn("The formats of the notes couldn't be read; using the font in the settings", e); }
        _formats = new Formats { App = (read?.App ?? NoteFormat.Original).Sound() };
        foreach (var (id, format) in read?.Binders ?? []) if (format != null) _formats.Binders[id] = format.Sound();
        _formats.History.AddRange((read?.History ?? []).Where(c => c is { Before: not null, After: not null }).Select(c => c with { Before = c.Before.Sound(), After = c.After.Sound() }));
        // The font and size are in the settings too, where they were before there was more to set
        if (fromBackup && read != null) (Settings.Font, Settings.FontSize) = (_formats.App.Font, _formats.App.Size);
    }

    private void SaveFormats()
    {
        _formats.App = AppFormat;
        Store.SaveSetting(FormatsKey, JsonSerializer.Serialize(_formats));
        SaveSettings();
    }

    /// <summary>The settings for all notes of the app.</summary>
    public NoteFormat AppFormat => _formats.App with { Font = Settings.Font, Size = Settings.FontSize };
    public bool HasOwnFormat(Binder p) => _formats.Binders.ContainsKey(p.Id);
    public NoteFormat FormatOf(string binder) => _formats.Binders.GetValueOrDefault(binder) ?? AppFormat;
    /// <summary>The look of new notes in the binder that is shown.</summary>
    public NoteLook Look => FormatOf(Binder.Id).Look;
    public NoteLook LookOf(Note n) => FormatOf(n.BinderId).Look;
    /// <summary>The pages a note has: its own, or those of the others.</summary>
    public PageSetup SetupOf(Note n, NoteDoc doc) => doc.Page ?? FormatOf(n.BinderId).Page;

    /// <summary>When the settings were changed and how, the last time first.</summary>
    public IReadOnlyList<FormatChange> FormatHistory => _formats.History;

    private void Remember(string? binder, NoteFormat before, NoteFormat after)
    {
        if (before == after) return;
        _formats.History.Insert(0, new FormatChange(DateTime.UtcNow, binder, before, after));
        if (_formats.History.Count > ChangesKept) _formats.History.RemoveRange(ChangesKept, _formats.History.Count - ChangesKept);
    }

    /// <summary>Changes the font and size all notes follow. What was formatted in a note stays as it is.</summary>
    public void SetFont(string font, double size)
    {
        var before = AppFormat;
        (Settings.Font, Settings.FontSize) = (font, size);
        var after = AppFormat;
        if (before == after) return;
        // Trying a few in a row is one change
        if (_formats.History.FirstOrDefault() is { Binder: null } last && last.After == before && DateTime.UtcNow - last.When < TimeSpan.FromMinutes(5) && last.Before with { Font = "", Size = 0 } == last.After with { Font = "", Size = 0 })
        {
            before = last.Before;
            _formats.History.RemoveAt(0);
        }
        Remember(null, before, after);
        SaveFormats();
    }

    /// <summary>
    /// Makes these the settings of all notes in a binder, or with null in the entire app, and gives every note there this
    /// look: most of its text follows the settings from now on, and only what was made different within it stays so.
    /// With <paramref name="lines"/> off, headers and footers stay as they are.
    /// </summary>
    public int SetFormat(NoteFormat format, Binder? binder, bool lines = true)
    {
        format = format.Sound();
        SaveAll();
        var notes = _notes.Values.Where(n => binder == null || n.BinderId == binder.Id).ToList();
        var before = notes.ToDictionary(n => n, n => FormatOf(n.BinderId));
        int count = 0;
        foreach (var n in notes)
            try
            {
                var (doc, old) = (Read(n), before[n]);
                var own = doc.Page;
                var page = lines ? null : own is { } p && (p.Header, p.HeaderAlign, p.Footer, p.FooterAlign) != (old.Page.Header, old.Page.HeaderAlign, old.Page.Footer, old.Page.FooterAlign)
                    ? format.Page with { Header = p.Header, HeaderAlign = p.HeaderAlign, Footer = p.Footer, FooterAlign = p.FooterAlign } : null;
                bool changed = MainText.Follow(doc, old.Look);
                doc.Page = page;
                if (!changed && own == page) continue;
                // How it was is kept as a version
                Store.SaveContent(n, DocXml.Write(doc), keepVersion: true);
                if (_pages.TryGetValue(n.Id, out var open)) open.Show(doc, format.Look);
                count++;
            }
            catch (Exception e) when (e is not OutOfMemoryException) { Log.Error("A note couldn't be given the new format", e); }

        if (binder != null)
        {
            Remember(binder.Id, FormatOf(binder.Id), format);
            _formats.Binders[binder.Id] = format;
        }
        else
        {
            // Of all that was in use, what most notes had is what it was before
            Remember(null, AppFormat == format && _formats.Binders.Values.FirstOrDefault(f => f != format) is { } other ? other : AppFormat, format);
            _formats.App = format;
            _formats.Binders.Clear();
            (Settings.Font, Settings.FontSize) = (format.Font, format.Size);
        }
        SaveFormats();
        DressAll();
        Log.Info($"The format of all notes was set for {(binder == null ? "the entire app" : "a binder")}; {count} of {notes.Count} notes changed");
        return notes.Count;
    }
}
