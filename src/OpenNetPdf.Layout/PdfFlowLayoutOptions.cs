namespace OpenNetPdf.Layout;

public sealed class PdfFlowLayoutOptions
{
    public PdfPageSize PageSize { get; init; } = PdfPageSize.Letter;
    public decimal MarginLeft { get; init; } = 36m;
    public decimal MarginRight { get; init; } = 36m;
    public decimal MarginTop { get; init; } = 36m;
    public decimal MarginBottom { get; init; } = 36m;
    public int FirstPageNumber { get; init; } = 1;
    public decimal FootnoteGap { get; init; } = 8m;
    public decimal FootnoteSeparatorWidth { get; init; } = 72m;
    public decimal FootnoteSeparatorThickness { get; init; } = .5m;
    public int MaxInputCodeUnits { get; init; } = 1_048_576;
    public int MaxBlocks { get; init; } = 10_000;
    public int MaxInlines { get; init; } = 100_000;
    public int MaxFonts { get; init; } = 256;
    public int MaxImages { get; init; } = 1_000;
    public int MaxComponents { get; init; } = 1_000;
    public int MaxComponentExpansions { get; init; } = 10_000;
    public int MaxComponentDepth { get; init; } = 16;
    public int MaxListDepth { get; init; } = 8;
    public int MaxColumns { get; init; } = 8;
    public int MaxAnchors { get; init; } = 10_000;
    public int MaxReferences { get; init; } = 20_000;
    public int MaxFootnotes { get; init; } = 1_000;
    public int MaxLines { get; init; } = 100_000;
    public int MaxPages { get; init; } = 1_000;
    public int MaxLayoutPasses { get; init; } = 8;
    public int MaxLayoutAttempts { get; init; } = 200_000;
    public int MaxDiagnostics { get; init; } = 10_000;
    public long MaxWork { get; init; } = 100_000_000;
    public long MaxAccountedStorageBytes { get; init; } = 134_217_728;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}

public readonly record struct PdfFlowSource(string BlockPath, int? InlineIndex,
    int? Utf16Start, int? Utf16Length, string? GeneratedKind);
public enum PdfFlowDiagnosticSeverity { Information = 0, Warning = 1, Error = 2 }
public readonly record struct PdfFlowDiagnostic(string Code, PdfFlowDiagnosticSeverity Severity,
    PdfFlowSource Source, int? PageIndex, int? ColumnIndex, decimal? AvailableWidth,
    decimal? AvailableHeight, decimal? RequiredWidth, decimal? RequiredHeight);
public readonly record struct PdfFlowPagePlacement(int PageIndex, string Label, decimal BodyX,
    decimal BodyTopY, decimal BodyWidth, decimal BodyHeight, decimal FootnoteHeight);
public readonly record struct PdfFlowTextPlacement(PdfFlowSource Source, int PageIndex, int ColumnIndex,
    int Utf16Start, int Utf16Length, string Text, decimal X, decimal BaselineY,
    decimal Advance, decimal LineHeight, string Kind);
public readonly record struct PdfFlowImagePlacement(PdfFlowSource Source, int PageIndex, int ColumnIndex,
    decimal X, decimal Y, decimal Width, decimal Height, PdfImage Image);
public readonly record struct PdfFlowAnchorPlacement(string QualifiedKey, PdfFlowSource Source,
    int PageIndex, string PageLabel, decimal X, decimal Y);
public readonly record struct PdfFlowFootnotePlacement(string Key, int Number, PdfFlowSource Source,
    int PageIndex, decimal X, decimal TopY, decimal Width, decimal Height);

public sealed class PdfFlowLayoutException : Exception
{
    public string Reason { get; }
    public new PdfFlowSource Source { get; }
    public IReadOnlyList<PdfFlowDiagnostic> Diagnostics { get; }
    internal PdfFlowLayoutException(string reason, PdfFlowSource source,
        decimal? availableWidth = null, decimal? availableHeight = null,
        decimal? requiredWidth = null, decimal? requiredHeight = null) : base("Flow layout failed.")
    {
        Reason = reason; Source = source;
        Diagnostics = Array.AsReadOnly(new[] { new PdfFlowDiagnostic(reason,
            PdfFlowDiagnosticSeverity.Error, source, null, null, availableWidth,
            availableHeight, requiredWidth, requiredHeight) });
    }
}
