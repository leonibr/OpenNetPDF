namespace PdfLibrary;

public enum PdfSignatureRevocationStatus
{
    NotEvaluated, NoRevocationReported, Revoked, Unknown, ConflictingEvidence,
    NoRevocationReportedForSelectedPathAtSuppliedTime
}
public enum PdfRevocationEvidenceAuthentication { NotEvaluated, Authenticated, SignatureMismatch, UnauthorizedIssuer, ProviderUnavailable, UnauthorizedResponder }
public enum PdfRevocationEvidenceApplicability { NotEvaluated, Applicable, IssuerMismatch, Unsupported }
public enum PdfRevocationEvidenceFreshness { NotEvaluated, Fresh, Stale, Future }
public enum PdfRevocationEvidenceSignedStatus { NotEvaluated, NoRevocationReported, Revoked, Unknown }
public enum PdfOcspResponderAuthorization { NotEvaluated, Issuer, DelegatedNoCheck, DelegatedCrl }
public enum PdfSignatureRevocationReason
{
    None, PolicyNotRequested, PathNotTrusted, TrustAnchorExcluded, MalformedEvidence, UnsupportedProfile,
    IssuerBindingUnavailable, UnauthorizedIssuer, UnauthorizedResponder, EvidenceSignatureMismatch, UnknownStatus,
    StaleEvidence, FutureEvidence, NoApplicableEvidence, ConflictingEvidence, ProviderUnavailable,
    AmbiguousEvidence, ResponderRevocationUnavailable, NonceMismatch
}

/// <summary>Detached findings about one supplied artifact's assertion for one selected target. No raw evidence escapes.</summary>
public sealed class PdfRevocationArtifactReport
{
    internal PdfRevocationArtifactReport(int index, PdfRevocationEvidenceAuthentication authentication,
        PdfRevocationEvidenceApplicability applicability, PdfRevocationEvidenceSignedStatus signedStatus,
        PdfRevocationEvidenceFreshness freshness, PdfSignatureRevocationReason reason,
        DateTimeOffset? thisUpdate, DateTimeOffset? nextUpdate, DateTimeOffset? expiry,
        DateTimeOffset? revoked, int? reasonCode, PdfSignatureRevocationEvidenceKind kind = PdfSignatureRevocationEvidenceKind.Crl,
        DateTimeOffset? producedAt = null, bool policyDerivedExpiry = false,
        PdfOcspResponderAuthorization responderAuthorization = PdfOcspResponderAuthorization.NotEvaluated,
        PdfSignatureRevocationStatus? responderRevocation = null, int[]? responderEvidence = null, int? embeddedArtifactIndex = null)
    { EvidenceIndex = index; Authentication = authentication; Applicability = applicability; SignedStatus = signedStatus;
        Freshness = freshness; Reason = reason; ThisUpdate = thisUpdate; NextUpdate = nextUpdate;
        PolicyExpiry = expiry; RevocationTime = revoked; ReasonCode = reasonCode; Kind = kind;
        ProducedAt = producedAt; PolicyDerivedExpiry = policyDerivedExpiry; ResponderAuthorization = responderAuthorization;
        ResponderRevocation = responderRevocation; ResponderEvidenceIndices = Array.AsReadOnly(responderEvidence ?? Array.Empty<int>());
        EmbeddedArtifactIndex = embeddedArtifactIndex; }
    public int EvidenceIndex { get; }
    public int? EmbeddedArtifactIndex { get; }
    public PdfSignatureRevocationEvidenceKind Kind { get; }
    public PdfRevocationEvidenceAuthentication Authentication { get; }
    public PdfRevocationEvidenceApplicability Applicability { get; }
    public PdfRevocationEvidenceSignedStatus SignedStatus { get; }
    public PdfRevocationEvidenceFreshness Freshness { get; }
    public PdfSignatureRevocationReason Reason { get; }
    public DateTimeOffset? ThisUpdate { get; }
    public DateTimeOffset? NextUpdate { get; }
    public DateTimeOffset? PolicyExpiry { get; }
    public DateTimeOffset? ProducedAt { get; }
    /// <summary>True when OCSP omitted nextUpdate and the reported expiry is supplied maximum-age policy alone.</summary>
    public bool PolicyDerivedExpiry { get; }
    public PdfOcspResponderAuthorization ResponderAuthorization { get; }
    public PdfSignatureRevocationStatus? ResponderRevocation { get; }
    public IReadOnlyList<int> ResponderEvidenceIndices { get; }
    public DateTimeOffset? RevocationTime { get; }
    public int? ReasonCode { get; }
    public string? DiagnosticFeatureId => Reason == PdfSignatureRevocationReason.None ? null : "PDF-052";
}

public sealed class PdfRevocationTargetReport
{
    internal PdfRevocationTargetReport(int index, DateTimeOffset time, PdfSignatureRevocationStatus status,
        PdfSignatureRevocationReason reason, PdfRevocationArtifactReport[] artifacts,
        PdfRevocationProviderCallStatus providerStatus = PdfRevocationProviderCallStatus.NotRequested,
        int providerCalls = 0, int[]? providerEvidence = null, string purpose = "DocumentSignerPath")
    { PathCertificateIndex = index; EvaluationTime = time; Status = status; Reason = reason; Artifacts = Array.AsReadOnly(artifacts);
        ProviderStatus = providerStatus; ProviderCalls = providerCalls; ProviderEvidenceIndices = Array.AsReadOnly(providerEvidence ?? Array.Empty<int>()); Purpose = purpose; }
    public int PathCertificateIndex { get; }
    public string Purpose { get; }
    public DateTimeOffset EvaluationTime { get; }
    public PdfSignatureRevocationStatus Status { get; }
    public PdfSignatureRevocationReason Reason { get; }
    public IReadOnlyList<PdfRevocationArtifactReport> Artifacts { get; }
    public PdfRevocationProviderCallStatus ProviderStatus { get; }
    public int ProviderCalls { get; }
    public IReadOnlyList<int> ProviderEvidenceIndices { get; }
}

/// <summary>Offline assertions at caller policy time, independent of integrity, coverage and trusted signing time.</summary>
public sealed class PdfSignatureRevocationReport
{
    internal static readonly PdfSignatureRevocationReport Disabled = new(PdfSignatureRevocationStatus.NotEvaluated,
        null, PdfSignatureRevocationReason.PolicyNotRequested, Array.Empty<PdfRevocationTargetReport>());
    internal PdfSignatureRevocationReport(PdfSignatureRevocationStatus status, DateTimeOffset? time,
        PdfSignatureRevocationReason reason, PdfRevocationTargetReport[] targets)
    { Status = status; EvaluationTime = time; Reason = reason; Targets = Array.AsReadOnly(targets); }
    public PdfSignatureRevocationStatus Status { get; }
    public DateTimeOffset? EvaluationTime { get; }
    public PdfSignatureRevocationReason Reason { get; }
    public IReadOnlyList<PdfRevocationTargetReport> Targets { get; }
    public string TrustedTime => "NotEvaluated";
    public string PermittedChanges => "NotEvaluated";
}
