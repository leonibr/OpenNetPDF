namespace PdfLibrary;

public enum PdfSignatureCoverage { UnsignedPlaceholder, InvalidByteRange, PartialCoverage, WholeRevisionExceptContents }
public enum PdfSignatureIntegrityStatus { NotEvaluated }
public enum PdfSignatureByteRangeValueKind { Integer, Number, Reference, Other }
public sealed record PdfSignatureByteRangeValue(PdfSignatureByteRangeValueKind Kind, long? Integer, string? NumericToken);

public sealed record PdfSignatureByteSpan(long Offset, long Length);
public sealed record PdfSignatureDefinition(int RevisionIndex, long ObjectNumber, int Generation,
    long PhysicalOffset, long? ObjectStreamMember, string DirectSlot);
public sealed record PdfSignatureRevision(int RevisionIndex, long XrefOffset, long EofTokenEnd, long WhitespaceEnd);

/// <summary>One referenced signature/placeholder in one admitted historical view.</summary>
public sealed class PdfSignatureInfo
{
    internal PdfSignatureInfo(int revision, PdfSignatureDefinition definition, string? field, string role,
        string? filter, string? subfilter, string? name, string? reason, string? location, string? time,
        bool references, string[] transforms, PdfSignatureCoverage coverage, PdfSignatureByteSpan[] ranges,
        PdfSignatureByteSpan[] excluded, long? contentsOffset, long? contentsLength, bool directHex, long contentsBytes,
        int? coveredRevision, long coveredEnd, long sourceLength, string? diagnostic,
        PdfSignatureByteRangeValue[]? declaredRanges = null, bool byteRangeIsDirectArray = false)
    {
        RevisionIndex = revision; Definition = definition; FieldPath = field; Role = role;
        Filter = filter; SubFilter = subfilter; ClaimedName = name; Reason = reason; Location = location; ClaimedSigningTime = time;
        HasReferences = references; TransformMethods = System.Array.AsReadOnly(transforms); Coverage = coverage;
        ByteRanges = System.Array.AsReadOnly(ranges); ExcludedIntervals = System.Array.AsReadOnly(excluded);
        ContentsTokenOffset = contentsOffset; ContentsTokenLength = contentsLength; ContentsIsDirectHex = directHex;
        ContentsDecodedBytes = contentsBytes; CoveredRevision = coveredRevision; CoveredEnd = coveredEnd;
        CurrentSourceLength = sourceLength; HasLaterBytes = coveredEnd < sourceLength;
        CurrentWholeCoverage = coverage == PdfSignatureCoverage.WholeRevisionExceptContents && coveredEnd == sourceLength;
        DiagnosticReason = diagnostic;
        DeclaredByteRangeValues = System.Array.AsReadOnly(declaredRanges ?? []); ByteRangeIsDirectArray = byteRangeIsDirectArray;
    }
    public int RevisionIndex { get; }
    public PdfSignatureDefinition Definition { get; }
    internal PdfSignatureDefinition? FieldDefinition { get; init; }
    /// <summary>The observed PDF dictionary name; observation does not select a supported verification profile.</summary>
    public string? DictionaryType { get; internal init; }
    public string? FieldPath { get; }
    public string Role { get; }
    public string? Filter { get; }
    public string? SubFilter { get; }
    public string? ClaimedName { get; }
    public string? Reason { get; }
    public string? Location { get; }
    /// <summary>An untrusted stored claim, never a trusted signing time.</summary>
    public string? ClaimedSigningTime { get; }
    public bool HasReferences { get; }
    public IReadOnlyList<string> TransformMethods { get; }
    public PdfSignatureCoverage Coverage { get; }
    public IReadOnlyList<PdfSignatureByteSpan> ByteRanges { get; }
    public IReadOnlyList<PdfSignatureByteRangeValue> DeclaredByteRangeValues { get; }
    public bool ByteRangeIsDirectArray { get; }
    public IReadOnlyList<PdfSignatureByteSpan> ExcludedIntervals { get; }
    public long? ContentsTokenOffset { get; }
    public long? ContentsTokenLength { get; }
    public bool ContentsIsDirectHex { get; }
    public long ContentsDecodedBytes { get; }
    public int? CoveredRevision { get; }
    public long CoveredEnd { get; }
    public long CurrentSourceLength { get; }
    public bool HasLaterBytes { get; }
    public bool CurrentWholeCoverage { get; }
    public string? DiagnosticReason { get; }
    public string? DiagnosticFeatureId => DiagnosticReason is null ? null : "PDF-052";
    public PdfSignatureIntegrityStatus CmsIntegrity => PdfSignatureIntegrityStatus.NotEvaluated;
    public string Trust => "NotEvaluated";
    public string Revocation => "NotEvaluated";
    public string TrustedTime => "NotEvaluated";
    public string PermittedChanges => "NotEvaluated";
}

public sealed class PdfSignatureInventory
{
    internal PdfSignatureInventory(long length, PdfSignatureRevision[] revisions, PdfSignatureInfo[] signatures, PdfSecurityInfo? security)
    { CurrentSourceLength = length; Revisions = System.Array.AsReadOnly(revisions); Signatures = System.Array.AsReadOnly(signatures); Security = security; }
    public long CurrentSourceLength { get; }
    public IReadOnlyList<PdfSignatureRevision> Revisions { get; }
    public IReadOnlyList<PdfSignatureInfo> Signatures { get; }
    public PdfSecurityInfo? Security { get; }
    public string Scope => "Referenced AcroForm signature fields and catalog permissions in every admitted revision; one item per historical reference. Unreferenced objects are outside inventory. Empty inventory is not forensic absence.";
}
