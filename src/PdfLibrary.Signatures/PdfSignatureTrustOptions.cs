namespace PdfLibrary;

/// <summary>
/// Opt-in, explicit-input certificate path policy. Revocation requires separate explicit evidence options;
/// no trusted signing time is evaluated.
/// Unsupported candidate key material is conservatively refused even when another path might exist.
/// Native allocation and runtime have cooperative, rather than preemptive, limits.
/// </summary>
public sealed class PdfSignatureTrustOptions
{
    /// <summary>DER certificates copied inside the guarded verification operation.</summary>
    public IReadOnlyList<ReadOnlyMemory<byte>> TrustAnchors { get; init; } = Array.Empty<ReadOnlyMemory<byte>>();
    public IReadOnlyList<ReadOnlyMemory<byte>> IntermediateCertificates { get; init; } = Array.Empty<ReadOnlyMemory<byte>>();
    /// <summary>Required caller policy instant; never inferred from PDF or CMS claims.</summary>
    public DateTimeOffset? EvaluationTime { get; init; }
    public PdfSignatureRevocationOptions? Revocation { get; init; }
    public int MaxTrustAnchors { get; init; } = 16;
    /// <summary>Operation-wide supplied and embedded non-signer certificate ceiling.</summary>
    public int MaxIntermediateCertificates { get; init; } = 64;
    public int MaxPathDepth { get; init; } = 16;
    public int MaxCertificateBytes { get; init; } = 262144;
    /// <summary>Operation-wide supplied plus embedded DER, additionally bounded by verification limits.</summary>
    public long MaxAggregateCertificateBytes { get; init; } = 8388608;
    public int MaxChainBuilds { get; init; } = 128;
}

internal sealed record SignatureTrustSettings(IReadOnlyList<ReadOnlyMemory<byte>> Anchors,
    IReadOnlyList<ReadOnlyMemory<byte>> Intermediates, DateTimeOffset Time, int MaxAnchors,
    int MaxIntermediates, int Depth, int CertificateBytes, long TotalBytes, int Builds,
    SignatureRevocationSettings? Revocation)
{
    internal static SignatureTrustSettings? Snapshot(PdfSignatureTrustOptions? options)
    {
        if (options is not { } o) return null;
        if (o.TrustAnchors is null || o.IntermediateCertificates is null || o.EvaluationTime is null
            || o.TrustAnchors.Count == 0)
            throw new ArgumentException("Explicit anchors, intermediate collection and evaluation time are required.", "options");
        if (o.MaxTrustAnchors <= 0 || o.MaxIntermediateCertificates <= 0 || o.MaxPathDepth <= 0
            || o.MaxCertificateBytes <= 0 || o.MaxAggregateCertificateBytes <= 0 || o.MaxChainBuilds <= 0)
            throw new ArgumentOutOfRangeException("options", "Positive trust limits are required.");
        return new(o.TrustAnchors, o.IntermediateCertificates, o.EvaluationTime.Value.ToUniversalTime(),
            o.MaxTrustAnchors, o.MaxIntermediateCertificates, o.MaxPathDepth, o.MaxCertificateBytes,
            o.MaxAggregateCertificateBytes, o.MaxChainBuilds, SignatureRevocationSettings.Snapshot(o.Revocation));
    }
}
