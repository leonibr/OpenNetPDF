namespace OpenNetPdf.Layout;

public sealed record PdfParagraph(string Text, PdfParagraphStyle Style);

public sealed class PdfParagraphStyle
{
    public required PdfFont Font { get; init; }
    public decimal FontSize { get; init; } = 12m;
    public decimal LineHeight { get; init; } = 16m;
    public decimal SpaceBefore { get; init; }
    public decimal SpaceAfter { get; init; }
}

public sealed class PdfParagraphLayoutOptions
{
    public PdfPageSize PageSize { get; init; } = PdfPageSize.Letter;
    public decimal MarginLeft { get; init; } = 36m;
    public decimal MarginRight { get; init; } = 36m;
    public decimal MarginTop { get; init; } = 36m;
    public decimal MarginBottom { get; init; } = 36m;
    public int MaxInputCodeUnits { get; init; } = 1_048_576;
    public int MaxParagraphs { get; init; } = 10_000;
    public int MaxLines { get; init; } = 100_000;
    public int MaxPages { get; init; } = 1_000;
    public int MaxLayoutAttempts { get; init; } = 200_000;
    public long MaxWork { get; init; } = 10_000_000;
    public long MaxAccountedStorageBytes { get; init; } = 67_108_864;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}

public sealed record PdfParagraphLine(int ParagraphIndex, int HardLineIndex, int PageIndex,
    int InputOffset, int InputLength, string Text, decimal X, decimal BaselineY,
    decimal Advance, decimal LineHeight, PdfParagraphStyle Style);

public sealed class PdfParagraphLayoutException : Exception
{
    public string Reason { get; }
    public int? ParagraphIndex { get; }
    public int? InputOffset { get; }
    public int? WordIndex { get; }
    public PdfParagraphLayoutException(string reason, int? paragraphIndex = null, int? inputOffset = null, int? wordIndex = null)
        : base($"Paragraph layout failed: {reason}.")
    { Reason = reason; ParagraphIndex = paragraphIndex; InputOffset = inputOffset; WordIndex = wordIndex; }
}
