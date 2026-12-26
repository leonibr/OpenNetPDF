namespace OpenNetPdf;

public enum PdfDocumentTimestampStatus
{
    NotEvaluated, Unsupported, Malformed, ImprintMismatch, IncompleteCoverage, PolicyNotAccepted,
    UntrustedTsa, RevocationNotEstablished, ChronologyNotEstablished, EstablishedAtUpperBound
}
public enum PdfDocumentTimestampSealStatus { NotEstablished, Sealed, LaterUnsealed }
public enum PdfDocumentTimestampIntervalRelation { NotEvaluated, DisjointIncreasing, Overlapping, Contradictory }
public sealed record PdfDocumentTimestampEvidenceSeal(int StoreIndex, int? ReferenceIndex,
    int? ArtifactIndex, int CoveredMembershipRevision, PdfDocumentTimestampSealStatus Status);

/// <summary>Conditional TSA-policy findings, separate from approval integrity and modification acceptance.</summary>
public sealed class PdfDocumentTimestampReport
{
    internal PdfDocumentTimestampReport(PdfSignatureInfo info, PdfDocumentTimestampStatus status,
        PdfSignatureTimestampReport token, PdfSignatureTrustReport? trust, DateTimeOffset? caller,
        DateTimeOffset? effective, DateTimeOffset? generation, DateTimeOffset? lower, DateTimeOffset? upper,
        PdfDocumentTimestampEvidenceSeal[] seals, int[] embeddedPathMaterial,
        PdfDocumentTimestampTrustTimeMode timeMode)
    {
        Definition = info.Definition; Coverage = info.Coverage; CoveredRevision = info.CoveredRevision;
        CoveredEnd = info.CoveredEnd; HasLaterBytes = info.HasLaterBytes; Status = status; Token = token;
        Trust = trust ?? PdfSignatureTrustReport.Disabled; CallerEvaluationTime = caller; EffectiveEvaluationTime = effective;
        GenerationTime = generation; IntervalLower = lower; IntervalUpper = upper; SealedEvidence = Array.AsReadOnly(seals);
        EmbeddedPathMaterialIndices = Array.AsReadOnly(embeddedPathMaterial); TrustTimeMode = timeMode;
    }
    public PdfSignatureDefinition Definition { get; }
    public PdfSignatureCoverage Coverage { get; }
    public int? CoveredRevision { get; }
    public long CoveredEnd { get; }
    public bool HasLaterBytes { get; }
    public PdfDocumentTimestampStatus Status { get; }
    public PdfSignatureTimestampReport Token { get; }
    public PdfSignatureTrustReport Trust { get; }
    public DateTimeOffset? CallerEvaluationTime { get; }
    public DateTimeOffset? EffectiveEvaluationTime { get; }
    public DateTimeOffset? GenerationTime { get; }
    public DateTimeOffset? IntervalLower { get; }
    public DateTimeOffset? IntervalUpper { get; }
    public IReadOnlyList<PdfDocumentTimestampEvidenceSeal> SealedEvidence { get; }
    /// <summary>Sealed embedded certificate definitions whose exact DER occurs on the actual selected TSA path.</summary>
    public IReadOnlyList<int> EmbeddedPathMaterialIndices { get; }
    public PdfDocumentTimestampTrustTimeMode TrustTimeMode { get; }
    public PdfDocumentTimestampIntervalRelation RelationToPrevious { get; internal set; }
    public string RequestBinding => "NotEvaluated";
    public string PadesConformance => "NotEvaluated";
    public string PermittedChanges => "NotEvaluated";
    public string? DiagnosticFeatureId => Status == PdfDocumentTimestampStatus.EstablishedAtUpperBound ? null : "PDF-052";
}
