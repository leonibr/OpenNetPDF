// Pinned Unicode 17.0.0 property data; see ParagraphUnicode.LICENSE.txt.
namespace PdfLibrary;

internal enum ParagraphBidiClass : byte
{
    L, R, AL, EN, ES, ET, AN, CS, NSM, BN, B, S, WS, ON,
    LRE, LRO, RLE, RLO, PDF, LRI, RLI, FSI, PDI
}

[Flags]
internal enum ParagraphUnicodeScripts
{
    Unknown = 0, Common = 1, Inherited = 2, Latin = 4, Arabic = 8,
    Han = 16, Hiragana = 32, Katakana = 64, Hangul = 128, Other = 256
}

internal enum ParagraphGraphemeClass : byte
{
    Other, CR, LF, Control, Extend, Regional_Indicator, Prepend, SpacingMark,
    L, V, T, LV, LVT, ZWJ
}

internal enum ParagraphConjunctClass : byte { None, Consonant, Extend, Linker }

internal enum ParagraphUnicodeCategory : byte
{
    Unassigned, UppercaseLetter, LowercaseLetter, TitlecaseLetter, ModifierLetter,
    OtherLetter, NonspacingMark, SpacingCombiningMark, EnclosingMark,
    DecimalDigitNumber, LetterNumber, OtherNumber, SpaceSeparator, LineSeparator,
    ParagraphSeparator, Control, Format, Surrogate, PrivateUse,
    ConnectorPunctuation, DashPunctuation, OpenPunctuation, ClosePunctuation,
    InitialQuotePunctuation, FinalQuotePunctuation, OtherPunctuation,
    MathSymbol, CurrencySymbol, ModifierSymbol, OtherSymbol
}

internal readonly record struct ParagraphUnicodeBracket(int PairedScalar, bool Opening);

internal static partial class ParagraphUnicode
{
    internal const string Version = "17.0.0";

    internal static ParagraphBidiClass BidiClass(int scalar, Action<long> charge)
        => (ParagraphBidiClass)Lookup(scalar, BidiRanges, charge);

    internal static ParagraphUnicodeScripts Script(int scalar, Action<long> charge)
        => (ParagraphUnicodeScripts)Lookup(scalar, ScriptRanges, charge);

    // Other marks every nonselected script, including such members of an
    // extension set. Membership never by itself grants shaping support.
    internal static ParagraphUnicodeScripts ScriptExtensions(int scalar, Action<long> charge)
    {
        var value = Lookup(scalar, ScriptExtensionRanges, charge);
        return value == 0 ? Script(scalar, charge) : (ParagraphUnicodeScripts)value;
    }

    internal static ParagraphGraphemeClass GraphemeClass(int scalar, Action<long> charge)
        => (ParagraphGraphemeClass)Lookup(scalar, GraphemeRanges, charge);

    internal static ParagraphConjunctClass ConjunctClass(int scalar, Action<long> charge)
        => (ParagraphConjunctClass)Lookup(scalar, ConjunctRanges, charge);

    internal static ParagraphUnicodeCategory Category(int scalar, Action<long> charge)
        => (ParagraphUnicodeCategory)Lookup(scalar, CategoryRanges, charge);

    internal static bool ExtendedPictographic(int scalar, Action<long> charge)
        => Lookup(scalar, PictographicRanges, charge) != 0;

    internal static bool IsMirrored(int scalar, Action<long> charge)
        => Lookup(scalar, MirroredRanges, charge) != 0;

    // Null differs from a character with Bidi_Mirrored=No: callers must apply
    // the selected missing-mirror policy, rather than invent an outline flip.
    internal static int? Mirror(int scalar, Action<long> charge)
    {
        var mapped = Lookup(scalar, MirrorRanges, charge, -1);
        return mapped < 0 ? null : mapped;
    }

    internal static ParagraphUnicodeBracket? Bracket(int scalar, Action<long> charge)
    {
        var packed = Lookup(scalar, BracketRanges, charge);
        return packed == 0 ? null : new(packed & 0x1FFFFF, (packed >> 21) == 1);
    }

    // Immutable primitive data requires no per-lookup table construction. Charge
    // each bounded search step through the owner's existing work/checkpoint path.
    private static int Lookup(int scalar, ReadOnlySpan<int> ranges, Action<long> charge, int missing = 0)
    {
        ArgumentNullException.ThrowIfNull(charge);
        charge(1);
        if ((uint)scalar > 0x10FFFFu || scalar is >= 0xD800 and <= 0xDFFF)
            throw new ArgumentOutOfRangeException(nameof(scalar));
        var low = 0; var high = ranges.Length / 3 - 1;
        while (low <= high)
        {
            charge(3);
            var middle = low + (high - low) / 2;
            var offset = middle * 3;
            if (scalar < ranges[offset]) high = middle - 1;
            else if (scalar > ranges[offset + 1]) low = middle + 1;
            else return ranges[offset + 2];
        }
        return missing;
    }
}
