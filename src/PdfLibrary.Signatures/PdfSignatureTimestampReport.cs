namespace PdfLibrary;

public enum PdfTimestampIntegrityStatus
{
    NotEvaluated, Absent, UnsupportedProfile, Malformed, BindingMismatch,
    Verified, SignatureMismatch, CryptoProviderUnavailable, ProviderRejected
}
public enum PdfTimestampRequestBinding { NotEvaluated, Matches, Mismatch }
public sealed record PdfTimestampAccuracy(long? Seconds, int? Milliseconds, int? Microseconds);

/// <summary>Token integrity and untrusted signed claims; never a trusted time or certificate path.</summary>
public sealed class PdfSignatureTimestampReport
{
    internal PdfSignatureTimestampReport(PdfTimestampIntegrityStatus status, PdfTimestampRequestBinding binding = PdfTimestampRequestBinding.NotEvaluated,
        bool? imprint = null, string? policy = null, string? serial = null, string? generation = null,
        PdfTimestampAccuracy? accuracy = null, bool ordering = false, bool nonce = false,
        PdfSignerCertificateInfo? signer = null, PdfCmsIntegrityStatus? tokenIntegrity = null)
    {
        Status = status; RequestBinding = binding; ImprintMatches = imprint; PolicyOid = policy; SerialNumber = serial;
        GenerationTime = generation; Accuracy = accuracy; Ordering = ordering; NoncePresent = nonce;
        SignerCertificate = signer; TokenIntegrity = tokenIntegrity;
    }
    internal static readonly PdfSignatureTimestampReport Disabled = new(PdfTimestampIntegrityStatus.NotEvaluated);
    internal static readonly PdfSignatureTimestampReport Missing = new(PdfTimestampIntegrityStatus.Absent);
    public PdfTimestampIntegrityStatus Status { get; }
    public PdfTimestampRequestBinding RequestBinding { get; }
    public bool? ImprintMatches { get; }
    public string? PolicyOid { get; }
    /// <summary>Hexadecimal DER INTEGER contents, preserving its signed representation.</summary>
    public string? SerialNumber { get; }
    /// <summary>Exact DER GeneralizedTime claim; no clock or trusted-time inference.</summary>
    public string? GenerationTime { get; }
    public PdfTimestampAccuracy? Accuracy { get; }
    public bool Ordering { get; }
    public bool NoncePresent { get; }
    public PdfSignerCertificateInfo? SignerCertificate { get; }
    public PdfCmsIntegrityStatus? TokenIntegrity { get; }
    public string Trust => "NotEvaluated";
    public string TrustedTime => "NotEvaluated";
    public string? DiagnosticReason => Status is PdfTimestampIntegrityStatus.Verified or PdfTimestampIntegrityStatus.Absent
        or PdfTimestampIntegrityStatus.NotEvaluated ? null : Status.ToString();
    public string? DiagnosticFeatureId => DiagnosticReason is null ? null : "PDF-052";
}
