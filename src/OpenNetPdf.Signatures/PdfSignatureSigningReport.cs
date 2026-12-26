namespace OpenNetPdf;

public sealed class PdfSignatureSigningReport
{
    internal PdfSignatureSigningReport(string field, int keyBits, PdfSignatureAppendFacts facts,
        int reserved, int used, PdfSignatureVerificationReport verification, PdfSignatureSigningIo io, bool cleanup,
        PdfExistingSignatureSigningPolicy policy, PdfPriorApprovalSignatureInfo[] priorSignatures, PdfSignatureTimestampReport? timestamp = null)
    {
        FieldName = field; KeySizeBits = keyBits; SourceLength = facts.SourceLength; FileLength = facts.FileLength;
        SignedRevision = 0; ContentsReservedBytes = reserved; ContentsUsedBytes = used;
        ByteRanges = Array.AsReadOnly(new[] { new PdfSignatureByteSpan(0, facts.GapStart),
            new PdfSignatureByteSpan(facts.GapEnd, facts.FileLength - facts.GapEnd) });
        FinalVerification = verification; LinearizationInvalidated = facts.LinearizationInvalidated;
        ScratchReadBytes = io.ReadBytes; ScratchWrittenBytes = io.WrittenBytes; ScratchSeekCount = io.Seeks;
        DestinationPasses = 1; CleanupFailed = cleanup;
        ExistingSignatures = policy; PriorSignatures = Array.AsReadOnly(priorSignatures);
        Timestamp = timestamp ?? PdfSignatureTimestampReport.Disabled;
    }
    public string FieldName { get; }
    public string Profile => PriorSignatures.Count == 0
        ? "PDF 1.7 first approval; adbe.pkcs7.detached; SHA-256/RSA PKCS#1 v1.5"
        : "PDF 1.7 successive approval; adbe.pkcs7.detached; SHA-256/RSA PKCS#1 v1.5";
    public string HashAlgorithm => "SHA-256";
    public int KeySizeBits { get; }
    public long SourceLength { get; }
    public long FileLength { get; }
    public int SignedRevision { get; }
    public int ContentsReservedBytes { get; }
    public int ContentsUsedBytes { get; }
    public IReadOnlyList<PdfSignatureByteSpan> ByteRanges { get; }
    public int ProviderCalls => 1;
    public long ScratchReadBytes { get; }
    public long ScratchWrittenBytes { get; }
    public long ScratchSeekCount { get; }
    public int DestinationPasses { get; }
    public bool LinearizationInvalidated { get; }
    public PdfSignatureVerificationReport FinalVerification { get; }
    public PdfSignatureCoverage FinalCoverage => PdfSignatureCoverage.WholeRevisionExceptContents;
    public PdfCmsIntegrityStatus FinalIntegrity => PdfCmsIntegrityStatus.AllSignersVerified;
    public bool CleanupFailed { get; }
    public PdfExistingSignatureSigningPolicy ExistingSignatures { get; }
    public IReadOnlyList<PdfPriorApprovalSignatureInfo> PriorSignatures { get; }
    public long PreservedPrefixBytes => SourceLength;
    public bool OriginalPrefixPreserved => true;
    public PdfSignatureTimestampReport Timestamp { get; }
    public int TimestampProviderCalls => Timestamp.Status == PdfTimestampIntegrityStatus.NotEvaluated ? 0 : 1;
    public string Trust => "NotEvaluated";
    public string Revocation => "NotEvaluated";
    public string TrustedTime => "NotEvaluated";
    public string PermittedChanges => "NotEvaluated";
}
