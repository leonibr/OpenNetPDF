using System.Formats.Asn1;
using System.Security.Cryptography;

namespace PdfLibrary;

internal sealed partial class SignatureRevocationSession
{
    private PdfRevocationArtifactReport OcspArtifact(SignatureRevocationArtifact artifact, CmsCertificate[] path,
        int targetIndex, List<CmsCertificate> candidates)
    {
        var budget = Budget; var time = Time; var ocsp = artifact.Ocsp;
        budget.Reserve(320); budget.Work(1);
        var authentication = PdfRevocationEvidenceAuthentication.NotEvaluated;
        var applicability = PdfRevocationEvidenceApplicability.NotEvaluated;
        var signed = PdfRevocationEvidenceSignedStatus.NotEvaluated;
        var freshness = PdfRevocationEvidenceFreshness.NotEvaluated;
        var authorization = PdfOcspResponderAuthorization.NotEvaluated;
        var reason = artifact.Failure;
        SignatureOcspSingle? response = null; PdfSignatureRevocationStatus? responderRevocation = null;
        int[] responderEvidence = Array.Empty<int>();
        try
        {
            if (reason != PdfSignatureRevocationReason.None || ocsp is null) return Result();
            if (artifact.Binding is { } binding)
            {
                if (!BindingMatches(binding, path[targetIndex], path[targetIndex + 1]))
                { reason = PdfSignatureRevocationReason.NoApplicableEvidence; return Result(); }
                if (ocsp.Unavailable) { reason = PdfSignatureRevocationReason.ProviderUnavailable; return Result(); }
                if (!budget.Equal(binding.ExpectedNonce.Span, ocsp.Nonce.Span))
                { reason = PdfSignatureRevocationReason.NonceMismatch; return Result(); }
            }
            if (ocsp.Unavailable) { reason = PdfSignatureRevocationReason.ProviderUnavailable; return Result(); }
            if (ocsp.Unsupported)
            { applicability = PdfRevocationEvidenceApplicability.Unsupported; reason = PdfSignatureRevocationReason.UnsupportedProfile; return Result(); }
            var target = path[targetIndex]; var issuer = path[targetIndex + 1];
            var issuerMetadata = SignatureCms.OcspMetadata(issuer, budget);
            var serial = SignatureCrl.Serial(target.Serial, false); int matching = 0; bool unsupportedId = false;
            foreach (var single in ocsp.Responses)
            {
                budget.Work(1);
                if (!budget.Equal(serial.Span, single.Serial.Span)) continue;
                if (!single.Digest.SelectedParameters || single.Digest.Oid is not "1.3.14.3.2.26" and not "2.16.840.1.101.3.4.2.1")
                { unsupportedId = true; continue; }
                var hash = single.Digest.Oid == "1.3.14.3.2.26" ? HashAlgorithmName.SHA1 : HashAlgorithmName.SHA256;
                bool nameMatches = IdentifierEquals(issuer.Subject, single.NameHash, hash, out bool providerFailed);
                if (providerFailed) { authentication = PdfRevocationEvidenceAuthentication.ProviderUnavailable; reason = PdfSignatureRevocationReason.ProviderUnavailable; return Result(); }
                if (!nameMatches) continue;
                bool keyMatches = IdentifierEquals(issuerMetadata.Key, single.KeyHash, hash, out providerFailed);
                if (providerFailed) { authentication = PdfRevocationEvidenceAuthentication.ProviderUnavailable; reason = PdfSignatureRevocationReason.ProviderUnavailable; return Result(); }
                if (keyMatches) { matching++; response = single; }
            }
            if (matching > 1)
            { applicability = PdfRevocationEvidenceApplicability.Unsupported; reason = PdfSignatureRevocationReason.AmbiguousEvidence; return Result(); }
            if (response is null)
            {
                applicability = unsupportedId ? PdfRevocationEvidenceApplicability.Unsupported : PdfRevocationEvidenceApplicability.IssuerMismatch;
                reason = unsupportedId ? PdfSignatureRevocationReason.UnsupportedProfile : PdfSignatureRevocationReason.NoApplicableEvidence;
                return Result();
            }
            applicability = PdfRevocationEvidenceApplicability.Applicable;
            if (response.Unsupported) { reason = PdfSignatureRevocationReason.UnsupportedProfile; return Result(); }
            CmsCertificate? selected = null; bool ambiguous = false, identifierProviderFailed = false;
            Consider(issuer);
            foreach (var certificate in ocsp.Certificates) Consider(certificate);
            foreach (var certificate in candidates) Consider(certificate);
            if (identifierProviderFailed)
            { authentication = PdfRevocationEvidenceAuthentication.ProviderUnavailable; reason = PdfSignatureRevocationReason.ProviderUnavailable; return Result(); }
            if (ambiguous) { reason = PdfSignatureRevocationReason.AmbiguousEvidence; return Result(); }
            if (selected is null) { reason = PdfSignatureRevocationReason.UnauthorizedResponder; return Result(); }
            if (selected.KeyFailure is not null || !SignatureCms.TrustCertificateProfile(selected, budget))
            { reason = PdfSignatureRevocationReason.UnsupportedProfile; return Result(); }
            var metadata = SignatureCms.OcspMetadata(selected, budget);
            if (metadata.NotBefore > time || metadata.NotAfter < time
                || metadata.NotBefore > ocsp.ProducedAt || metadata.NotAfter < ocsp.ProducedAt)
            { authentication = PdfRevocationEvidenceAuthentication.UnauthorizedResponder; reason = PdfSignatureRevocationReason.UnauthorizedResponder; return Result(); }
            if (ocsp.Signature.Length != (selected.KeyBits + 7) / 8)
            { reason = PdfSignatureRevocationReason.MalformedEvidence; return Result(); }
            (authentication, reason) = VerifyEvidence(selected, ocsp.Algorithm, ocsp.Tbs, ocsp.Signature, false);
            if (authentication != PdfRevocationEvidenceAuthentication.Authenticated) return Result();
            if (budget.Equal(selected.Der.Span, issuer.Der.Span)) authorization = PdfOcspResponderAuthorization.Issuer;
            else
            {
                if (!metadata.DelegatedUsage || !budget.Equal(selected.Issuer.Span, issuer.Subject.Span))
                { authentication = PdfRevocationEvidenceAuthentication.UnauthorizedResponder; reason = PdfSignatureRevocationReason.UnauthorizedResponder; return Result(); }
                reason = responderPath!(selected, path, targetIndex + 1, ocsp.ProducedAt);
                if (reason != PdfSignatureRevocationReason.None)
                {
                    authentication = reason == PdfSignatureRevocationReason.ProviderUnavailable
                        ? PdfRevocationEvidenceAuthentication.ProviderUnavailable : PdfRevocationEvidenceAuthentication.UnauthorizedResponder;
                    return Result();
                }
                if (metadata.NoCheck) authorization = PdfOcspResponderAuthorization.DelegatedNoCheck;
                else
                {
                    (responderRevocation, responderEvidence) = ResponderCrl(selected, issuer);
                    if (responderRevocation != PdfSignatureRevocationStatus.NoRevocationReported)
                    { authentication = PdfRevocationEvidenceAuthentication.UnauthorizedResponder; reason = PdfSignatureRevocationReason.ResponderRevocationUnavailable; return Result(); }
                    authorization = PdfOcspResponderAuthorization.DelegatedCrl;
                }
            }
            signed = response.Status;
            if (response.ThisUpdate > time.Add(Settings.Skew) || ocsp.ProducedAt > time.Add(Settings.Skew))
            { freshness = PdfRevocationEvidenceFreshness.Future; reason = PdfSignatureRevocationReason.FutureEvidence; }
            else if (time > response.Expiry.Add(Settings.Skew))
            { freshness = PdfRevocationEvidenceFreshness.Stale; reason = PdfSignatureRevocationReason.StaleEvidence; }
            else
            {
                freshness = PdfRevocationEvidenceFreshness.Fresh;
                reason = response.RevocationTime is { } revoked && revoked > time ? PdfSignatureRevocationReason.FutureEvidence
                    : signed == PdfRevocationEvidenceSignedStatus.Unknown ? PdfSignatureRevocationReason.UnknownStatus : PdfSignatureRevocationReason.None;
            }
            return Result();

            void Consider(CmsCertificate certificate)
            {
                budget.Work(1); bool matches;
                if (ocsp.ByKey)
                {
                    var details = SignatureCms.OcspMetadata(certificate, budget);
                    matches = IdentifierEquals(details.Key, ocsp.Responder, HashAlgorithmName.SHA1, out bool failed);
                    identifierProviderFailed |= failed;
                }
                else matches = budget.Equal(certificate.Subject.Span, ocsp.Responder.Span);
                if (!matches) return;
                if (selected is null) selected = certificate;
                else if (!budget.Equal(selected.Der.Span, certificate.Der.Span)) ambiguous = true;
            }
        }
        catch (CrlFault) { reason = PdfSignatureRevocationReason.MalformedEvidence; return Result(); }
        catch (AsnContentException) { reason = PdfSignatureRevocationReason.MalformedEvidence; return Result(); }
        catch (CmsFault failure)
        { reason = failure.Status == PdfCmsIntegrityStatus.UnsupportedProfile ? PdfSignatureRevocationReason.UnsupportedProfile : PdfSignatureRevocationReason.MalformedEvidence; return Result(); }

        PdfRevocationArtifactReport Result() => new(artifact.Index, authentication, applicability, signed, freshness,
            reason, response?.ThisUpdate, response?.NextUpdate, response?.Expiry, response?.RevocationTime, response?.Reason,
            PdfSignatureRevocationEvidenceKind.Ocsp, ocsp is not null && !ocsp.Tbs.IsEmpty ? ocsp.ProducedAt : null,
            response is not null && response.NextUpdate is null, authorization, responderRevocation, responderEvidence, artifact.EmbeddedArtifactIndex);
    }

    private (PdfSignatureRevocationStatus, int[]) ResponderCrl(CmsCertificate responder, CmsCertificate issuer)
    {
        var budget = Budget;
        if (targets == Settings.Targets) throw budget.Limit("MaxRevocationTargets");
        targets++;
        budget.Reserve(128); var findings = new List<PdfRevocationArtifactReport>(); var indices = new List<int>();
        string serial = SignatureCrl.SerialKey(SignatureCrl.Serial(responder.Serial, false), budget);
        foreach (var artifact in artifacts)
        {
            budget.Work(1); if (artifact.Kind != PdfSignatureRevocationEvidenceKind.Crl) continue;
            budget.Add(findings, Artifact(artifact, responder, issuer, serial)); budget.Add(indices, artifact.Index);
        }
        var (status, _) = Summarize(findings);
        budget.Reserve(64L + 4L * indices.Count); budget.Work(indices.Count);
        return (status, indices.ToArray());
    }

    // SHA-1 here is protocol identity only. All signature verification still uses
    // the closed SHA-256/384/512 RSA profile in VerifyEvidence.
    private bool IdentifierEquals(ReadOnlyMemory<byte> data, ReadOnlyMemory<byte> expected,
        HashAlgorithmName algorithm, out bool providerFailed)
    {
        var budget = Budget; providerFailed = false;
        budget.Reserve(131072); byte[]? digest = null; IncrementalHash? hash = null; Exception? primary = null;
        try
        {
            digest = budget.Bytes(algorithm == HashAlgorithmName.SHA1 ? 20 : 32);
            budget.Work(4096); budget.Check(); hash = IncrementalHash.CreateHash(algorithm); budget.Check();
            budget.HashBytes(data.Length);
            for (int offset = 0; offset < data.Length;)
            {
                int take = Math.Min(1024, data.Length - offset); budget.Check();
                hash.AppendData(data.Span.Slice(offset, take)); offset += take;
            }
            budget.Check();
            if (!hash.TryGetHashAndReset(digest, out int length) || length != digest.Length)
            { providerFailed = true; return false; }
            budget.Check(); return budget.Equal(digest, expected.Span);
        }
        catch (Exception error) when (error is CryptographicException or NotSupportedException)
        { providerFailed = true; return false; }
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
