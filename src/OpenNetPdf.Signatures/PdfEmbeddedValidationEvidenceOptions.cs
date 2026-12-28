namespace OpenNetPdf;

/// <summary>Read-only DSS/VRI opt-in; never selects anchors, evaluation time, revocation policy or PAdES acceptance.</summary>
public sealed class PdfEmbeddedValidationEvidenceOptions
{
    public bool IncludeHistoricalStores { get; init; } = true;
    public bool UseCertificatesAsIntermediates { get; init; } = true;
    public bool UseForRevocation { get; init; } = true;
    public PdfEmbeddedValidationEvidenceLimits Limits { get; init; } = new();
}
public sealed class PdfEmbeddedValidationEvidenceLimits
{
    public int MaxEmbeddedStores { get; init; } = 64;
    public int MaxEmbeddedVriEntries { get; init; } = 256;
    public int MaxEmbeddedArtifacts { get; init; } = 256;
    public int MaxEmbeddedCertificateBytes { get; init; } = 262144;
    public int MaxEmbeddedCrlBytes { get; init; } = 4194304;
    public int MaxEmbeddedOcspBytes { get; init; } = 1048576;
    public int MaxEmbeddedTimestampBytes { get; init; } = 1048576;
    public long MaxEmbeddedDecodedBytes { get; init; } = 16777216;
    public int MaxEmbeddedReferences { get; init; } = 4096;
    public int MaxEmbeddedDepth { get; init; } = 32;
    public long MaxEmbeddedIdentifierBytes { get; init; } = 16777216;
}
internal sealed record SignatureEmbeddedSettings(bool Historical, bool Certificates, bool Revocation,
    int Stores, int VriEntries, int Artifacts, int CertificateBytes, int CrlBytes, int OcspBytes,
    int TimestampBytes, long DecodedBytes, int References, int Depth, long IdentifierBytes)
{
    internal static SignatureEmbeddedSettings? Snapshot(PdfEmbeddedValidationEvidenceOptions? options)
    {
        if (options is not { } o) return null;
        if (o.Limits is not { } l) throw new ArgumentException("Embedded evidence limits are required.", "options");
        if (l.MaxEmbeddedStores <= 0 || l.MaxEmbeddedVriEntries <= 0 || l.MaxEmbeddedArtifacts <= 0
            || l.MaxEmbeddedCertificateBytes <= 0 || l.MaxEmbeddedCrlBytes <= 0 || l.MaxEmbeddedOcspBytes <= 0
            || l.MaxEmbeddedTimestampBytes <= 0 || l.MaxEmbeddedDecodedBytes <= 0 || l.MaxEmbeddedReferences <= 0
            || l.MaxEmbeddedDepth <= 0 || l.MaxEmbeddedIdentifierBytes <= 0)
            throw new ArgumentOutOfRangeException("options", "Positive embedded evidence limits are required.");
        return new(o.IncludeHistoricalStores, o.UseCertificatesAsIntermediates, o.UseForRevocation,
            l.MaxEmbeddedStores, l.MaxEmbeddedVriEntries, l.MaxEmbeddedArtifacts, l.MaxEmbeddedCertificateBytes,
            l.MaxEmbeddedCrlBytes, l.MaxEmbeddedOcspBytes, l.MaxEmbeddedTimestampBytes, l.MaxEmbeddedDecodedBytes,
            l.MaxEmbeddedReferences, l.MaxEmbeddedDepth, l.MaxEmbeddedIdentifierBytes);
    }
}
