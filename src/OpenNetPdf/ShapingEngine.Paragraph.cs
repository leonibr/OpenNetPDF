namespace OpenNetPdf;

internal sealed partial class ShapingEngine
{
    private void ParagraphAdmission(int scalar, bool control, out bool mark)
        => ParagraphAdmission(scalar, control, options.ParagraphProfile, Charge, out mark);

    // This font-independent pass happens before any candidate trial. Unsupported
    // text/profile or orphan marks must never be hidden by font fallback.
    internal static void ValidateParagraphInput(string text, ParagraphShapingProfile profile,
        bool rightToLeft, Action<long> work, Action checkpoint)
    {
        bool hasBase = false;
        for (int at = 0; at < text.Length;)
        {
            work(1); checkpoint();
            int scalar = char.IsHighSurrogate(text[at]) ? char.ConvertToUtf32(text[at], text[at + 1]) : text[at];
            at += scalar > 0xFFFF ? 2 : 1;
            bool control = ParagraphShaping.Nonpainting(scalar);
            ParagraphAdmission(scalar, control, profile, work, out bool mark);
            if (!control && rightToLeft)
            {
                int mirror = ParagraphBidi.MirroredScalar(scalar, 1, work);
                if (mirror != scalar) ParagraphAdmission(mirror, false, profile, work, out _);
            }
            if (mark && !hasBase) throw Unsupported();
            if (!mark && !control) hasBase = scalar is not (0x20 or 0xA0 or 0x60C or 0x61B or 0x61F);
        }
    }

    private static void ParagraphAdmission(int scalar, bool control, ParagraphShapingProfile profile,
        Action<long> work, out bool mark)
    {
        mark = false;
        if (control) return;
        var category = ParagraphUnicode.Category(scalar, work);
        mark = category is ParagraphUnicodeCategory.NonspacingMark or ParagraphUnicodeCategory.SpacingCombiningMark or ParagraphUnicodeCategory.EnclosingMark;
        switch (profile)
        {
            case ParagraphShapingProfile.Latin:
                if (LatinScalar(scalar)) return;
                break;
            case ParagraphShapingProfile.Arabic:
                if (ArabicAdmission(scalar, work, out mark) || scalar is >= 0x20 and <= 0x40 or >= 0x5B and <= 0x60 or >= 0x7B and <= 0x7E or >= 0x660 and <= 0x669 or >= 0x6F0 and <= 0x6F9 or 0x60C or 0x61B or 0x61F or 0x640) return;
                break;
            default:
                var script = ParagraphUnicode.ScriptExtensions(scalar, work);
                if ((script & ParagraphUnicodeScripts.Han) != 0) return;
                if (profile == ParagraphShapingProfile.Japanese &&
                    (script & (ParagraphUnicodeScripts.Hiragana | ParagraphUnicodeScripts.Katakana)) != 0) return;
                if (profile == ParagraphShapingProfile.Korean &&
                    scalar is >= 0xAC00 and <= 0xD7A3 or >= 0x3130 and <= 0x318F) return;
                bool range = scalar is >= 0x20 and <= 0x40 or >= 0x5B and <= 0x60 or >= 0x7B and <= 0x7E or
                    >= 0x2000 and <= 0x206F or >= 0x3000 and <= 0x303F or >= 0xFF01 and <= 0xFF60 or >= 0xFFE0 and <= 0xFFE6;
                bool punctuation = category is >= ParagraphUnicodeCategory.ConnectorPunctuation and <= ParagraphUnicodeCategory.OtherSymbol ||
                    category is ParagraphUnicodeCategory.SpaceSeparator or ParagraphUnicodeCategory.LineSeparator or ParagraphUnicodeCategory.ParagraphSeparator;
                if (range && (punctuation || scalar is >= 0x30 and <= 0x39)) return;
                break;
        }
        throw Unsupported();
    }

    private static bool LatinScalar(int scalar) => scalar is
        >= 0x20 and <= 0x7E or >= 0xA0 and <= 0x24F or >= 0x300 and <= 0x36F
        or >= 0x1E00 and <= 0x1EFF or >= 0xFB00 and <= 0xFB06
        or >= 0x2010 and <= 0x2015 or >= 0x2018 and <= 0x201F
        or >= 0x2020 and <= 0x2022 or 0x2026 or 0x2030 or 0x2032 or 0x2033 or 0x2039 or 0x203A
        or 0x20AC or 0x2122 or 0x2212;
}
