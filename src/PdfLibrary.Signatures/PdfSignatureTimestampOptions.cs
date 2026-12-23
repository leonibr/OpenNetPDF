namespace PdfLibrary;

/// <summary>Consumes a borrowed DER request and returns caller-owned DER response memory, which is promptly copied.</summary>
public delegate ReadOnlyMemory<byte> PdfTimestampProvider(ReadOnlySpan<byte> request, CancellationToken cancellationToken);
public delegate ValueTask<ReadOnlyMemory<byte>> PdfTimestampProviderAsync(ReadOnlyMemory<byte> request, CancellationToken cancellationToken);

public sealed class PdfSignatureTimestampOptions
{
    public PdfTimestampProvider? Provider { get; init; }
    public PdfTimestampProviderAsync? AsyncProvider { get; init; }
    public string? RequestedPolicyOid { get; init; }
    public int MaxRequestBytes { get; init; } = 4096;
    public int MaxResponseBytes { get; init; } = 1048576;
}

public sealed class PdfSignatureTimestampVerificationOptions
{
    public int MaxTokens { get; init; } = 16;
}
