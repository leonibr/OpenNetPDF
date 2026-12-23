namespace PdfLibrary;

// Borrowed only for the same guarded operation. No source/COS/DER is detached into reports.
internal sealed record SignatureEmbeddedDocumentMaterial(PdfEmbeddedEvidenceAcquisition Acquisition,
    CmsCertificate?[] Certificates, bool[] Eligible, bool UseCertificates, bool UseRevocation);

internal sealed partial class SignatureDocumentTimestampSession
{
    private PdfDocumentTimestampEvidenceSeal[] Seals(PdfSignatureInfo info)
    {
        if (embedded is null) return [];
        var acquisition = embedded.Acquisition;
        budget.Reserve(128L + 8L * (acquisition.Stores.Length + acquisition.References.Length));
        var rows = new List<PdfDocumentTimestampEvidenceSeal>();
        EmbeddedStore? coveredStore = null;
        foreach (var candidate in acquisition.Stores)
        { Step(); if (candidate.RevisionIndex == info.CoveredRevision) { coveredStore = candidate; break; } }
        foreach (var store in acquisition.Stores)
        {
            Step(); bool proved = store.Reason == EmbeddedEvidenceReason.None && store.Extents.Length != 0
                && coveredStore is { Reason: EmbeddedEvidenceReason.None, Definition: not null }
                && store.Definition == coveredStore.Definition;
            bool later = false;
            foreach (var extent in store.Extents)
            {
                Step();
                if (!extent.Proven) proved = false;
                else
                {
                    if (extent.Offset >= info.CoveredEnd || extent.Length > info.CoveredEnd - extent.Offset) later = true;
                    if (!Covered(info, extent)) proved = false;
                }
            }
            if (coveredStore is not null)
                foreach (var extent in coveredStore.Extents) { Step(); if (!Covered(info, extent)) proved = false; }
            // Membership must come from the actual admitted view and its xref/EOF
            // extent; a physical definition's creation revision is not membership.
            if (info.CoveredRevision is not { } covered || store.RevisionIndex < covered) { later = true; proved = false; }
            var status = proved && info.Coverage == PdfSignatureCoverage.WholeRevisionExceptContents
                ? PdfDocumentTimestampSealStatus.Sealed : later ? PdfDocumentTimestampSealStatus.LaterUnsealed
                : PdfDocumentTimestampSealStatus.NotEstablished;
            budget.Reserve(128); budget.Add(rows, new(store.Index, null, null, store.RevisionIndex, status));
            foreach (var occurrence in acquisition.References)
            {
                Step(); if (occurrence.StoreIndex != store.Index) continue;
                var occurrenceStatus = occurrence.Reason == EmbeddedEvidenceReason.None ? status
                    : PdfDocumentTimestampSealStatus.NotEstablished;
                if (occurrenceStatus == PdfDocumentTimestampSealStatus.Sealed)
                {
                    bool member = false;
                    foreach (var actual in acquisition.References)
                    {
                        Step();
                        if (actual.StoreIndex != coveredStore!.Index || actual.Reason != EmbeddedEvidenceReason.None
                            || actual.ArtifactIndex != occurrence.ArtifactIndex || actual.Definition != occurrence.Definition
                            || actual.Kind != occurrence.Kind || actual.Slot != occurrence.Slot) continue;
                        if (actual.VriIndex is null && occurrence.VriIndex is null
                            || actual.VriIndex is { } a && occurrence.VriIndex is { } b
                            && acquisition.VriEntries[a].Key == acquisition.VriEntries[b].Key) { member = true; break; }
                    }
                    if (!member) occurrenceStatus = PdfDocumentTimestampSealStatus.NotEstablished;
                }
                budget.Reserve(128); budget.Add(rows, new(store.Index, occurrence.Index, occurrence.ArtifactIndex,
                    store.RevisionIndex, occurrenceStatus));
            }
        }
        budget.Reserve(64L + 8L * rows.Count); budget.Work(rows.Count); return rows.ToArray();
    }

    private int[] PathEmbeddedMaterial(CmsCertificate[] path, PdfDocumentTimestampEvidenceSeal[] seals)
    {
        if (embedded is null) return [];
        budget.Reserve(128); var indices = new List<int>();
        foreach (var artifact in embedded.Acquisition.Artifacts)
        {
            Step(); if (embedded.Certificates[artifact.Index] is not { } certificate) continue;
            bool sealedMember = false;
            foreach (var seal in seals)
            { Step(); if (seal.ArtifactIndex == artifact.Index && seal.Status == PdfDocumentTimestampSealStatus.Sealed) { sealedMember = true; break; } }
            if (!sealedMember) continue;
            foreach (var selected in path)
            {
                Step(); if (budget.Equal(selected.Der.Span, certificate.Der.Span)) { budget.Add(indices, artifact.Index); break; }
            }
        }
        budget.Reserve(64L + 4L * indices.Count); budget.Work(indices.Count); return indices.ToArray();
    }

    private bool Covered(PdfSignatureInfo info, EmbeddedPhysicalExtent extent)
    {
        if (!extent.Proven || extent.Offset < 0 || extent.Length < 0 || extent.Offset > info.CoveredEnd
            || extent.Length > info.CoveredEnd - extent.Offset) return false;
        long cursor = extent.Offset, end = cursor + extent.Length;
        foreach (var range in info.ByteRanges)
        {
            Step(); if (range.Offset > cursor) return false;
            if (range.Length > 0 && range.Offset + range.Length > cursor) cursor = range.Offset + range.Length;
            if (cursor >= end) return true;
        }
        return cursor >= end;
    }

    private void IngestSealed(SignatureTrustSession trust, PdfDocumentTimestampEvidenceSeal[] seals)
    {
        if (embedded is null) return;
        foreach (var artifact in embedded.Acquisition.Artifacts)
        {
            Step(); if (!embedded.Eligible[artifact.Index]) continue;
            bool sealedMember = false;
            foreach (var seal in seals)
            {
                Step(); if (seal.ArtifactIndex != artifact.Index || seal.ReferenceIndex is not { } index
                    || seal.Status != PdfDocumentTimestampSealStatus.Sealed) continue;
                // A valid global membership, independently of VRI association, is required.
                if (embedded.Acquisition.References[index].VriIndex is null) { sealedMember = true; break; }
            }
            if (!sealedMember) continue;
            if (embedded.UseCertificates && embedded.Certificates[artifact.Index] is { } certificate)
                trust.IngestEmbeddedIntermediate(certificate);
            if (embedded.UseRevocation && artifact.Kind is EmbeddedEvidenceKind.Crl or EmbeddedEvidenceKind.Ocsp)
                trust.IngestEmbeddedRevocation(artifact.Bytes!, artifact.Kind == EmbeddedEvidenceKind.Crl
                    ? PdfSignatureRevocationEvidenceKind.Crl : PdfSignatureRevocationEvidenceKind.Ocsp, artifact.Index);
        }
    }

    private bool DependenciesSealed(PdfSignatureTrustReport trust, int[] pathMaterial,
        PdfDocumentTimestampEvidenceSeal[] seals)
    {
        foreach (int index in pathMaterial) { Step(); if (!HasSealedGlobal(index)) return false; }
        foreach (var target in trust.RevocationDetails.Targets)
            foreach (var artifact in target.Artifacts)
            {
                Step();
                if (artifact.EmbeddedArtifactIndex is { } index
                    && artifact.Authentication == PdfRevocationEvidenceAuthentication.Authenticated
                    && artifact.Applicability == PdfRevocationEvidenceApplicability.Applicable
                    && artifact.Freshness == PdfRevocationEvidenceFreshness.Fresh
                    && artifact.SignedStatus == PdfRevocationEvidenceSignedStatus.NoRevocationReported
                    && !HasSealedGlobal(index)) return false;
            }
        return true;

        bool HasSealedGlobal(int index)
        {
            if (embedded is null || index < 0 || index >= embedded.Eligible.Length || !embedded.Eligible[index]) return false;
            foreach (var seal in seals)
            {
                Step();
                if (seal.ArtifactIndex == index && seal.ReferenceIndex is { } reference
                    && embedded.Acquisition.References[reference].VriIndex is null
                    && seal.Status == PdfDocumentTimestampSealStatus.Sealed) return true;
            }
            return false;
        }
    }
}
