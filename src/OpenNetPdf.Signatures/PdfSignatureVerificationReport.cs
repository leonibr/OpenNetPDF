namespace OpenNetPdf;

public enum PdfCmsIntegrityStatus
{
    NotEvaluated, Verified, AllSignersVerified, InvalidByteRange, InvalidCms,
    UnsupportedProfile, SignerCertificateUnavailable, AmbiguousSignerCertificate,
    ContentDigestMismatch, SignatureMismatch, CryptoProviderUnavailable
}

/// <summary>Untrusted certificate identity claims and the actual selected public-key size; no trust assertion.</summary>
public sealed record PdfSignerCertificateInfo(string Subject, string Issuer, string SerialNumber, int RsaKeySize);

public sealed class PdfCmsSignerIntegrity
{
    internal PdfCmsSignerIntegrity(int index, PdfCmsIntegrityStatus status, string? digest,
        string? algorithm, string? identifier, PdfSignerCertificateInfo? certificate, bool attributes,
        int unsignedAttributes, PdfSignatureTrustReport? trust = null, PdfSignatureTimestampReport? timestamp = null)
    {
        SignerIndex = index; Status = status; DigestAlgorithm = digest; SignatureAlgorithm = algorithm;
        SignerIdentifier = identifier; Certificate = certificate; HasSignedAttributes = attributes;
        UnsignedAttributeCount = unsignedAttributes;
        Trust = trust ?? PdfSignatureTrustReport.Disabled;
        Timestamp = timestamp ?? PdfSignatureTimestampReport.Disabled;
    }
    public int SignerIndex { get; }
    public PdfCmsIntegrityStatus Status { get; }
    public string? DigestAlgorithm { get; }
    public string? SignatureAlgorithm { get; }
    public string? SignerIdentifier { get; }
    public PdfSignerCertificateInfo? Certificate { get; }
    public bool HasSignedAttributes { get; }
    public int UnsignedAttributeCount { get; }
    public PdfSignatureTrustReport Trust { get; }
    public PdfSignatureTimestampReport Timestamp { get; }
    public string? DiagnosticReason => Status is PdfCmsIntegrityStatus.Verified ? null : Status.ToString();
    public string? DiagnosticFeatureId => DiagnosticReason is null ? null : "PDF-052";
}

public sealed class PdfSignatureVerificationInfo
{
    internal PdfSignatureVerificationInfo(int index, PdfCmsIntegrityStatus status, PdfCmsSignerIntegrity[] signers,
        PdfDocumentTimestampReport? documentTimestamp = null)
    { SignatureIndex = index; CmsIntegrity = status; Signers = Array.AsReadOnly(signers); DocumentTimestamp = documentTimestamp; }
    public int SignatureIndex { get; }
    public PdfCmsIntegrityStatus CmsIntegrity { get; }
    public IReadOnlyList<PdfCmsSignerIntegrity> Signers { get; }
    public PdfDocumentTimestampReport? DocumentTimestamp { get; }
    public string? DiagnosticReason => CmsIntegrity is PdfCmsIntegrityStatus.AllSignersVerified or PdfCmsIntegrityStatus.NotEvaluated
        ? null : CmsIntegrity.ToString();
    public string? DiagnosticFeatureId => DiagnosticReason is null ? null : "PDF-052";
    public string Trust => "NotEvaluated";
    public string Revocation => "NotEvaluated";
    public string TrustedTime => "NotEvaluated";
    public string PermittedChanges => "NotEvaluated";
}

public sealed class PdfSignatureVerificationReport
{
    internal PdfSignatureVerificationReport(PdfSignatureInventory inventory, PdfSignatureVerificationInfo[] signatures,
        PdfEmbeddedValidationEvidenceReport? embeddedEvidence = null)
    { Inventory = inventory; Signatures = Array.AsReadOnly(signatures); EmbeddedEvidence = embeddedEvidence; }
    public PdfSignatureInventory Inventory { get; }
    public IReadOnlyList<PdfSignatureVerificationInfo> Signatures { get; }
    public PdfEmbeddedValidationEvidenceReport? EmbeddedEvidence { get; }
    public string Profile => "DER detached id-data; SHA-256/384/512; RSA PKCS#1 v1.5, 2048–8192 bits";
    public string Trust => "NotEvaluated";
    public string Revocation => "NotEvaluated";
    public string TrustedTime => "NotEvaluated";
    public string PermittedChanges => "NotEvaluated";
}
