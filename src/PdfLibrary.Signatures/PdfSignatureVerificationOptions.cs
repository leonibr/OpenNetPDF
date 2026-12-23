namespace PdfLibrary;

/// <summary>Closed CMS integrity limits. Source acquisition and CMS work share the smaller aggregate allowances.</summary>
public sealed class PdfSignatureVerificationOptions
{
    public PdfSignatureInspectionOptions Inspection { get; init; } = new();
    public PdfSignatureTrustOptions? Trust { get; init; }
    public PdfSignatureTimestampVerificationOptions? TimestampVerification { get; init; }
    public PdfEmbeddedValidationEvidenceOptions? EmbeddedEvidence { get; init; }
    public PdfDocumentTimestampVerificationOptions? DocumentTimestamps { get; init; }
    public int MaxSignersPerSignature { get; init; } = 16;
    public int MaxCertificates { get; init; } = 64;
    public int MaxCertificateBytes { get; init; } = 262144;
    public long MaxAggregateCertificateBytes { get; init; } = 4194304;
    public int MaxAsn1Depth { get; init; } = 32;
    public long MaxAsn1Nodes { get; init; } = 65536;
    public int MaxAttributesPerSigner { get; init; } = 256;
    public int MaxSignedAttributesBytes { get; init; } = 262144;
    public long MaxHashedBytes { get; init; } = 1073741824;
    public long MaxAccountedStorageBytes { get; init; } = 268435456;
    public long MaxWorkPerOperation { get; init; } = 50000000;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}

internal sealed record SignatureVerificationSettings(PdfSignatureInspectionOptions Inspection,
    int Signers, int Certificates, int CertificateBytes, long TotalCertificates, int Depth, long Nodes,
    int Attributes, int SignedAttributes, long HashedBytes, SignatureTrustSettings? Trust, int? TimestampTokens,
    SignatureEmbeddedSettings? EmbeddedEvidence = null, SignatureDocumentTimestampSettings? DocumentTimestamps = null)
{
    internal static SignatureVerificationSettings Snapshot(PdfSignatureVerificationOptions? options)
    {
        var o = options ?? new();
        if (o.Inspection is null) throw new ArgumentException("Inspection limits are required.", nameof(options));
        var i = PdfSignatureInspectionOptions.Snapshot(o.Inspection);
        if (o.TimestampVerification is { MaxTokens: <= 0 }) throw new ArgumentOutOfRangeException(nameof(options), "Positive token limits are required.");
        if (o.MaxSignersPerSignature <= 0 || o.MaxCertificates <= 0 || o.MaxCertificateBytes <= 0
            || o.MaxAggregateCertificateBytes <= 0 || o.MaxAsn1Depth <= 0 || o.MaxAsn1Depth > Array.MaxLength
            || o.MaxAsn1Nodes <= 0 || o.MaxAttributesPerSigner <= 0 || o.MaxSignedAttributesBytes <= 0
            || o.MaxHashedBytes <= 0 || o.MaxAccountedStorageBytes <= 0 || o.MaxWorkPerOperation <= 0
            || o.Deadline <= TimeSpan.Zero || o.Deadline == Timeout.InfiniteTimeSpan)
            throw new ArgumentOutOfRangeException(nameof(options), "Positive finite verification limits are required.");
        var inspection = new PdfSignatureInspectionOptions
        {
            MaxInputBytes = i.MaxInputBytes, MaxScratchBytes = i.MaxScratchBytes, MaxRevisions = i.MaxRevisions,
            MaxSignatures = i.MaxSignatures, MaxFieldNodes = i.MaxFieldNodes, MaxByteRangePairs = i.MaxByteRangePairs,
            MaxContentsBytes = i.MaxContentsBytes, MaxAggregateContentsBytes = i.MaxAggregateContentsBytes,
            MaxAccountedStorageBytes = Math.Min(i.MaxAccountedStorageBytes, o.MaxAccountedStorageBytes),
            MaxWorkPerOperation = Math.Min(i.MaxWorkPerOperation, o.MaxWorkPerOperation),
            Deadline = i.Deadline < o.Deadline ? i.Deadline : o.Deadline
        };
        return new(inspection, o.MaxSignersPerSignature, o.MaxCertificates, o.MaxCertificateBytes,
            o.MaxAggregateCertificateBytes, o.MaxAsn1Depth, o.MaxAsn1Nodes, o.MaxAttributesPerSigner,
            o.MaxSignedAttributesBytes, o.MaxHashedBytes, SignatureTrustSettings.Snapshot(o.Trust), o.TimestampVerification?.MaxTokens,
            SignatureEmbeddedSettings.Snapshot(o.EmbeddedEvidence), SignatureDocumentTimestampSettings.Snapshot(o.DocumentTimestamps));
    }
}
