namespace OpenNetPdf;

public enum PdfTextRegionSelection { Intersects = 0, Contained = 1 }

/// <summary>Finite limits for selection over an existing detached layout.</summary>
public sealed class PdfTextRegionOptions
{
    public PdfTextRegionSelection Selection { get; init; } = PdfTextRegionSelection.Intersects;
    public int MaxFragments { get; init; } = 200_000;
    public int MaxGlyphs { get; init; } = 100_000;
    public int MaxTextCodeUnits { get; init; } = 1_048_576;
    public long MaxWork { get; init; } = 10_000_000;
    public long MaxAccountedStorageBytes { get; init; } = 16_777_216;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>Whole source fragments selected by metric bounds, not painted ink.</summary>
public sealed class PdfTextRegion
{
    public PdfTextLayout Source { get; }
    public PdfPageBox Region { get; }
    public PdfTextRegionSelection Selection { get; }
    public string Text { get; }
    public IReadOnlyList<int> FragmentIndices { get; }
    public IReadOnlyList<PdfTextSourceSpan> SourceSpans { get; }
    public IReadOnlyList<int> GlyphIndices { get; }
    public IReadOnlyList<PdfTextQuad> MetricQuads { get; }
    public IReadOnlyList<int> PartialFragmentIndices { get; }
    public IReadOnlyList<int> UnlocatedOrDegenerateFragmentIndices { get; }
    public PdfPageBox? Bounds { get; }

    internal PdfTextRegion(PdfTextLayout source, PdfPageBox region,
        PdfTextRegionSelection selection, string text, int[] fragments,
        PdfTextSourceSpan[] spans, int[] glyphs, PdfTextQuad[] quads,
        int[] partial, int[] excluded, PdfPageBox? bounds)
    {
        Source = source; Region = region; Selection = selection; Text = text;
        FragmentIndices = Array.AsReadOnly(fragments); SourceSpans = Array.AsReadOnly(spans);
        GlyphIndices = Array.AsReadOnly(glyphs); MetricQuads = Array.AsReadOnly(quads);
        PartialFragmentIndices = Array.AsReadOnly(partial);
        UnlocatedOrDegenerateFragmentIndices = Array.AsReadOnly(excluded); Bounds = bounds;
    }
}
