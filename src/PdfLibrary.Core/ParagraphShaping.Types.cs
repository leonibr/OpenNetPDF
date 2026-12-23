namespace PdfLibrary;

internal enum ParagraphShapingProfile { Latin, Arabic, Japanese, ChineseSimplified, Korean }

// Borrowed, already validated static-glyf programs. The builder owns the bytes and
// validates rights, handle ownership and font metadata before entering this seam.
internal readonly record struct ParagraphShapingFont(int FontIndex, byte[] Program,
    int UnitsPerEm, decimal Ascent, decimal Descent);
internal readonly record struct ParagraphShapingStyle(int Utf16Start, int Utf16Length,
    int FontDescriptorIndex, ParagraphShapingProfile Profile, int[]? FallbackIndices = null,bool? Kerning=null);
internal sealed record ParagraphShapingSettings
{
    internal Action? ObserveFontTrial { get; init; }
    internal ParagraphBidiDirection Direction { get; init; }
    internal bool StandardLigatures { get; init; } = true;
    internal bool Kerning { get; init; } = true;
    internal ReadOnlyMemory<int> LigatureBoundaries {get;init;}
    internal int MaxInputCodeUnits { get; init; } = 4096;
    internal int MaxSpans { get; init; } = 256;
    internal int MaxLines { get; init; } = 256;
    internal int MaxRuns { get; init; } = 512;
    internal int MaxFontTrials { get; init; } = 4096;
    internal int MaxOutputGlyphs { get; init; } = 8192;
    internal long MaxWork { get; init; } = 10_000_000;
    internal long MaxStorage { get; init; } = 16_777_216;
}
internal readonly record struct ParagraphShapingGlyph(int FontIndex, ushort GlyphId,
    int Utf16Start, int Utf16Length, byte Level, decimal X, decimal Y,
    decimal XAdvance, decimal YAdvance);
internal readonly record struct ParagraphShapingRun(int Utf16Start, int Utf16Length,
    int LineIndex, byte Level, ParagraphShapingProfile Profile, int FontIndex,
    int FirstGlyph, int GlyphCount, decimal X, decimal Advance,
    int FontCandidateIndex, PdfParagraphFontSelectionReason SelectionReason);
internal readonly record struct ParagraphShapingLine(int Utf16Start, int Utf16Length,
    byte BaseLevel, int FirstVisualRun, int RunCount, decimal Advance, decimal Ascent, decimal Descent);

// All capacities stay charged until the integrator has copied/transferred the
// result under its own reservation or disposed it. Arrays never escape mutable.
internal sealed class ParagraphShapingResult : IDisposable
{
    private ParagraphShapingGlyph[]? glyphs;
    private ParagraphShapingRun[]? runs;
    private ParagraphShapingLine[]? lines;
    private int[]? starts, visual;
    private byte[]? levels;
    private Action<long>? release;
    private readonly long storage;
    private readonly int glyphCount, runCount;
    internal ParagraphShapingResult(ParagraphShapingGlyph[] glyphs, int glyphCount,
        ParagraphShapingRun[] runs, int runCount, ParagraphShapingLine[] lines,
        int[] starts, byte[] levels, int[] visual, long storage, Action<long> release)
    {
        this.glyphs = glyphs; this.glyphCount = glyphCount; this.runs = runs; this.runCount = runCount;
        this.lines = lines; this.starts = starts; this.levels = levels; this.visual = visual;
        this.storage = storage; this.release = release;
    }
    private void Guard() { if (glyphs is null) throw new ObjectDisposedException(nameof(ParagraphShapingResult)); }
    internal ReadOnlySpan<ParagraphShapingGlyph> Glyphs { get { Guard(); return glyphs.AsSpan(0, glyphCount); } }
    internal ReadOnlySpan<ParagraphShapingRun> Runs { get { Guard(); return runs.AsSpan(0, runCount); } }
    internal ReadOnlySpan<ParagraphShapingLine> Lines { get { Guard(); return lines; } }
    internal ReadOnlySpan<int> ScalarUtf16Starts { get { Guard(); return starts; } }
    internal ReadOnlySpan<byte> ResolvedLevels { get { Guard(); return levels; } }
    internal ReadOnlySpan<int> VisualRunIndices { get { Guard(); return visual.AsSpan(0, runCount); } }
    public void Dispose()
    {
        if (glyphs is null) return;
        glyphs = null; runs = null; lines = null; starts = null; levels = null; visual = null;
        var callback = release; release = null; callback!(storage);
    }
}
