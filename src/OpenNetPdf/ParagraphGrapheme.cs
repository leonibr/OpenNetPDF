using G = OpenNetPdf.ParagraphGraphemeClass;
using C = OpenNetPdf.ParagraphConjunctClass;

namespace OpenNetPdf;

// Unicode17 extended grapheme rules, UAX29 revision47, GB1..GB999:
// https://www.unicode.org/reports/tr29/tr29-47.html#Grapheme_Cluster_Boundary_Rules
// Property data and distribution notice: ParagraphUnicode*.cs/.LICENSE.txt.
internal static class ParagraphGrapheme
{
    // Boundary i precedes scalar i; the final entry follows the last scalar.
    // Caller admits both spans and maps scalar boundaries back to original UTF16.
    // Work must use the shared operation/lifetime budget and its checkpoints.
    internal static void GetBoundaries(ReadOnlySpan<int> scalars, Span<bool> boundaries,
        Action<long> work, Action checkpoint)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(checkpoint);
        checkpoint(); work(4);
        if ((long)boundaries.Length != (long)scalars.Length + 1)
            throw new ArgumentException("One boundary entry per scalar plus the end is required.", nameof(boundaries));

        boundaries[0] = true;
        var previous = G.Other;
        var regionalOdd = false;
        var pictographicExtendSuffix = false;
        var previousZwjAfterPictographic = false;
        var consonantSuffix = false;
        var linkerInSuffix = false;

        for (var i = 0; i < scalars.Length; i++)
        {
            // Covers the bounded rule/state comparisons and writes below;
            // each property lookup additionally charges its own search steps.
            work(48);
            var current = ParagraphUnicode.GraphemeClass(scalars[i], work);
            var conjunct = ParagraphUnicode.ConjunctClass(scalars[i], work);
            var pictographic = ParagraphUnicode.ExtendedPictographic(scalars[i], work);
            if (i != 0)
                boundaries[i] = Break(previous, current, conjunct,
                    consonantSuffix && linkerInSuffix, previousZwjAfterPictographic,
                    pictographic, regionalOdd);

            var currentZwjAfterPictographic = current == G.ZWJ && pictographicExtendSuffix;
            pictographicExtendSuffix = pictographic || current == G.Extend && pictographicExtendSuffix;
            previousZwjAfterPictographic = currentZwjAfterPictographic;

            if (conjunct == C.Consonant)
            {
                consonantSuffix = true;
                linkerInSuffix = false;
            }
            else if (conjunct is C.Extend or C.Linker)
            {
                if (consonantSuffix && conjunct == C.Linker) linkerInSuffix = true;
            }
            else
            {
                consonantSuffix = false;
                linkerInSuffix = false;
            }

            regionalOdd = current == G.Regional_Indicator
                && (previous != G.Regional_Indicator || !regionalOdd);
            previous = current;
        }
        work(1); boundaries[scalars.Length] = true;
        checkpoint();
    }

    private static bool Break(G left, G right, C conjunct, bool linkedConsonant,
        bool zwjAfterPictographic, bool pictographic, bool regionalOdd)
    {
        if (left == G.CR && right == G.LF) return false; // GB3
        if (left is G.Control or G.CR or G.LF) return true; // GB4
        if (right is G.Control or G.CR or G.LF) return true; // GB5
        if (left == G.L && (right is G.L or G.V or G.LV or G.LVT)) return false; // GB6
        if ((left is G.LV or G.V) && (right is G.V or G.T)) return false; // GB7
        if ((left is G.LVT or G.T) && right == G.T) return false; // GB8
        if (right is G.Extend or G.ZWJ) return false; // GB9
        if (right == G.SpacingMark) return false; // GB9a
        if (left == G.Prepend) return false; // GB9b
        if (conjunct == C.Consonant && linkedConsonant) return false; // GB9c
        if (left == G.ZWJ && zwjAfterPictographic && pictographic) return false; // GB11
        if (left == G.Regional_Indicator && right == G.Regional_Indicator && regionalOdd) return false; // GB12/13
        return true; // GB999
    }
}
