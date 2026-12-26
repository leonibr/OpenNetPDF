namespace OpenNetPdf;

/// <summary>Cryptographic preservation facts; never acceptance of subsequent changes.</summary>
public sealed class PdfPriorApprovalSignatureInfo
{
    internal PdfPriorApprovalSignatureInfo(PdfSignatureInfo original, PdfSignatureInfo final, PdfCmsSignerIntegrity[] signers)
    {
        FieldName = original.FieldPath; SourceDefinition = original.Definition; FinalDefinition = final.Definition;
        FieldDefinition = original.FieldDefinition!; FinalFieldDefinition = final.FieldDefinition!;
        SourceCoverage = original.Coverage; Coverage = final.Coverage;
        SourceCoveredRevision = original.CoveredRevision; SourceCurrentWholeCoverage = original.CurrentWholeCoverage;
        CoveredEnd = final.CoveredEnd; CoveredRevision = final.CoveredRevision;
        CurrentWholeCoverage = final.CurrentWholeCoverage; HasLaterBytes = final.HasLaterBytes;
        ByteRanges = final.ByteRanges; Signers = Array.AsReadOnly(signers);
    }
    public string? FieldName { get; }
    public PdfSignatureDefinition SourceDefinition { get; }
    public PdfSignatureDefinition FinalDefinition { get; }
    public PdfSignatureDefinition FieldDefinition { get; }
    public PdfSignatureDefinition SourceFieldDefinition => FieldDefinition;
    public PdfSignatureDefinition FinalFieldDefinition { get; }
    public PdfSignatureCoverage SourceCoverage { get; }
    public PdfSignatureCoverage Coverage { get; }
    public int? SourceCoveredRevision { get; }
    public bool SourceCurrentWholeCoverage { get; }
    public PdfCmsIntegrityStatus Integrity => PdfCmsIntegrityStatus.AllSignersVerified;
    public IReadOnlyList<PdfCmsSignerIntegrity> Signers { get; }
    public long CoveredEnd { get; }
    public int? CoveredRevision { get; }
    public bool CurrentWholeCoverage { get; }
    public bool HasLaterBytes { get; }
    public IReadOnlyList<PdfSignatureByteSpan> ByteRanges { get; }
    public string Trust => "NotEvaluated";
    public string Revocation => "NotEvaluated";
    public string TrustedTime => "NotEvaluated";
    public string PermittedChanges => "NotEvaluated";
}
