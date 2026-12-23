using System.Security.Cryptography.X509Certificates;

namespace PdfLibrary;

public enum PdfSignaturePathStatus
{
    NotEvaluated, TrustedPathAtSuppliedTime, Untrusted, InvalidPath, UnsupportedProfile,
    UnsupportedPathMaterial, ProviderUnavailable
}

/// <summary>Detached selected-path findings. A supplied instant is policy input, not authenticated signing time.</summary>
public sealed class PdfSignatureTrustReport
{
    internal static readonly PdfSignatureTrustReport Disabled = new(PdfSignaturePathStatus.NotEvaluated,
        null, 0, null, X509ChainStatusFlags.NoError, "TrustNotRequested");
    internal PdfSignatureTrustReport(PdfSignaturePathStatus status, DateTimeOffset? time, int length,
        int? anchor, X509ChainStatusFlags flags, string? reason, PdfSignatureRevocationReport? revocation = null)
    { PathStatus = status; EvaluationTime = time; PathLength = length; ExplicitAnchorIndex = anchor;
        StatusFlags = flags; DiagnosticReason = reason; RevocationDetails = revocation ?? PdfSignatureRevocationReport.Disabled; }
    public PdfSignaturePathStatus PathStatus { get; }
    public DateTimeOffset? EvaluationTime { get; }
    public int PathLength { get; }
    public int? ExplicitAnchorIndex { get; }
    public X509ChainStatusFlags StatusFlags { get; }
    public string? DiagnosticReason { get; }
    public string? DiagnosticFeatureId => DiagnosticReason is null ? null : "PDF-052";
    public PdfSignatureRevocationReport RevocationDetails { get; }
    public string Revocation => RevocationDetails.Status.ToString();
    public string TrustedTime => "NotEvaluated";
    public string PermittedChanges => "NotEvaluated";
}
