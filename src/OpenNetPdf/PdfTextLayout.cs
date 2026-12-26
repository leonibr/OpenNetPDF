namespace OpenNetPdf;

public readonly record struct PdfTextSourceSpan(int Utf16Start, int Utf16Length);

/// <summary>Source-linked geometry candidates; not recovered document semantics.</summary>
public sealed class PdfTextLayout
{
    public PdfPageText Source { get; }
    public PdfTextLayoutStage Stage { get; }
    public PdfTextLayoutCoordinateSpace CoordinateSpace { get; }
    public PdfPageInfo? PageInfo { get; }
    public string AlgorithmVersion => "geometry-v1";
    public bool IsHeuristic => true;
    public IReadOnlyList<PdfTextLayoutFragment> Fragments { get; }
    public IReadOnlyList<PdfTextWord> Words { get; }
    public IReadOnlyList<PdfTextLine> Lines { get; }
    public IReadOnlyList<PdfTextBlock> Blocks { get; }
    public IReadOnlyList<int> ReadingOrder { get; }
    public IReadOnlyList<PdfTextLayoutIssue> Issues { get; }

    /// <summary>Selects whole fragments in this layout's existing coordinate space.</summary>
    public PdfTextRegion SelectRegion(PdfPageBox region, PdfTextRegionOptions? options = null,
        CancellationToken cancellationToken = default)
        => TextRegionAnalysis.Select(this, region, options, cancellationToken);

    /// <summary>Finds bounded metric-alignment candidates from this layout's actual lines.</summary>
    public PdfTableAnalysis AnalyzeTables(PdfTableAnalysisOptions? options = null,
        CancellationToken cancellationToken = default)
        => TextTableAnalysis.Analyze(this, options, cancellationToken);

    // Arrays passed to these constructors are newly allocated, exclusively owned
    // by analysis, and never changed after publication. Wrappers expose no arrays.
    internal PdfTextLayout(PdfPageText source, PdfTextLayoutStage stage,
        PdfTextLayoutCoordinateSpace coordinates, PdfPageInfo? pageInfo,
        PdfTextLayoutFragment[] fragments, PdfTextWord[] words, PdfTextLine[] lines,
        PdfTextBlock[] blocks, int[] readingOrder, PdfTextLayoutIssue[] issues)
    {
        Source = source; Stage = stage; CoordinateSpace = coordinates; PageInfo = pageInfo;
        Fragments = Array.AsReadOnly(fragments); Words = Array.AsReadOnly(words);
        Lines = Array.AsReadOnly(lines); Blocks = Array.AsReadOnly(blocks);
        ReadingOrder = Array.AsReadOnly(readingOrder); Issues = Array.AsReadOnly(issues);
    }
}

public sealed class PdfTextLayoutFragment
{
    public int Index { get; }
    public PdfTextSourceSpan SourceSpan { get; }
    public IReadOnlyList<int> GlyphIndices { get; }
    public IReadOnlyList<PdfTextQuad> MetricQuads { get; }
    public PdfPageBox? Bounds { get; }

    internal PdfTextLayoutFragment(int index, PdfTextSourceSpan span, int[] glyphIndices,
        PdfTextQuad[] quads, PdfPageBox? bounds)
    {
        Index = index; SourceSpan = span;
        GlyphIndices = Array.AsReadOnly(glyphIndices); MetricQuads = Array.AsReadOnly(quads);
        Bounds = bounds;
    }
}

public sealed class PdfTextWord
{
    public int Index { get; }
    public string Text { get; }
    public IReadOnlyList<int> FragmentIndices { get; }
    public IReadOnlyList<PdfTextSourceSpan> SourceSpans { get; }
    public IReadOnlyList<int> GlyphIndices { get; }
    public PdfPageBox? Bounds { get; }

    internal PdfTextWord(int index, string text, int[] fragments, PdfTextSourceSpan[] spans,
        int[] glyphs, PdfPageBox? bounds)
    {
        Index = index; Text = text; FragmentIndices = Array.AsReadOnly(fragments);
        SourceSpans = Array.AsReadOnly(spans); GlyphIndices = Array.AsReadOnly(glyphs); Bounds = bounds;
    }
}

public sealed class PdfTextLine
{
    public int Index { get; }
    public IReadOnlyList<int> FragmentIndices { get; }
    public IReadOnlyList<int> WordIndices { get; }
    public IReadOnlyList<PdfTextSourceSpan> SourceSpans { get; }
    public PdfPageBox? Bounds { get; }
    public double? BaselineAngleDegrees { get; }
    public PdfParagraphBaseDirection BaseDirection { get; }

    internal PdfTextLine(int index, int[] fragments, int[] words, PdfTextSourceSpan[] spans,
        PdfPageBox? bounds, double? angle, PdfParagraphBaseDirection direction)
    {
        Index = index; FragmentIndices = Array.AsReadOnly(fragments);
        WordIndices = Array.AsReadOnly(words); SourceSpans = Array.AsReadOnly(spans);
        Bounds = bounds; BaselineAngleDegrees = angle; BaseDirection = direction;
    }
}

public sealed class PdfTextBlock
{
    public int Index { get; }
    public IReadOnlyList<int> LineIndices { get; }
    public PdfPageBox? Bounds { get; }
    internal PdfTextBlock(int index, int[] lines, PdfPageBox? bounds)
        => (Index, LineIndices, Bounds) = (index, Array.AsReadOnly(lines), bounds);
}

public sealed class PdfTextLayoutIssue
{
    public PdfTextLayoutIssueKind Kind { get; }
    public IReadOnlyList<int> FragmentIndices { get; }
    public int? LineIndex { get; }
    public int? BlockIndex { get; }
    internal PdfTextLayoutIssue(PdfTextLayoutIssueKind kind, int[] fragments,
        int? line = null, int? block = null)
        => (Kind, FragmentIndices, LineIndex, BlockIndex)
            = (kind, Array.AsReadOnly(fragments), line, block);
}
