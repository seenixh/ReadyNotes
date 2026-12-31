namespace ReadyNotes.Documents;

/// <summary>The address of a link to another note in the app. Anywhere else it leads nowhere, so in files, on paper and in other programs its words are plain text.</summary>
public static class NoteLink
{
    private const string Scheme = "note:";

    public static string To(string id) => Scheme + id;

    /// <summary>The note an address is of; null when it is one of the web.</summary>
    public static string? IdOf(string? address) => address != null && address.Length > Scheme.Length && address.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase) ? address[Scheme.Length..] : null;

    /// <summary>What a link says when the mouse rests on it.</summary>
    public static string TipFor(string address) => IdOf(address) != null ? "Click to go to this note\nCtrl+click opens it beside this one" : address + "\nCtrl+click to open";
}
