namespace OpenNetPdf;

public enum PdfEmbeddedEvidenceKind { Certificate, Crl, Ocsp, Timestamp }
public enum PdfEmbeddedIdentifierStatus { NotEvaluated, Computed, ProviderUnavailable }
public sealed record PdfEmbeddedSignatureIdentifier(int SignatureIndex, PdfSignatureDefinition Definition,
    string? Identifier, PdfEmbeddedIdentifierStatus Status);
public enum PdfEmbeddedEvidenceReason
{
    None, MissingStore, MissingProfile, UnsupportedProfile, InvalidStoreShape, InvalidArrayShape,
    IndirectStreamRequired, ExternalDataUnsupported, UnsupportedFilter, InvalidVriKey,
    MissingSignatureAssociation, AmbiguousSignatureAssociation, UnprovenContents, InvalidChronology,
    InvalidMembership, TimestampNotEvaluated, MalformedArtifact
}
public sealed record PdfEmbeddedEvidenceStore(int Index, int RevisionIndex, PdfSignatureDefinition? Definition, PdfEmbeddedEvidenceReason Reason)
{
    public string? DiagnosticFeatureId => Reason == PdfEmbeddedEvidenceReason.None ? null : "PDF-052";
}
/// <summary>FirstReferencedRevision is unknown for older definitions when historical stores were not selected.</summary>
public sealed record PdfEmbeddedEvidenceArtifact(int Index, PdfSignatureDefinition Definition, int? FirstReferencedRevision,
    PdfEmbeddedEvidenceKind Kind, long EncodedBytes, long DecodedBytes, PdfEmbeddedEvidenceReason Reason,
    bool EligibleForPolicy, bool ConsumedAsIntermediate, bool ConsumedForRevocation, int EarliestSelectedReferenceRevision)
{
    public int DefiningRevision => Definition.RevisionIndex;
    public string? DiagnosticFeatureId => Reason == PdfEmbeddedEvidenceReason.None ? null : "PDF-052";
}
public sealed record PdfEmbeddedEvidenceReference(int Index, int StoreIndex, int? VriIndex,
    PdfEmbeddedEvidenceKind Kind, int? ArtifactIndex, PdfSignatureDefinition? Definition, string Slot, PdfEmbeddedEvidenceReason Reason)
{
    public string? DiagnosticFeatureId => Reason == PdfEmbeddedEvidenceReason.None ? null : "PDF-052";
}
public sealed class PdfEmbeddedVriEntry
{
    internal PdfEmbeddedVriEntry(int index, int store, string key, PdfEmbeddedEvidenceReason reason,
        int[] signatures, int[] references, string? time, bool timestamp)
    { Index = index; StoreIndex = store; Key = key; Reason = reason; SignatureIndices = Array.AsReadOnly(signatures);
        ReferenceIndices = Array.AsReadOnly(references); ClaimedTime = time; HasTimestamp = timestamp; }
    public int Index { get; }
    public int StoreIndex { get; }
    public string Key { get; }
    public PdfEmbeddedEvidenceReason Reason { get; }
    public string? DiagnosticFeatureId => Reason == PdfEmbeddedEvidenceReason.None ? null : "PDF-052";
    public IReadOnlyList<int> SignatureIndices { get; }
    public IReadOnlyList<int> ReferenceIndices { get; }
    public string? ClaimedTime { get; }
    public bool HasTimestamp { get; }
    public string TimestampAuthentication => "NotEvaluated";
}
public sealed class PdfEmbeddedValidationEvidenceReport
{
    internal PdfEmbeddedValidationEvidenceReport(PdfEmbeddedEvidenceStore[] stores, PdfEmbeddedEvidenceArtifact[] artifacts,
        PdfEmbeddedEvidenceReference[] references, PdfEmbeddedVriEntry[] vri, PdfEmbeddedSignatureIdentifier[] identifiers)
    { Stores = Array.AsReadOnly(stores); Artifacts = Array.AsReadOnly(artifacts); References = Array.AsReadOnly(references);
        VriEntries = Array.AsReadOnly(vri); SignatureIdentifiers = Array.AsReadOnly(identifiers); }
    public IReadOnlyList<PdfEmbeddedEvidenceStore> Stores { get; }
    public IReadOnlyList<PdfEmbeddedEvidenceArtifact> Artifacts { get; }
    public IReadOnlyList<PdfEmbeddedEvidenceReference> References { get; }
    public IReadOnlyList<PdfEmbeddedVriEntry> VriEntries { get; }
    public IReadOnlyList<PdfEmbeddedSignatureIdentifier> SignatureIdentifiers { get; }
    public string PadesConformance => "NotEvaluated";
    public string TrustedExistenceTime => "NotEvaluated";
}
