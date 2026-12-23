namespace PdfLibrary;

/// <summary>Bounds the selected Unicode-scalar regular-expression profile.</summary>
public sealed class PdfTextPatternOptions
{
    public int MaxPatternCodeUnits { get; init; } = 4096;
    public int MaxPatternDepth { get; init; } = 64;
    public int MaxAutomatonStates { get; init; } = 16_384;
    public int MaxTextCodeUnits { get; init; } = 1_048_576;
    public int MaxGlyphs { get; init; } = 100_000;
    public int MaxMatches { get; init; } = 10_000;
    public long MaxWork { get; init; } = 10_000_000;
    public long MaxAccountedStorageBytes { get; init; } = 33_554_432;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}

public sealed class PdfTextPatternResult
{
    public PdfPageText Source { get; }
    public string Pattern { get; }
    public string AlgorithmVersion => "bounded-regex-v1";
    public IReadOnlyList<PdfTextPatternMatch> Matches { get; }
    internal PdfTextPatternResult(PdfPageText source, string pattern, PdfTextPatternMatch[] matches)
    { Source = source; Pattern = pattern; Matches = Array.AsReadOnly(matches); }
}

public sealed class PdfTextPatternMatch
{
    public int Index { get; }
    public PdfTextSourceSpan SourceSpan { get; }
    public string Text { get; }
    public IReadOnlyList<int> GlyphIndices { get; }
    public IReadOnlyList<PdfTextQuad> MetricQuads { get; }
    public bool IsPartialFragment { get; }
    internal PdfTextPatternMatch(int index, PdfTextSourceSpan span, string text,
        int[] glyphs, PdfTextQuad[] quads, bool partial)
    {
        Index = index; SourceSpan = span; Text = text;
        GlyphIndices = Array.AsReadOnly(glyphs); MetricQuads = Array.AsReadOnly(quads);
        IsPartialFragment = partial;
    }
}
