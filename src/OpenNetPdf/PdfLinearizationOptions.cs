namespace OpenNetPdf;

/// <summary>Explicit bounded full-rewrite linearization settings.</summary>
public sealed class PdfLinearizationOptions
{
    public PdfLinearizationLimits Limits { get; init; } = new();
    public IPdfScratchFactory? ScratchFactory { get; init; }
    public IPdfAsyncScratchFactory? AsyncScratchFactory { get; init; }
}

public sealed class PdfLinearizationLimits
{
    public int MaxLinearizationPages { get; init; } = 10000;
    public int MaxLinearizationObjects { get; init; } = 100000;
    public long MaxLinearizationReferences { get; init; } = 1000000;
    public int MaxLinearizationDepth { get; init; } = 64;
    public long MaxLinearizationSharedReferences { get; init; } = 1000000;
    public long MaxLinearizationHintBytes { get; init; } = 16777216;
    public long MaxLinearizationScratchBytes { get; init; } = 536870912;
    public long MaxLinearizationAccountedStorageBytes { get; init; } = 67108864;
    public long MaxLinearizationWork { get; init; } = 100000000;
}

internal sealed record PdfLinearizationSettings(int Pages, int Objects, long References,
    int Depth, long SharedReferences, long HintBytes, long ScratchBytes, long Storage, long Work,
    IPdfScratchFactory? Factory, IPdfAsyncScratchFactory? AsyncFactory)
{
    internal static PdfLinearizationSettings? Snapshot(PdfLinearizationOptions? options, bool asynchronous)
    {
        if (options is null) return null;
        var limits = options.Limits ?? throw new ArgumentException("Linearization limits are required.", nameof(options));
        var result = new PdfLinearizationSettings(limits.MaxLinearizationPages, limits.MaxLinearizationObjects,
            limits.MaxLinearizationReferences, limits.MaxLinearizationDepth, limits.MaxLinearizationSharedReferences,
            limits.MaxLinearizationHintBytes, limits.MaxLinearizationScratchBytes,
            limits.MaxLinearizationAccountedStorageBytes, limits.MaxLinearizationWork,
            options.ScratchFactory, options.AsyncScratchFactory);
        if (result.Pages <= 0 || result.Objects <= 0 || result.References <= 0 || result.Depth <= 0
            || result.SharedReferences <= 0 || result.HintBytes <= 0 || result.ScratchBytes <= 0
            || result.Storage <= 0 || result.Work <= 0)
            throw new ArgumentOutOfRangeException(nameof(options), "Linearization limits must be positive.");
        if (asynchronous && result.Factory is not null && result.AsyncFactory is null)
            throw new ArgumentException("Async linearization requires an async scratch factory when external scratch is selected.", nameof(options));
        return result;
    }
}
