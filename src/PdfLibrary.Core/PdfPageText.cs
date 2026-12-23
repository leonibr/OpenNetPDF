namespace PdfLibrary;

public readonly record struct PdfTextPoint(double X, double Y);

public readonly record struct PdfTextQuad(PdfTextPoint BottomLeft, PdfTextPoint BottomRight,
    PdfTextPoint TopRight, PdfTextPoint TopLeft);

public readonly record struct PdfTextGlyph(int CharacterCode, int Utf16Start, int Utf16Length,
    PdfTextPoint Baseline, PdfTextPoint Advance, PdfTextQuad MetricQuad, int RenderingMode,
    long? SourceObject, int? SourceGeneration, long? SourceOffset);

public sealed class PdfPageText
{
    public string Text { get; }
    public IReadOnlyList<PdfTextGlyph> Glyphs { get; }
    public PdfRecoveryReport? RecoveryReport { get; }
    public PdfCompatibilityReport? CompatibilityReport { get; private init; }

    internal PdfPageText(string text, PdfTextGlyph[] glyphs)
        => (Text, Glyphs) = (text, System.Array.AsReadOnly(glyphs));

    private PdfPageText(string text, IReadOnlyList<PdfTextGlyph> glyphs, PdfRecoveryReport report)
        => (Text, Glyphs, RecoveryReport) = (text, glyphs, report);

    internal PdfPageText WithRecovery(PdfRecoveryReport? report) => report is null ? this : new(Text, Glyphs, report) { CompatibilityReport = CompatibilityReport };
    internal PdfPageText WithCompatibility(PdfCompatibilityReport? report) => report is null ? this : new(Text, Glyphs, RecoveryReport!) { CompatibilityReport = report };

    public IReadOnlyList<PdfTextMatch> FindText(string query, PdfTextSearchOptions? options = null,
        CancellationToken cancellationToken = default)
        => TextSearch.Find(this, query, options ?? new(), cancellationToken);

    public PdfTextLayout AnalyzeLayout(PdfTextLayoutOptions? options = null,
        CancellationToken cancellationToken = default)
        => TextLayoutAnalysis.Analyze(this, options, cancellationToken);

    /// <summary>Finds leftmost-longest nonoverlapping matches using the bounded scalar pattern grammar.</summary>
    public PdfTextPatternResult FindPattern(string pattern, PdfTextPatternOptions? options = null,
        CancellationToken cancellationToken = default)
        => TextPattern.Find(this, pattern, options, cancellationToken);
}

public sealed class PdfTextMatch
{
    public int Utf16Start { get; }
    public int Utf16Length { get; }
    public IReadOnlyList<int> GlyphIndices { get; }
    public IReadOnlyList<PdfTextQuad> MetricQuads { get; }
    public PdfRecoveryReport? RecoveryReport { get; }

    internal PdfTextMatch(int start, int length, IReadOnlyList<int> indices, IReadOnlyList<PdfTextQuad> quads)
        : this(start, length, indices, quads, null) { }

    internal PdfTextMatch(int start, int length, IReadOnlyList<int> indices, IReadOnlyList<PdfTextQuad> quads, PdfRecoveryReport? report)
        => (Utf16Start, Utf16Length, GlyphIndices, MetricQuads, RecoveryReport) = (start, length, indices, quads, report);
}

public sealed class PdfTextSearchOptions
{
    public int MaxQueryCodeUnits { get; init; } = 65_536;
    public int MaxMatches { get; init; } = 10_000;
    public long MaxWork { get; init; } = 10_000_000;
    public long MaxAccountedStorageBytes { get; init; } = 16_777_216;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}

public enum PdfOptionalContentMode { AllContent = 0, VisibleOnly = 1 }

public sealed class PdfTextExtractionOptions
{
    public PdfOptionalContentMode OptionalContentMode { get; init; } = PdfOptionalContentMode.AllContent;
    public PdfOptionalContentState? OptionalContentState { get; init; }
    public int MaxTextCodeUnits { get; init; } = 1_048_576;
    public int MaxGlyphs { get; init; } = 100_000;
    public int MaxCMapEntries { get; init; } = 65_536;
    public int MaxCMapCodeUnits { get; init; } = 1_048_576;
    public int MaxFormInvocations { get; init; } = 10_000;
    public int MaxFormDepth { get; init; } = 64;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}
