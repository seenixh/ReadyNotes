using System.Reflection;
using System.Windows.Controls.Primitives;
using ReadyNotes.Core;
using ReadyNotes.Data;

namespace ReadyNotes.Editing;

/// <summary>
/// The user's own words, which the spell checker takes as right in every note. They are given to each editor's own
/// checker. The usual way (SpellCheck.CustomDictionaries) isn't used on purpose: it registers the words with Windows for
/// every program, and leaves them there when the app is ended by force.
/// </summary>
public sealed class SpellDictionary(NoteStore store)
{
    private static readonly PropertyInfo? TextEditor = typeof(TextBoxBase).GetProperty("TextEditor", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly PropertyInfo? Speller = TextEditor?.PropertyType.GetProperty("Speller", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly MethodInfo? Accept = Speller?.PropertyType.GetMethod("IgnoreAll", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(string)]);
    private static bool _warned;

    private readonly List<WeakReference<TextBoxBase>> _editors = [];
    private readonly SortedSet<string> _words = new(store.Words(), StringComparer.Ordinal);

    public IReadOnlyCollection<string> Words => _words;

    /// <summary>Gives an editor the words. Needed again whenever its spell check was switched on.</summary>
    public void Attach(TextBoxBase editor)
    {
        _editors.RemoveAll(e => !e.TryGetTarget(out var known) || known == editor);
        _editors.Add(new WeakReference<TextBoxBase>(editor));
        foreach (var word in _words) Teach(editor, word);
    }

    public void Add(string word)
    {
        word = word.Trim();
        if (word.Length == 0 || !_words.Add(word)) return;
        store.AddWord(word);
        foreach (var e in _editors) if (e.TryGetTarget(out var editor)) Teach(editor, word);
    }

    public void Remove(string word)
    {
        if (!_words.Remove(word)) return;
        store.RemoveWord(word);
        // A checker can't be told to forget a word, but a new one doesn't know it
        foreach (var e in _editors)
            if (e.TryGetTarget(out var editor) && editor.SpellCheck.IsEnabled)
            {
                editor.SpellCheck.IsEnabled = false;
                editor.SpellCheck.IsEnabled = true;
                foreach (var one in _words) Teach(editor, one);
            }
    }

    private static void Teach(TextBoxBase editor, string word)
    {
        try
        {
            if (Accept == null) throw new MissingMethodException("The text box has no such spell checker");
            if (Speller!.GetValue(TextEditor!.GetValue(editor)) is { } checker) Accept.Invoke(checker, [word]);
        }
        catch (Exception e) when (e is TargetInvocationException or MissingMethodException or TargetException)
        {
            if (!_warned) Log.Warn("The spell checker didn't take the user's own words", e);
            _warned = true;
        }
    }
}
