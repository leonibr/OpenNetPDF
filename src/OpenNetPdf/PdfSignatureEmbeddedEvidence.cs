namespace OpenNetPdf;

internal enum EmbeddedEvidenceKind { Certificate, Crl, Ocsp, Timestamp }
internal enum EmbeddedEvidenceReason
{
    None, MissingStore, MissingProfile, UnsupportedProfile, InvalidStoreShape, InvalidArrayShape,
    IndirectStreamRequired, ExternalDataUnsupported, UnsupportedFilter, InvalidVriKey,
    MissingSignatureAssociation, AmbiguousSignatureAssociation, UnprovenContents, InvalidChronology,
    InvalidMembership, TimestampNotEvaluated, MalformedArtifact
}
internal sealed record EmbeddedSignatureBinding(int SignatureIndex, PdfSignatureDefinition Definition, string Identifier);
internal sealed record PdfEmbeddedEvidenceRequest(bool Historical, int Stores, int VriEntries, int Artifacts,
    int CertificateBytes, int CrlBytes, int OcspBytes, int TimestampBytes, long DecodedBytes,
    int References, int Depth, EmbeddedSignatureBinding[] Bindings, Action? ChronologyStep = null);
internal sealed record EmbeddedPhysicalExtent(long Offset, long Length, bool Proven);
internal sealed record EmbeddedStore(int Index, int RevisionIndex, PdfSignatureDefinition? Definition, EmbeddedEvidenceReason Reason)
{
    internal EmbeddedPhysicalExtent[] Extents { get; init; } = [];
}
internal sealed class EmbeddedArtifact(int index, PdfSignatureDefinition definition, int referenced, EmbeddedEvidenceKind kind)
{
    internal readonly int Index = index;
    internal readonly PdfSignatureDefinition Definition = definition;
    internal int FirstReferencedRevision = referenced;
    internal readonly EmbeddedEvidenceKind Kind = kind;
    internal long EncodedBytes;
    internal byte[]? Bytes;
    internal EmbeddedEvidenceReason Reason;
}
internal sealed record EmbeddedReference(int Index, int StoreIndex, int? VriIndex, EmbeddedEvidenceKind Kind,
    int? ArtifactIndex, PdfSignatureDefinition? Definition, string Slot, EmbeddedEvidenceReason Reason);
internal sealed record EmbeddedVri(int Index, int StoreIndex, string Key, EmbeddedEvidenceReason Reason,
    int[] SignatureIndices, int[] ReferenceIndices, string? ClaimedTime, bool HasTimestamp);
internal sealed record PdfEmbeddedEvidenceAcquisition(EmbeddedStore[] Stores, EmbeddedArtifact[] Artifacts,
    EmbeddedReference[] References, EmbeddedVri[] VriEntries);
