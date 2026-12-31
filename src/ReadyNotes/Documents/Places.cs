using System.Windows.Documents;

namespace ReadyNotes.Documents;

/// <summary>Places in a paragraph, counted in characters from its start. A line break or a picture counts as one, so the count is the same however the text is cut into pieces.</summary>
public static class Places
{
    public static IEnumerable<Inline> Flat(IEnumerable<Inline> inlines)
    {
        foreach (var i in inlines)
            if (i is Span s) foreach (var inner in Flat(s.Inlines)) yield return inner;
            else yield return i;
    }

    public static IEnumerable<Paragraph> Paragraphs(IEnumerable<Block> blocks)
    {
        foreach (var b in blocks)
            switch (b)
            {
                case Paragraph p: yield return p; break;
                case Section s: foreach (var p in Paragraphs(s.Blocks)) yield return p; break;
                case List l: foreach (var p in l.ListItems.SelectMany(i => Paragraphs(i.Blocks))) yield return p; break;
                case Table t: foreach (var p in t.RowGroups.SelectMany(g => g.Rows).SelectMany(r => r.Cells).SelectMany(c => Paragraphs(c.Blocks))) yield return p; break;
            }
    }

    /// <summary>The blocks that hold picture spaces, in a note's document as in the one for paper.</summary>
    public static IEnumerable<BlockUIContainer> Spaces(IEnumerable<Block> blocks)
    {
        foreach (var b in blocks)
            switch (b)
            {
                case BlockUIContainer c: yield return c; break;
                case Section s: foreach (var c in Spaces(s.Blocks)) yield return c; break;
                case List l: foreach (var c in l.ListItems.SelectMany(i => Spaces(i.Blocks))) yield return c; break;
                case Table t: foreach (var c in t.RowGroups.SelectMany(g => g.Rows).SelectMany(r => r.Cells).SelectMany(c => Spaces(c.Blocks))) yield return c; break;
            }
    }

    private static int LengthOf(Inline i) => i is Run r ? r.ContentStart.GetOffsetToPosition(r.ContentEnd) : 1;

    public static int LengthOf(Paragraph p) => Flat(p.Inlines).Sum(LengthOf);

    public static int OffsetOf(Paragraph p, TextPointer place)
    {
        int n = 0;
        foreach (var i in Flat(p.Inlines))
        {
            if (place.CompareTo(i.ElementStart) <= 0) break;
            if (i is Run r && place.CompareTo(r.ContentEnd) < 0) return n + Math.Max(0, r.ContentStart.GetOffsetToPosition(place));
            n += LengthOf(i);
        }
        return n;
    }

    /// <summary>The place that many characters into the paragraph, or its end when it is shorter.</summary>
    public static TextPointer At(Paragraph p, int offset)
    {
        foreach (var i in Flat(p.Inlines))
        {
            int length = LengthOf(i);
            if (i is Run r ? offset < length : offset <= 0) return i is Run ? ((Run)i).ContentStart.GetPositionAtOffset(Math.Max(0, offset), LogicalDirection.Forward)! : i.ElementStart;
            offset -= length;
        }
        return p.ContentEnd;
    }
}
