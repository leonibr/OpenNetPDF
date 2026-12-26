namespace OpenNetPdf;

internal sealed record AttachmentResourceLimits
{
    internal int MaxAttachments { get; init; }
    internal long MaxAttachmentEncodedBytes { get; init; }
    internal long MaxAttachmentAggregateEncodedBytes { get; init; }
    internal long MaxAttachmentDecodedBytes { get; init; }
    internal long MaxAttachmentAggregateBytes { get; init; }
    internal long MaxLifetimeAttachmentDecodedBytes { get; init; }
    internal long MaxAttachmentCompressionRatio { get; init; }
    internal long MaxAttachmentTextBytes { get; init; }
    internal int MaxAttachmentTreeDepth { get; init; }
    internal int MaxPortfolioFields { get; init; }
    internal int MaxPortfolioValues { get; init; }

    internal static AttachmentResourceLimits From(PdfBuildOptions options) => new()
    {
        MaxAttachments = options.MaxAttachments,
        MaxAttachmentEncodedBytes = options.MaxAttachmentEncodedBytes,
        MaxAttachmentAggregateEncodedBytes = options.MaxAttachmentAggregateEncodedBytes,
        MaxAttachmentDecodedBytes = options.MaxAttachmentDecodedBytes,
        MaxAttachmentAggregateBytes = options.MaxAttachmentAggregateBytes,
        MaxLifetimeAttachmentDecodedBytes = options.MaxLifetimeAttachmentDecodedBytes,
        MaxAttachmentCompressionRatio = options.MaxAttachmentCompressionRatio,
        MaxAttachmentTextBytes = options.MaxAttachmentTextBytes,
        MaxAttachmentTreeDepth = options.MaxAttachmentTreeDepth,
        MaxPortfolioFields = options.MaxPortfolioFields,
        MaxPortfolioValues = options.MaxPortfolioValues
    };

    internal static AttachmentResourceLimits From(PdfOpenOptions options, AttachmentResourceLimits? ceiling = null) => new()
    {
        MaxAttachments = Math.Min(options.MaxAttachments, ceiling?.MaxAttachments ?? int.MaxValue),
        MaxAttachmentEncodedBytes = Math.Min(options.MaxAttachmentEncodedBytes, ceiling?.MaxAttachmentEncodedBytes ?? long.MaxValue),
        MaxAttachmentAggregateEncodedBytes = Math.Min(options.MaxAttachmentAggregateEncodedBytes, ceiling?.MaxAttachmentAggregateEncodedBytes ?? long.MaxValue),
        MaxAttachmentDecodedBytes = Math.Min(options.MaxAttachmentDecodedBytes, ceiling?.MaxAttachmentDecodedBytes ?? long.MaxValue),
        MaxAttachmentAggregateBytes = Math.Min(options.MaxAttachmentAggregateBytes, ceiling?.MaxAttachmentAggregateBytes ?? long.MaxValue),
        MaxLifetimeAttachmentDecodedBytes = Math.Min(options.MaxLifetimeAttachmentDecodedBytes, ceiling?.MaxLifetimeAttachmentDecodedBytes ?? long.MaxValue),
        MaxAttachmentCompressionRatio = Math.Min(options.MaxAttachmentCompressionRatio, ceiling?.MaxAttachmentCompressionRatio ?? long.MaxValue),
        MaxAttachmentTextBytes = Math.Min(options.MaxAttachmentTextBytes, ceiling?.MaxAttachmentTextBytes ?? long.MaxValue),
        MaxAttachmentTreeDepth = Math.Min(options.MaxAttachmentTreeDepth, ceiling?.MaxAttachmentTreeDepth ?? int.MaxValue),
        MaxPortfolioFields = Math.Min(options.MaxPortfolioFields, ceiling?.MaxPortfolioFields ?? int.MaxValue),
        MaxPortfolioValues = Math.Min(options.MaxPortfolioValues, ceiling?.MaxPortfolioValues ?? int.MaxValue)
    };
}
