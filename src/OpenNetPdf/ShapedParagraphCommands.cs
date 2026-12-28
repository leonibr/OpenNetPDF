namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // Absolute page/group user-space origins, already scaled and range-admitted.
    // Every array/string is owned by the committed command, independently of result disposal.
    private readonly record struct ParagraphGlyphPaint(FontUse Use, string? ResourceKey,
        ushort GlyphId, int Utf16Start, int Utf16Length, decimal X, decimal Y);
    private sealed record ParagraphPaint(string LogicalText, ParagraphGlyphPaint[] Glyphs,
        FontUse[] Uses, decimal Size, long Storage, decimal[]? GlyphSizes = null,
        ParagraphGlyphMatrix[]? GlyphMatrices=null,int RenderMode=0,string? ActualTextOverride=null);
    private readonly record struct ParagraphGlyphMatrix(decimal A,decimal B,decimal C,decimal D);
    private int paragraphCommandCount;
    private static long ParagraphNativeCommands(ParagraphPaint paint) => paint.Glyphs.Length == 0 ? 2 : 11L + 3L * paint.Glyphs.Length;
}
