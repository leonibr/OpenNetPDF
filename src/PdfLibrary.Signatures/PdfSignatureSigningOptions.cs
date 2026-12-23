namespace PdfLibrary;

public delegate ReadOnlyMemory<byte> PdfSignHash(ReadOnlySpan<byte> hash, CancellationToken cancellationToken);
public delegate ValueTask<ReadOnlyMemory<byte>> PdfSignHashAsync(ReadOnlyMemory<byte> hash, CancellationToken cancellationToken);

public enum PdfExistingSignatureSigningPolicy { RequireNone, PreserveApprovalSignatures }

public sealed class PdfSignatureSigningLimits
{
    public long MaxSigningSourceBytes { get; init; } = 67108864;
    public long MaxSigningOutputBytes { get; init; } = 134217728;
    public long MaxSigningScratchBytes { get; init; } = 268435456;
    public int MaxSigningCertificates { get; init; } = 8;
    public long MaxSigningCertificateBytes { get; init; } = 1048576;
    public int MaxSigningCmsBytes { get; init; } = 1048576;
    public int MaxSigningRevisionObjects { get; init; } = 10000;
    public long MaxSigningReferences { get; init; } = 1000000;
    public int MaxSigningDepth { get; init; } = 64;
    public int MaxSigningPriorSignatures { get; init; } = 16;
    public long MaxSigningAccountedStorageBytes { get; init; } = 16777216;
    public long MaxSigningWork { get; init; } = 100000000;
}

public sealed class PdfSignatureSigningOptions
{
    public required string FieldName { get; init; }
    public required ReadOnlyMemory<byte> SigningCertificate { get; init; }
    public IReadOnlyList<ReadOnlyMemory<byte>> AdditionalCertificates { get; init; } = Array.Empty<ReadOnlyMemory<byte>>();
    public int ContentsReservationBytes { get; init; } = 16384;
    public DateTimeOffset? SigningTime { get; init; }
    public string? Reason { get; init; }
    public string? Location { get; init; }
    public PdfExistingSignatureSigningPolicy ExistingSignatures { get; init; }
    public PdfSignatureTimestampOptions? Timestamp { get; init; }
    public bool LeaveOpen { get; init; }
    public IPdfScratchFactory? ScratchFactory { get; init; }
    public IPdfAsyncScratchFactory? AsyncScratchFactory { get; init; }
    public PdfSignatureSigningLimits Limits { get; init; } = new();
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(60);
}
