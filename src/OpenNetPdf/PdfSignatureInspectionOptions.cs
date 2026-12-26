namespace OpenNetPdf;

/// <summary>Finite aggregate inventory limits, composed with the source reader limits.</summary>
public sealed class PdfSignatureInspectionOptions
{
    public long MaxInputBytes { get; init; } = 268435456;
    public long MaxScratchBytes { get; init; } = 268435456;
    public int MaxRevisions { get; init; } = 64;
    public int MaxSignatures { get; init; } = 128;
    public int MaxFieldNodes { get; init; } = 4096;
    public int MaxByteRangePairs { get; init; } = 64;
    public long MaxContentsBytes { get; init; } = 1048576;
    public long MaxAggregateContentsBytes { get; init; } = 8388608;
    public long MaxAccountedStorageBytes { get; init; } = 268435456;
    public long MaxWorkPerOperation { get; init; } = 50000000;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);

    internal static PdfSignatureInspectionOptions Snapshot(PdfSignatureInspectionOptions? options)
    {
        var value = options ?? new();
        if (value.MaxInputBytes <= 0 || value.MaxScratchBytes <= 0 || value.MaxRevisions <= 0
            || value.MaxSignatures <= 0 || value.MaxFieldNodes <= 0 || value.MaxByteRangePairs <= 0
            || value.MaxContentsBytes <= 0 || value.MaxAggregateContentsBytes <= 0 || value.MaxAccountedStorageBytes <= 0
            || value.MaxWorkPerOperation <= 0 || value.Deadline <= TimeSpan.Zero || value.Deadline == Timeout.InfiniteTimeSpan)
            throw new ArgumentOutOfRangeException(nameof(options), "Positive finite signature inspection limits are required.");
        return value; // All values are immutable; no caller collection is retained.
    }
}
