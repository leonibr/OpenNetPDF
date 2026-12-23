namespace PdfLibrary;

[Flags]
public enum PdfSanitizationPolicy
{
    DocumentMetadata = 1,
    AttachmentsAndPortfolio = 2,
    ActionsAndScripts = 4,
    HiddenContent = 8
}

public sealed class PdfSanitizationOptions
{
    public PdfSanitizationPolicy? Policies { get; init; }
    public bool LeaveOpen { get; init; }
    public IPdfScratchFactory? ScratchFactory { get; init; }
    public IPdfAsyncScratchFactory? AsyncScratchFactory { get; init; }
    public PdfSanitizationLimits Limits { get; init; } = new();
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(60);
}

public sealed class PdfSanitizationLimits
{
    public int MaxPages { get; init; } = 4096;
    public int MaxObjects { get; init; } = 100_000;
    public int MaxReferences { get; init; } = 2_000_000;
    public int MaxDepth { get; init; } = 64;
    public int MaxAttachments { get; init; } = 10_000;
    public long MaxMetadataBytes { get; init; } = 16_777_216;
    public long MaxDecodedBytes { get; init; } = 268_435_456;
    public long MaxRewrittenBytes { get; init; } = 268_435_456;
    public long MaxOutputBytes { get; init; } = 536_870_912;
    public long MaxScratchBytes { get; init; } = 1_073_741_824;
    public long MaxAccountedStorageBytes { get; init; } = 268_435_456;
    public long MaxWork { get; init; } = 200_000_000;
}
