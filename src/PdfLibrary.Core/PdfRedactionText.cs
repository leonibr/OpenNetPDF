namespace PdfLibrary;

// Owned operation-only text records. No parser, source or font callbacks escape.
internal sealed class PdfRedactionText
{
    internal byte[] Syntax = [];
    internal char[] Decoded = [];
    internal int Font;
    internal byte[] FontName = [];
    internal PdfRedactionSourceIdentity? FontSource;
    internal PdfRenderMatrix Before, After;
    internal bool Show, Position, FontSelection, ActualStart, ActualEnd, Quote;
    internal char[] Pending = [];
    internal int PendingCount;
    internal double[] Spacing = [];
    internal double? Leading;
}

internal readonly record struct PdfRedactionFontBinding(int Page,byte[] Name,PdfRedactionSourceIdentity? Source);

internal interface IPdfTextRedactionOperation : IPdfRedactionOperation
{
    long RemainingFontBytes { get; }
    void TextCodeUnits(long count);
    void Glyph();
    void FontBytes(long count);
}
