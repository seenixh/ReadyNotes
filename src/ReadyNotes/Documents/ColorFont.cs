using System.Buffers.Binary;
using System.Text;
using System.Windows.Media;
using ReadyNotes.Core;

namespace ReadyNotes.Documents;

/// <summary>
/// The font with Windows' own color symbols. WPF draws its letters in one color only, so this reads what each symbol is
/// put together from: outlines, one over the other, each with a color.
/// </summary>
internal sealed class ColorFont
{
    private const double Em = 100;

    private static readonly Lazy<ColorFont?> Found = new(() =>
    {
        try { return new Typeface("Segoe UI Emoji").TryGetGlyphTypeface(out var face) ? new ColorFont(face) : null; }
        catch (Exception e)
        {
            // Another version of Windows: the stickers that are drawn here are there all the same
            Log.Warn($"Windows' color symbols can't be read ({e.GetType().Name})");
            return null;
        }
    });

    /// <summary>The one on this computer, or null when it has none that can be read.</summary>
    public static ColorFont? Here => Found.Value;

    private readonly GlyphTypeface _face;
    private readonly Dictionary<ushort, (int First, int Count)> _symbols = [];
    private readonly (ushort Glyph, ushort Color)[] _layers;
    private readonly Brush[] _colors;
    // Symbols of several letters, such as a person with a microscope for somebody in science: by the first of them
    private readonly Dictionary<ushort, List<(ushort[] Then, ushort Made)>> _joined = [];

    private ColorFont(GlyphTypeface face)
    {
        _face = face;
        using var file = face.GetFontStream();
        var tables = new Dictionary<string, (long At, int Length)>();
        var head = Read(file, 0, 12);
        var list = Read(file, 12, 16 * U16(head, 4));
        for (int i = 0; i < list.Length; i += 16) tables[Encoding.ASCII.GetString(list, i, 4)] = (U32(list, i + 8), (int)U32(list, i + 12));

        // Which outlines make a symbol, and the number of the color of each
        var (colr, _) = tables["COLR"];
        head = Read(file, colr, 14);
        int symbols = U16(head, 2), layers = U16(head, 12);
        var data = Read(file, colr + U32(head, 4), symbols * 6);
        for (int i = 0; i < data.Length; i += 6) _symbols[U16(data, i)] = (U16(data, i + 2), U16(data, i + 4));
        data = Read(file, colr + U32(head, 8), layers * 4);
        _layers = new (ushort, ushort)[layers];
        for (int i = 0; i < layers; i++) _layers[i] = (U16(data, 4 * i), U16(data, 4 * i + 2));

        var (cpal, _) = tables["CPAL"];
        head = Read(file, cpal, 14);
        data = Read(file, cpal + U32(head, 8) + 4 * U16(head, 12), 4 * U16(head, 2));
        _colors = new Brush[data.Length / 4];
        for (int i = 0; i < _colors.Length; i++) (_colors[i] = new SolidColorBrush(Color.FromArgb(data[4 * i + 3], data[4 * i + 2], data[4 * i + 1], data[4 * i]))).Freeze();

        if (tables.TryGetValue("GSUB", out var gsub)) ReadJoined(Read(file, gsub.At, gsub.Length));
    }

    private void ReadJoined(byte[] t)
    {
        int lookups = U16(t, 8);
        for (int i = 0; i < U16(t, lookups); i++)
        {
            int lookup = lookups + U16(t, lookups + 2 + 2 * i);
            for (int k = 0; k < U16(t, lookup + 4); k++)
            {
                int sub = lookup + U16(t, lookup + 6 + 2 * k), type = U16(t, lookup);
                if (type == 7) { type = U16(t, sub + 2); sub += (int)U32(t, sub + 4); }
                if (type != 4) continue;
                var firsts = Covered(t, sub + U16(t, sub + 2));
                for (int s = 0; s < U16(t, sub + 4) && s < firsts.Count; s++)
                {
                    int set = sub + U16(t, sub + 6 + 2 * s);
                    if (!_joined.TryGetValue(firsts[s], out var all)) _joined[firsts[s]] = all = [];
                    for (int l = 0; l < U16(t, set); l++)
                    {
                        int one = set + U16(t, set + 2 + 2 * l);
                        all.Add(([.. Enumerable.Range(0, U16(t, one + 2) - 1).Select(r => U16(t, one + 4 + 2 * r))], U16(t, one)));
                    }
                }
            }
        }
    }

    private static List<ushort> Covered(byte[] t, int at)
    {
        var all = new List<ushort>();
        int count = U16(t, at + 2);
        for (int i = 0; i < count; i++)
            if (U16(t, at) == 1) all.Add(U16(t, at + 4 + 2 * i));
            else for (int g = U16(t, at + 4 + 6 * i); g <= U16(t, at + 6 + 6 * i); g++) all.Add((ushort)g);
        return all;
    }

    private static byte[] Read(Stream from, long at, int length)
    {
        var data = new byte[length];
        from.Position = at;
        from.ReadExactly(data);
        return data;
    }

    private static ushort U16(byte[] t, int at) => BinaryPrimitives.ReadUInt16BigEndian(t.AsSpan(at));
    private static uint U32(byte[] t, int at) => BinaryPrimitives.ReadUInt32BigEndian(t.AsSpan(at));

    private ushort? GlyphOf(string symbol)
    {
        var letters = new List<ushort>();
        foreach (var rune in symbol.EnumerateRunes())
        {
            if (rune.Value == 0xFE0F) continue; // "in color, please": it always is
            if (!_face.CharacterToGlyphMap.TryGetValue(rune.Value, out var letter)) return null;
            letters.Add(letter);
        }
        if (letters.Count == 0) return null;
        if (letters.Count == 1) return letters[0];
        return _joined.TryGetValue(letters[0], out var all) && all.Find(j => j.Then.AsSpan().SequenceEqual(letters.ToArray().AsSpan(1))) is { Then: not null } found ? found.Made : null;
    }

    public bool Has(string symbol) => GlyphOf(symbol) is { } glyph && _symbols.ContainsKey(glyph);

    /// <summary>The outlines of a symbol with their colors, the lowest first; null when there is no such symbol here.</summary>
    public List<(Geometry Way, Brush Fill)>? Layers(string symbol)
    {
        if (GlyphOf(symbol) is not { } glyph || !_symbols.TryGetValue(glyph, out var made)) return null;
        var all = new List<(Geometry, Brush)>();
        foreach (var (outline, color) in _layers.AsSpan(made.First, made.Count))
        {
            var way = _face.GetGlyphOutline(outline, Em, Em);
            if (way.IsEmpty()) continue;
            all.Add((way, color < _colors.Length ? _colors[color] : Brushes.Black));
        }
        return all.Count > 0 ? all : null;
    }
}
