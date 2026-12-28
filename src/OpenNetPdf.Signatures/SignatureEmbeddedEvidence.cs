using System.Formats.Asn1;
using System.Security.Cryptography;

namespace OpenNetPdf;

internal static class SignatureEmbeddedEvidence
{
    internal static async ValueTask<PdfEmbeddedValidationEvidenceReport> AcquireAsync(PdfSignatureIntegrityContext context,
        SignatureEmbeddedSettings settings, SignatureBudget budget, SignatureTrustSession? trust,
        Action<SignatureEmbeddedDocumentMaterial>? documentMaterial = null, Action? chronologyStep = null)
    {
        int count = context.Inventory.Signatures.Count;
        budget.Reserve(256L + 16L * count); budget.Work(count);
        var identifiers = new PdfEmbeddedSignatureIdentifier[count];
        for (int index = 0; index < count; index++)
        {
            budget.Reserve(128);
            identifiers[index] = new(index, context.Inventory.Signatures[index].Definition, null, PdfEmbeddedIdentifierStatus.NotEvaluated);
        }
        budget.Reserve(256); var cache = new Dictionary<PdfSignatureDefinition, string?>(); var bindings = new List<EmbeddedSignatureBinding>();
        long hashed = 0;
        foreach (var candidate in context.Candidates)
        {
            budget.Work(1); var info = candidate.Info;
            if (!info.ContentsIsDirectHex || info.ContentsTokenOffset is null || info.ContentsTokenLength is null
                || info.Definition.ObjectStreamMember is not null) continue;
            if (!cache.TryGetValue(info.Definition, out var identifier))
            {
                var contents = candidate.Contents;
                if (contents.Length > settings.IdentifierBytes - hashed) throw budget.Limit("MaxEmbeddedIdentifierBytes");
                hashed += contents.Length; identifier = Identifier(contents, budget);
                budget.Reserve(192); budget.Work(1); cache.Add(info.Definition, identifier);
            }
            budget.Reserve(128);
            identifiers[candidate.Index] = new(candidate.Index, info.Definition, identifier,
                identifier is null ? PdfEmbeddedIdentifierStatus.ProviderUnavailable : PdfEmbeddedIdentifierStatus.Computed);
            if (identifier is not null) { budget.Reserve(96); budget.Add(bindings, new(candidate.Index, info.Definition, identifier)); }
        }
        budget.Reserve(128L + 8L * bindings.Count); budget.Work(bindings.Count);
        var request = new PdfEmbeddedEvidenceRequest(settings.Historical, settings.Stores, settings.VriEntries, settings.Artifacts,
            Math.Min(settings.CertificateBytes, budget.Limits.CertificateBytes), settings.CrlBytes, settings.OcspBytes,
            settings.TimestampBytes, settings.DecodedBytes, settings.References, settings.Depth, bindings.ToArray(), chronologyStep);
        var acquired = await context.AcquireEmbeddedEvidenceAsync(request).ConfigureAwait(false);
        budget.Reserve(512L + 16L * (acquired.Stores.Length + acquired.Artifacts.Length + acquired.References.Length + acquired.VriEntries.Length));
        var stores = new PdfEmbeddedEvidenceStore[acquired.Stores.Length];
        var artifacts = new PdfEmbeddedEvidenceArtifact[acquired.Artifacts.Length];
        var references = new PdfEmbeddedEvidenceReference[acquired.References.Length];
        var vri = new PdfEmbeddedVriEntry[acquired.VriEntries.Length];
        budget.Reserve(64L + 8L * acquired.Artifacts.Length);
        var certificates = new CmsCertificate?[acquired.Artifacts.Length];
        budget.Reserve(64L + acquired.Artifacts.Length); var eligible = new bool[acquired.Artifacts.Length];
        foreach (var occurrence in acquired.References)
        {
            budget.Work(1);
            // A malformed/advisory VRI never grants eligibility. A separate valid
            // same-view global DSS membership may independently supply a candidate.
            if (occurrence.VriIndex is null && occurrence.Reason == EmbeddedEvidenceReason.None && occurrence.ArtifactIndex is { } artifact)
                eligible[artifact] = true;
        }
        foreach (var store in acquired.Stores)
        { budget.Work(1); budget.Reserve(192); stores[store.Index] = new(store.Index, store.RevisionIndex, store.Definition, Reason(store.Reason)); }
        foreach (var artifact in acquired.Artifacts)
        {
            budget.Work(1); var reason = Reason(artifact.Reason); CmsCertificate? certificate = null;
            if (reason == PdfEmbeddedEvidenceReason.None && artifact.Bytes is { } bytes)
            {
                try
                {
                    SignatureDer.Preflight(bytes, budget, AsnEncodingRules.DER);
                    var input = SignatureDer.Reader(bytes, budget); input.ReadSequence(); input.ThrowIfNotEmpty();
                    if (artifact.Kind == EmbeddedEvidenceKind.Certificate)
                    {
                        budget.Certificate(bytes.Length); certificate = SignatureCms.TrustCertificate(bytes, budget);
                        if (certificate.KeyFailure is not null || !SignatureCms.TrustCertificateProfile(certificate, budget))
                            reason = PdfEmbeddedEvidenceReason.UnsupportedProfile;
                    }
                }
                catch (AsnContentException) { reason = PdfEmbeddedEvidenceReason.MalformedArtifact; }
                catch (CmsFault failure) { reason = failure.Status == PdfCmsIntegrityStatus.UnsupportedProfile
                    ? PdfEmbeddedEvidenceReason.UnsupportedProfile : PdfEmbeddedEvidenceReason.MalformedArtifact; }
            }
            if (artifact.Kind == EmbeddedEvidenceKind.Timestamp && reason == PdfEmbeddedEvidenceReason.None)
                reason = PdfEmbeddedEvidenceReason.TimestampNotEvaluated;
            bool admitted = eligible[artifact.Index] && reason == PdfEmbeddedEvidenceReason.None && artifact.Bytes is not null;
            certificates[artifact.Index] = certificate;
            eligible[artifact.Index] = admitted;
            bool intermediate = false, revocation = false;
            if (admitted && trust is not null)
            {
                if (settings.Certificates && certificate is not null)
                { trust.IngestEmbeddedIntermediate(certificate); intermediate = true; }
                if (settings.Revocation && artifact.Kind is EmbeddedEvidenceKind.Crl or EmbeddedEvidenceKind.Ocsp)
                    revocation = trust.IngestEmbeddedRevocation(artifact.Bytes!, artifact.Kind == EmbeddedEvidenceKind.Crl
                        ? PdfSignatureRevocationEvidenceKind.Crl : PdfSignatureRevocationEvidenceKind.Ocsp, artifact.Index);
            }
            budget.Reserve(256);
            artifacts[artifact.Index] = new(artifact.Index, artifact.Definition,
                settings.Historical || artifact.Definition.RevisionIndex == 0 ? artifact.FirstReferencedRevision : null,
                (PdfEmbeddedEvidenceKind)artifact.Kind, artifact.EncodedBytes, artifact.Bytes?.LongLength ?? 0,
                reason, admitted, intermediate, revocation, artifact.FirstReferencedRevision);
        }
        foreach (var occurrence in acquired.References)
        {
            budget.Work(1); budget.Reserve(256);
            references[occurrence.Index] = new(occurrence.Index, occurrence.StoreIndex, occurrence.VriIndex,
                (PdfEmbeddedEvidenceKind)occurrence.Kind, occurrence.ArtifactIndex, occurrence.Definition, occurrence.Slot, Reason(occurrence.Reason));
        }
        documentMaterial?.Invoke(new(acquired, certificates, eligible, settings.Certificates, settings.Revocation));
        foreach (var entry in acquired.VriEntries)
        {
            budget.Work(1); budget.Reserve(256);
            vri[entry.Index] = new(entry.Index, entry.StoreIndex, entry.Key, Reason(entry.Reason), entry.SignatureIndices,
                entry.ReferenceIndices, entry.ClaimedTime, entry.HasTimestamp);
        }
        budget.Check(); budget.Reserve(160); return new(stores, artifacts, references, vri, identifiers);
    }

    private static PdfEmbeddedEvidenceReason Reason(EmbeddedEvidenceReason reason) => (PdfEmbeddedEvidenceReason)reason;

    private static string? Identifier(ReadOnlyMemory<byte> contents, SignatureBudget budget)
    {
        budget.Reserve(131072); byte[]? digest = null; IncrementalHash? hash = null; Exception? primary = null;
        try
        {
            digest = budget.Bytes(20); budget.Work(4096); budget.Check();
            hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1); budget.Check();
            budget.HashBytes(contents.Length);
            for (int at = 0; at < contents.Length;)
            {
                int take = Math.Min(1024, contents.Length - at); budget.Check();
                hash.AppendData(contents.Span.Slice(at, take)); at += take;
            }
            budget.Check();
            if (!hash.TryGetHashAndReset(digest, out int length) || length != 20) return null;
            budget.Check(); budget.Reserve(256); budget.Work(20); return Convert.ToHexString(digest);
        }
        catch (Exception error) when (error is CryptographicException or NotSupportedException) { return null; }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            Exception? cleanup = null;
            try { hash?.Dispose(); } catch (Exception error) { cleanup = error; }
            budget.Clear(digest); budget.Release(131072);
            if (primary is null && cleanup is not null)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cleanup).Throw();
        }
    }
}
