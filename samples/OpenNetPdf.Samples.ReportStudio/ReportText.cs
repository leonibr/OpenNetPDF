namespace OpenNetPdf.Samples.Reporting;

internal static class ReportText
{
    internal static bool IsPrintable(int value) => value is >= 32 and <= 126
        or >= 0xA0 and <= 0x24F and not 0xAD or >= 0x1E00 and <= 0x1EFF
        or >= 0x2010 and <= 0x2015 or >= 0x2018 and <= 0x201F
        or >= 0x2020 and <= 0x2022 or 0x2026 or 0x2030 or 0x2032 or 0x2033 or 0x2039 or 0x203A
        or 0x20AC or 0x2122 or 0x2212;

    internal static readonly int[] Extended = Enumerable.Range(0xA0, 0x2212 - 0xA0 + 1)
        .Where(IsPrintable).ToArray();

    internal static readonly PdfShapingOptions Shaping = new()
    {
        Script = PdfShapingScript.Latin,
        Direction = PdfShapingDirection.LeftToRight,
        Kerning = false,
        StandardLigatures = false
    };
}
