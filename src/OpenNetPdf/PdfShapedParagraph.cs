namespace OpenNetPdf;

public enum PdfParagraphBaseDirection { LeftToRight = 0, RightToLeft = 1, FirstStrong = 2 }
public enum PdfParagraphTextProfile
{ Latin = 0, Arabic = 1, Japanese = 2, ChineseSimplified = 3, Korean = 4 }
public enum PdfParagraphFontSelectionReason
{ Primary = 0, PrimaryMissingGlyph = 1, PrimaryUnsupportedShaping = 2 }

public sealed class PdfParagraphFontSpan
{
    public required int Utf16Start { get; init; }
    public required int Utf16Length { get; init; }
    public required PdfFont Font { get; init; }
    public required PdfParagraphTextProfile Profile { get; init; }
    public IReadOnlyList<PdfFont> FallbackFonts { get; init; } = Array.Empty<PdfFont>();
}

public sealed class PdfParagraphShapingOptions
{
    public PdfParagraphBaseDirection BaseDirection { get; init; } = PdfParagraphBaseDirection.LeftToRight;
    public IReadOnlyList<int>? LineEnds { get; init; }
    public bool StandardLigatures { get; init; } = true;
    public bool Kerning { get; init; } = true;
    public int MaxFontSpans { get; init; } = 256;
    public int MaxLines { get; init; } = 256;
    public int MaxRuns { get; init; } = 512;
    public int MaxFontTrials { get; init; } = 4096;
    public int MaxOutputGlyphs { get; init; } = 8192;
    public long MaxWork { get; init; } = 10_000_000;
    public long MaxAccountedStorageBytes { get; init; } = 16_777_216;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>A glyph's final origin and advances in 1000 em units relative to its line baseline.</summary>
public readonly record struct PdfParagraphGlyph(PdfFont Font, ushort GlyphId,
    int Utf16Start, int Utf16Length, byte ResolvedLevel, decimal X, decimal Y,
    decimal XAdvance, decimal YAdvance);
public readonly record struct PdfParagraphRun(int Utf16Start, int Utf16Length,
    int LineIndex, byte ResolvedLevel, PdfParagraphTextProfile Profile, PdfFont Font,
    int FontCandidateIndex, PdfParagraphFontSelectionReason SelectionReason,
    int FirstGlyph, int GlyphCount, decimal X, decimal Advance);
public readonly record struct PdfShapedParagraphLine(int Utf16Start, int Utf16Length,
    byte BaseLevel, int FirstVisualRun, int RunCount, decimal Advance,
    decimal Ascent, decimal Descent);
public readonly record struct PdfShapedParagraphMeasurement(decimal Width,
    decimal Height, decimal Ascent, decimal Descent, int LineCount);

/// <summary>Owned logical and visual paragraph data with immutable, lifetime-bound views.</summary>
public sealed class PdfShapedParagraph : IDisposable
{
    private readonly ShapedResultLifetime lifetime;
    private string? logicalText;
    private readonly ShapedResultList<PdfShapedParagraphLine> lines;
    private readonly ShapedResultList<PdfParagraphRun> runs;
    private readonly ShapedResultList<PdfParagraphGlyph> glyphs;
    private readonly ShapedResultList<int> scalarUtf16Starts;
    private readonly ShapedResultList<byte> resolvedLevels;
    private readonly ShapedResultList<int> visualRunIndices;

    // All arrays are exclusively transferred, already admitted snapshots. Runs
    // remain in logical source order; visualRunIndices describes display order.
    internal PdfShapedParagraph(PdfDocumentBuilder owner, string logicalText,
        PdfShapedParagraphLine[] lines, PdfParagraphRun[] runs, PdfParagraphGlyph[] glyphs,
        int[] scalarUtf16Starts, byte[] resolvedLevels, int[] visualRunIndices,
        Action<long> release, long storage)
    {
        lifetime = new(owner, nameof(PdfShapedParagraph), release, storage);
        this.logicalText = logicalText;
        this.lines = new(lifetime, lines); this.runs = new(lifetime, runs);
        this.glyphs = new(lifetime, glyphs); this.scalarUtf16Starts = new(lifetime, scalarUtf16Starts);
        this.resolvedLevels = new(lifetime, resolvedLevels);
        this.visualRunIndices = new(lifetime, visualRunIndices);
    }

    public string LogicalText { get { EnsureAlive(); return logicalText!; } }
    public IReadOnlyList<PdfShapedParagraphLine> Lines { get { EnsureAlive(); return lines; } }
    public IReadOnlyList<PdfParagraphRun> Runs { get { EnsureAlive(); return runs; } }
    public IReadOnlyList<PdfParagraphGlyph> Glyphs { get { EnsureAlive(); return glyphs; } }
    public IReadOnlyList<int> ScalarUtf16Starts { get { EnsureAlive(); return scalarUtf16Starts; } }
    public IReadOnlyList<byte> ResolvedLevels { get { EnsureAlive(); return resolvedLevels; } }
    public IReadOnlyList<int> VisualRunIndices { get { EnsureAlive(); return visualRunIndices; } }

    internal PdfDocumentBuilder Owner { get { EnsureAlive(); return lifetime.Owner; } }
    internal ReadOnlySpan<PdfShapedParagraphLine> LineSpan => lines.Span;
    internal ReadOnlySpan<PdfParagraphRun> RunSpan => runs.Span;
    internal ReadOnlySpan<PdfParagraphGlyph> GlyphSpan => glyphs.Span;
    internal ReadOnlySpan<int> ScalarUtf16StartSpan => scalarUtf16Starts.Span;
    internal ReadOnlySpan<byte> ResolvedLevelSpan => resolvedLevels.Span;
    internal ReadOnlySpan<int> VisualRunIndexSpan => visualRunIndices.Span;
    internal void EnsureAlive() => lifetime.EnsureAlive();

    public void Dispose()
    {
        try { lifetime.Dispose(); }
        finally
        {
            logicalText = null;
            lines.Release(); runs.Release(); glyphs.Release();
            scalarUtf16Starts.Release(); resolvedLevels.Release(); visualRunIndices.Release();
        }
    }
}
