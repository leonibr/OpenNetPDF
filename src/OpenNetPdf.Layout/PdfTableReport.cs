namespace OpenNetPdf.Layout;

public sealed class PdfTableReport
{
    public required IReadOnlyList<decimal> ColumnWidths { get; init; }
    public required PdfTableRow Header { get; init; }
    public required IReadOnlyList<PdfTableRow> Rows { get; init; }
    public required PdfParagraphStyle DefaultTextStyle { get; init; }
    public required PdfParagraphStyle PageNumberStyle { get; init; }
    public PdfReportBlock? FirstPageBlock { get; init; }
    public PdfReportBlock? RunningHeader { get; init; }
    public PdfReportBlock? Footer { get; init; }
    public PdfReportBlock? ClosingBlock { get; init; }
}

public sealed class PdfTableRow
{
    public required IReadOnlyList<PdfTableCell> Cells { get; init; }
    public decimal MinimumHeight { get; init; }
}

public sealed class PdfTableCell
{
    public string? Text { get; init; }
    public PdfImage? Image { get; init; }
    public PdfParagraphStyle? TextStyle { get; init; }
    public decimal ImageWidth { get; init; }
    public decimal ImageHeight { get; init; }
    public bool PreserveImageAspectRatio { get; init; } = true;
}

public sealed class PdfReportBlock
{
    public IReadOnlyList<PdfParagraph> Paragraphs { get; init; } = Array.Empty<PdfParagraph>();
    public PdfImage? Image { get; init; }
    public decimal ImageWidth { get; init; }
    public decimal ImageHeight { get; init; }
    public bool PreserveImageAspectRatio { get; init; } = true;
    public required decimal Height { get; init; }
}

public sealed class PdfTableReportOptions
{
    public PdfPageSize PageSize { get; init; } = PdfPageSize.Letter;
    public decimal MarginLeft { get; init; } = 36;
    public decimal MarginRight { get; init; } = 36;
    public decimal MarginTop { get; init; } = 36;
    public decimal MarginBottom { get; init; } = 36;
    public decimal PaddingLeft { get; init; } = 4;
    public decimal PaddingRight { get; init; } = 4;
    public decimal PaddingTop { get; init; } = 4;
    public decimal PaddingBottom { get; init; } = 4;
    public bool DrawBorders { get; init; } = true;
    public decimal BorderWidth { get; init; } = 0.5m;
    public decimal PageNumberBandHeight { get; init; } = 20;
    public int MaxRows { get; init; } = 10_000;
    public int MaxColumns { get; init; } = 32;
    public int MaxCells { get; init; } = 200_000;
    public int MaxInputCodeUnits { get; init; } = 1_048_576;
    public int MaxLines { get; init; } = 100_000;
    public int MaxPages { get; init; } = 1_000;
    public int MaxLayoutAttempts { get; init; } = 200_000;
    public long MaxWork { get; init; } = 10_000_000;
    public long MaxAccountedStorageBytes { get; init; } = 67_108_864;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>Safe diagnostics: never includes caller text. Header row index is -1.</summary>
public sealed class PdfTableLayoutException : Exception
{
    public string Reason { get; }
    public int? RowIndex { get; }
    public int? CellIndex { get; }
    public int? InputOffset { get; }
    public string? BlockKind { get; }
    public PdfTableLayoutException(string reason, int? rowIndex = null, int? cellIndex = null,
        int? inputOffset = null, string? blockKind = null) : base("Table report layout failed.")
    { Reason = reason; RowIndex = rowIndex; CellIndex = cellIndex; InputOffset = inputOffset; BlockKind = blockKind; }
}

public sealed record PdfTableRowPlacement(int PageIndex, int RowIndex, bool IsHeader, decimal X, decimal TopY, decimal Width, decimal Height);
public sealed record PdfTableCellPlacement(int PageIndex, int RowIndex, int CellIndex, decimal X, decimal TopY, decimal Width, decimal Height);
public sealed record PdfTableLinePlacement(int PageIndex, int? RowIndex, int? CellIndex, string? BlockKind,
    int ParagraphIndex, int HardLineIndex, int InputOffset, int InputLength, string Text,
    decimal X, decimal BaselineY, decimal Advance, decimal LineHeight, PdfParagraphStyle Style);
public sealed record PdfTableImagePlacement(int PageIndex, int? RowIndex, int? CellIndex, string? BlockKind,
    PdfImage Image, decimal X, decimal Y, decimal Width, decimal Height);
public sealed record PdfReportBandPlacement(int PageIndex, string BlockKind, decimal X, decimal TopY, decimal Width, decimal Height);
public sealed record PdfReportPageNumberPlacement(int PageIndex, string Text, decimal X, decimal BaselineY, decimal Advance, PdfParagraphStyle Style);
