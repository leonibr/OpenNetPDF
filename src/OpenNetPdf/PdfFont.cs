namespace OpenNetPdf;

public sealed class PdfFont
{
    internal readonly PdfDocumentBuilder Owner;
    internal readonly int Length;
    internal PdfDocumentBuilder.FontMetrics? Metrics;
    internal UnicodeTrueTypeValidationResult? Unicode;
    internal PdfFontOptions Options = new();
    private byte[]? program;
    internal PdfFont(PdfDocumentBuilder owner, byte[] program, int length) { Owner = owner; this.program = program; Length = length; }
    internal ReadOnlySpan<byte> Program => program ?? throw new ObjectDisposedException(nameof(PdfFont));
    internal byte[] ProgramBytes => program ?? throw new ObjectDisposedException(nameof(PdfFont));
    internal void Release() { program = null; Metrics = null; Unicode?.Dispose(); Unicode = null; }
}

public enum PdfFontEmbeddingMode { Full = 0, Subset = 1 }

public sealed class PdfFontOptions
{
    public bool LeaveOpen { get; init; } = true;
    public long MaxInputBytes { get; init; } = 4_194_304;
    public int MaxTables { get; init; } = 256;
    public int MaxGlyphs { get; init; } = 65_535;
    public int MaxCffIndexEntries { get; init; } = 65_535;
    public int MaxCffGlyphNameBytes { get; init; } = 127;
    public long MaxCffStepsPerGlyph { get; init; } = 1_000_000;
    public PdfFontEmbeddingMode EmbeddingMode { get; init; } = PdfFontEmbeddingMode.Full;
    public long MaxSubsetBytes { get; init; } = 4_194_304;
    public int MaxSubsetDepth { get; init; } = 64;
    public long MaxSubsetEdges { get; init; } = 1_000_000;
}

public sealed class PdfFontCollectionOptions
{
    public long MaxInputBytes { get; init; } = 16_777_216;
    public int MaxFaces { get; init; } = 32;
    public PdfFontOptions FontOptions { get; init; } = new();
}
