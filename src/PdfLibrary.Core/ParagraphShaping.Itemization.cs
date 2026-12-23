namespace PdfLibrary;

internal sealed partial class ParagraphShaping
{
    private void ValidateBoundary(int boundary, ParagraphBidiResult bidi, ReadOnlySpan<bool> graphemes, bool softEndpoint = false)
    {
        Charge(1);
        if (!graphemes[boundary]) throw new ArgumentException("A boundary splits an extended grapheme cluster.");
        if (boundary == 0 || boundary == bidi.Scalars.Length) return;
        int left = boundary - 1, right = boundary;
        while (left >= 0 && ShapingUnicode.JoiningType(bidi.Scalars[left], Charge) == ShapingJoiningType.Transparent)
        { Charge(1); left--; }
        while (right < bidi.Scalars.Length && ShapingUnicode.JoiningType(bidi.Scalars[right], Charge) == ShapingJoiningType.Transparent)
        { Charge(1); right++; }
        if (left < 0 || right == bidi.Scalars.Length) return;
        var a = ShapingUnicode.JoiningType(bidi.Scalars[left], Charge);
        var b = ShapingUnicode.JoiningType(bidi.Scalars[right], Charge);
        if (a is ShapingJoiningType.LeftJoining or ShapingJoiningType.DualJoining or ShapingJoiningType.JoinCausing &&
            b is ShapingJoiningType.RightJoining or ShapingJoiningType.DualJoining or ShapingJoiningType.JoinCausing)
        {
            if (softEndpoint) throw new PdfParagraphLineBreakException(bidi.ScalarUtf16Starts[boundary], PdfParagraphLineBreakFailure.JoiningContext);
            throw new ArgumentException("A boundary splits connecting Arabic context.");
        }
    }

    private void Itemize(ParagraphBidiResult bidi, ReadOnlySpan<ParagraphShapingStyle> styles,
        ReadOnlySpan<int> scalarStyles, ReadOnlySpan<byte> levels, Span<uint> scripts)
    {
        for (int i = 0; i < scripts.Length; i++)
        {
            Charge(1); int scalar = bidi.Scalars[i];
            if (Nonpainting(scalar)) continue;
            var profile = styles[scalarStyles[i]].Profile;
            var script = ParagraphUnicode.Script(scalar, Charge);
            if (script is ParagraphUnicodeScripts.Common or ParagraphUnicodeScripts.Inherited)
            {
                // Context resolves these in a separate pass. Repertoire admission
                // remains independent, so unsupported letters never become Latin.
                continue;
            }
            uint tag = script switch
            {
                ParagraphUnicodeScripts.Latin when profile == ParagraphShapingProfile.Latin => 0x6C61746E,
                ParagraphUnicodeScripts.Arabic when profile == ParagraphShapingProfile.Arabic => 0x61726162,
                ParagraphUnicodeScripts.Han when profile is ParagraphShapingProfile.Japanese or ParagraphShapingProfile.ChineseSimplified or ParagraphShapingProfile.Korean => 0x68616E69,
                ParagraphUnicodeScripts.Hiragana or ParagraphUnicodeScripts.Katakana when profile == ParagraphShapingProfile.Japanese => 0x6B616E61,
                ParagraphUnicodeScripts.Hangul when profile == ParagraphShapingProfile.Korean && scalar is >= 0xAC00 and <= 0xD7A3 or >= 0x3130 and <= 0x318F => 0x68616E67,
                _ => 0
            };
            if (tag == 0) throw Unsupported(); scripts[i] = tag;
        }
        for (int i = 0; i < scripts.Length; i++)
        {
            Charge(1); if (scripts[i] != 0) continue;
            var profile = styles[scalarStyles[i]].Profile;
            var ext = ParagraphUnicode.ScriptExtensions(bidi.Scalars[i], Charge);
            uint selected = 0;
            for (int j = i - 1; j >= 0 && scalarStyles[j] == scalarStyles[i] && levels[j] == levels[i]; j--)
            {
                Charge(1); if (ParagraphBidi.HardSeparator(bidi.Scalars[j])) break;
                if (scripts[j] != 0 && Compatible(ext, scripts[j])) { selected = scripts[j]; break; }
            }
            if (selected == 0)
                for (int j = i + 1; j < scripts.Length && scalarStyles[j] == scalarStyles[i] && levels[j] == levels[i]; j++)
                {
                    Charge(1); if (ParagraphBidi.HardSeparator(bidi.Scalars[j])) break;
                    if (scripts[j] != 0 && Compatible(ext, scripts[j])) { selected = scripts[j]; break; }
                }
            scripts[i] = selected != 0 ? selected : profile switch
            {
                ParagraphShapingProfile.Latin => 0x6C61746Eu,
                ParagraphShapingProfile.Arabic => 0x61726162u,
                ParagraphShapingProfile.Korean => 0x68616E67u,
                _ => 0x68616E69u
            };
        }
    }
    private static bool Compatible(ParagraphUnicodeScripts extensions, uint script)
    {
        if ((extensions & (ParagraphUnicodeScripts.Common | ParagraphUnicodeScripts.Inherited)) != 0) return true;
        return (extensions & (script switch
        {
            0x6C61746E => ParagraphUnicodeScripts.Latin,
            0x61726162 => ParagraphUnicodeScripts.Arabic,
            0x68616E69 => ParagraphUnicodeScripts.Han,
            0x6B616E61 => ParagraphUnicodeScripts.Hiragana | ParagraphUnicodeScripts.Katakana,
            0x68616E67 => ParagraphUnicodeScripts.Hangul,
            _ => ParagraphUnicodeScripts.Unknown
        })) != 0;
    }
    internal static bool Nonpainting(int scalar) => ParagraphBidi.HardSeparator(scalar) || scalar is
        0x061C or 0x200C or 0x200D or 0x200E or 0x200F or 0x202A or 0x202B or 0x202C or 0x202D or 0x202E or
        0x2066 or 0x2067 or 0x2068 or 0x2069;
}
