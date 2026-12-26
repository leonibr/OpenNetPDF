namespace OpenNetPdf;

public enum PdfTextLayoutStage { Fragments = 0, Words = 1, Lines = 2, ReadingOrder = 3 }
public enum PdfTextLayoutCoordinateSpace { DefaultUserSpace = 0, DisplaySpace = 1 }
public enum PdfTextReadingOrderMode { ContentOrder = 0, Rows = 1, Columns = 2 }
public enum PdfTextLayoutIssueKind
{
    MissingGeometry = 0, IndivisibleMapping = 1, DegenerateGeometry = 2,
    MixedOrientation = 3, OverlappingCandidates = 4, InferredWordBoundary = 5,
    CjkTokenization = 6, BidiAmbiguity = 7, ReadingOrderAmbiguity = 8
}

/// <summary>Limits and deterministic heuristic choices for detached text analysis.</summary>
public sealed class PdfTextLayoutOptions
{
    public PdfTextLayoutStage Stage { get; init; } = PdfTextLayoutStage.ReadingOrder;
    public PdfTextLayoutCoordinateSpace CoordinateSpace { get; init; } = PdfTextLayoutCoordinateSpace.DefaultUserSpace;
    public PdfTextReadingOrderMode ReadingOrderMode { get; init; } = PdfTextReadingOrderMode.ContentOrder;
    public PdfParagraphBaseDirection BaseDirection { get; init; } = PdfParagraphBaseDirection.FirstStrong;
    /// <summary>Required for display coordinates. Pure analysis cannot prove its page identity.</summary>
    public PdfPageInfo? PageInfo { get; init; }
    public double BaselineAngleToleranceDegrees { get; init; } = 5;
    public double BaselineDistanceRatio { get; init; } = 0.25;
    public double WordGapRatio { get; init; } = 0.25;
    public double BlockGapRatio { get; init; } = 1.5;
    public int MaxTextCodeUnits { get; init; } = 1_048_576;
    public int MaxGlyphs { get; init; } = 100_000;
    public int MaxFragments { get; init; } = 200_000;
    public int MaxWords { get; init; } = 100_000;
    public int MaxLines { get; init; } = 10_000;
    public int MaxBlocks { get; init; } = 10_000;
    public int MaxIssues { get; init; } = 10_000;
    public int MaxLayoutDepth { get; init; } = 64;
    public long MaxWork { get; init; } = 10_000_000;
    public long MaxAccountedStorageBytes { get; init; } = 33_554_432;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}
