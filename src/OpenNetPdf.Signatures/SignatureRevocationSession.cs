using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace OpenNetPdf;

internal sealed record SignatureRevocationArtifact(int Index, byte[] Der, SignatureCrl? Crl,
    PdfSignatureRevocationReason Failure, PdfSignatureRevocationEvidenceKind Kind, SignatureOcsp? Ocsp,
    SignatureRevocationProviderBinding? Binding = null, int? EmbeddedArtifactIndex = null);

internal sealed partial class SignatureRevocationSession(SignatureRevocationSettings settings, DateTimeOffset time,
    SignatureBudget budget) : IDisposable
{
    internal SignatureRevocationSettings Settings => settings;
    private SignatureBudget Budget => budget;
    private DateTimeOffset Time => time;
    private Action<int>? admitCertificate;
    private SignatureOcspPathAuthorization? responderPath;
    private readonly List<SignatureRevocationArtifact> artifacts = new();
    private readonly List<byte[]> owned = new();
    private int targets;
    private string purpose = "DocumentSignerPath";
    private long evidenceBytes;
    private bool asynchronous;
    private CancellationToken token;

    internal static SignatureRevocationSession? Create(SignatureRevocationSettings? settings,
        DateTimeOffset time, SignatureBudget budget, Action<int> admitCertificate,
        SignatureOcspPathAuthorization responderPath, bool asynchronous, CancellationToken token,
        string purpose = "DocumentSignerPath")
    {
        if (settings is null) return null;
        budget.Reserve(256); var result = new SignatureRevocationSession(settings, time, budget);
        result.admitCertificate = admitCertificate; result.responderPath = responderPath;
        result.asynchronous = asynchronous; result.token = token;
        result.purpose = purpose;
        try { result.Capture(); return result; }
        catch { result.Dispose(); throw; }
    }

    private void Capture()
    {
        int count = settings.Evidence.Count;
        if (count > settings.Artifacts) throw budget.Limit("MaxRevocationArtifacts");
        for (int index = 0; index < count; index++)
        {
            budget.Work(1);
            var evidence = settings.Evidence[index];
            if (evidence is null || evidence.Kind is not PdfSignatureRevocationEvidenceKind.Crl and not PdfSignatureRevocationEvidenceKind.Ocsp)
                throw new ArgumentException("Only explicit CRL and BasicOCSP evidence is supported.", "options");
            CaptureArtifact(evidence, null);
        }
        if (settings.Evidence.Count != count) throw new ArgumentException("Evidence changed during capture.", "options");
    }

    internal void IngestEmbedded(ReadOnlyMemory<byte> der, PdfSignatureRevocationEvidenceKind kind, int artifactIndex)
        => CaptureArtifact(new(kind, der), null, artifactIndex);

    private void CaptureArtifact(PdfSignatureRevocationEvidence evidence, SignatureRevocationProviderBinding? binding, int? embeddedArtifactIndex = null)
    {
        if (artifacts.Count == settings.Artifacts) throw budget.Limit("MaxRevocationArtifacts");
        budget.Admit("MaxRevocationArtifacts", 1, settings.Artifacts);
        var input = evidence.Der;
        if (evidence.Kind == PdfSignatureRevocationEvidenceKind.Crl && input.Length > settings.CrlBytes) throw budget.Limit("MaxCrlBytes");
        if (evidence.Kind == PdfSignatureRevocationEvidenceKind.Ocsp && input.Length > settings.OcspBytes) throw budget.Limit("MaxOcspBytes");
        if (input.Length > settings.Bytes - evidenceBytes) throw budget.Limit("MaxAggregateRevocationBytes");
        budget.Admit("MaxAggregateRevocationBytes", input.Length, settings.Bytes);
        evidenceBytes += input.Length;
        var copy = budget.Bytes(input.Length);
        try { budget.Add(owned, copy); } catch { budget.Clear(copy); throw; }
        for (int at = 0; at < copy.Length;)
        {
            int take = Math.Min(1024, copy.Length - at); budget.Work(take);
            input.Span.Slice(at, take).CopyTo(copy.AsSpan(at, take)); at += take;
        }
        SignatureCrl? crl = null; SignatureOcsp? ocsp = null; var failure = PdfSignatureRevocationReason.None;
        try
        {
            _ = time.Add(settings.Skew);
            if (evidence.Kind == PdfSignatureRevocationEvidenceKind.Crl) crl = SignatureCrl.Parse(copy, this, budget);
            else ocsp = SignatureOcsp.Parse(copy, this, budget);
        }
        catch (CrlFault) { failure = PdfSignatureRevocationReason.MalformedEvidence; }
        catch (AsnContentException) { failure = PdfSignatureRevocationReason.MalformedEvidence; }
        catch (CmsFault error) { failure = error.Status == PdfCmsIntegrityStatus.UnsupportedProfile
            ? PdfSignatureRevocationReason.UnsupportedProfile : PdfSignatureRevocationReason.MalformedEvidence; }
        catch (ArgumentOutOfRangeException) { failure = PdfSignatureRevocationReason.MalformedEvidence; }
        catch (OverflowException) { failure = PdfSignatureRevocationReason.MalformedEvidence; }
        budget.Reserve(128); budget.Add(artifacts, new(artifacts.Count, copy, crl, failure, evidence.Kind, ocsp, binding, embeddedArtifactIndex));
    }

    internal void Entry()
    { budget.Admit("MaxCrlEntries", 1, settings.Entries); }
    internal void Extension()
    { budget.Admit("MaxRevocationExtensions", 1, settings.Extensions); }
    internal void Response()
    { budget.Admit("MaxOcspResponses", 1, settings.Responses); }
    internal void Certificate(int length)
    { admitCertificate!(length); budget.Certificate(length); }

    internal PdfSignatureRevocationReport Prerequisite()
    {
        budget.Reserve(160);
        return new(PdfSignatureRevocationStatus.NotEvaluated, time, PdfSignatureRevocationReason.PathNotTrusted,
            Array.Empty<PdfRevocationTargetReport>());
    }

    internal async ValueTask<PdfSignatureRevocationReport> EvaluateAsync(CmsCertificate[] path, List<CmsCertificate> responderCandidates)
    {
        budget.Work(1);
        if (path.Length <= 1)
        {
            budget.Reserve(160);
            return new(PdfSignatureRevocationStatus.NotEvaluated, time, PdfSignatureRevocationReason.TrustAnchorExcluded,
                Array.Empty<PdfRevocationTargetReport>());
        }
        int count = path.Length - 1;
        if (count > settings.Targets - targets) throw budget.Limit("MaxRevocationTargets");
        budget.Admit("MaxRevocationTargets", count, settings.Targets);
        targets += count;
        budget.Reserve(192L + 8L * count); var reports = new PdfRevocationTargetReport[count];
        var status = PdfSignatureRevocationStatus.NoRevocationReportedForSelectedPathAtSuppliedTime;
        for (int index = 0; index < count; index++)
        {
            budget.Work(1); reports[index] = await TargetAsync(index, path, responderCandidates).ConfigureAwait(false);
            var current = reports[index].Status;
            if (current == PdfSignatureRevocationStatus.ConflictingEvidence) status = current;
            else if (current == PdfSignatureRevocationStatus.Revoked && status != PdfSignatureRevocationStatus.ConflictingEvidence) status = current;
            else if (current == PdfSignatureRevocationStatus.Unknown
                && status == PdfSignatureRevocationStatus.NoRevocationReportedForSelectedPathAtSuppliedTime) status = current;
        }
        budget.Reserve(160);
        return new(status, time, status == PdfSignatureRevocationStatus.ConflictingEvidence
            ? PdfSignatureRevocationReason.ConflictingEvidence : status == PdfSignatureRevocationStatus.Unknown
            ? PdfSignatureRevocationReason.NoApplicableEvidence : PdfSignatureRevocationReason.None, reports);
    }

    private async ValueTask<PdfRevocationTargetReport> TargetAsync(int index, CmsCertificate[] path, List<CmsCertificate> candidates)
    {
        var target = path[index]; var issuer = path[index + 1];
        budget.Reserve(192L + 8L * artifacts.Count); var findings = new PdfRevocationArtifactReport[artifacts.Count];
        string serial = SignatureCrl.SerialKey(SignatureCrl.Serial(target.Serial, false), budget);
        for (int at = 0; at < artifacts.Count; at++)
        {
            budget.Work(1); findings[at] = artifacts[at].Kind == PdfSignatureRevocationEvidenceKind.Crl
                ? Artifact(artifacts[at], target, issuer, serial) : OcspArtifact(artifacts[at], path, index, candidates);
        }
        var (status, reason) = Summarize(findings);
        var providerStatus = settings.ProviderKind is null ? PdfRevocationProviderCallStatus.NotRequested : PdfRevocationProviderCallStatus.NotNeeded;
        int calls = 0; int[] providerEvidence = Array.Empty<int>();
        if (settings.ProviderKind is not null && ShouldProvide(status, findings))
        {
            int previous = artifacts.Count;
            (providerStatus, calls, providerEvidence) = await ProvideAsync(target, issuer).ConfigureAwait(false);
            int added = artifacts.Count - previous;
            if (added != 0)
            {
                budget.Reserve(64L + 8L * artifacts.Count); var expanded = new PdfRevocationArtifactReport[artifacts.Count];
                for (int at = 0; at < findings.Length; at++) { budget.Work(1); expanded[at] = findings[at]; }
                for (int at = previous; at < artifacts.Count; at++)
                {
                    budget.Work(1); expanded[at] = artifacts[at].Kind == PdfSignatureRevocationEvidenceKind.Crl
                        ? Artifact(artifacts[at], target, issuer, serial) : OcspArtifact(artifacts[at], path, index, candidates);
                }
                findings = expanded; (status, reason) = Summarize(findings);
            }
        }
        budget.Reserve(224); return new(index, time, status, reason, findings, providerStatus, calls, providerEvidence, purpose);
    }

    private (PdfSignatureRevocationStatus, PdfSignatureRevocationReason) Summarize(IReadOnlyList<PdfRevocationArtifactReport> findings)
    {
        bool good = false, revoked = false, pastRevocation = false, unknown = false, stale = false, future = false, protocolUnknown = false;
        foreach (var finding in findings)
        {
            budget.Work(1);
            if (finding.Authentication != PdfRevocationEvidenceAuthentication.Authenticated
                || finding.Applicability != PdfRevocationEvidenceApplicability.Applicable) continue;
            bool past = finding.SignedStatus == PdfRevocationEvidenceSignedStatus.Revoked
                && finding.RevocationTime is { } revocationTime && revocationTime <= time;
            pastRevocation |= past;
            if (finding.Freshness == PdfRevocationEvidenceFreshness.Fresh)
            {
                if (past) revoked = true;
                else if (finding.SignedStatus == PdfRevocationEvidenceSignedStatus.NoRevocationReported) good = true;
                else if (finding.SignedStatus == PdfRevocationEvidenceSignedStatus.Unknown) { unknown = true; protocolUnknown = true; }
                else { unknown = true; future = true; }
            }
            else if (finding.Freshness == PdfRevocationEvidenceFreshness.Stale) stale = true;
            else if (finding.Freshness == PdfRevocationEvidenceFreshness.Future) future = true;
        }
        var status = (good && pastRevocation) || (protocolUnknown && (good || revoked)) ? PdfSignatureRevocationStatus.ConflictingEvidence
            : revoked ? PdfSignatureRevocationStatus.Revoked
            : good && !unknown ? PdfSignatureRevocationStatus.NoRevocationReported : PdfSignatureRevocationStatus.Unknown;
        var unknownReason = protocolUnknown ? PdfSignatureRevocationReason.UnknownStatus : unknown ? PdfSignatureRevocationReason.FutureEvidence
            : stale && future ? PdfSignatureRevocationReason.UnknownStatus
            : stale ? PdfSignatureRevocationReason.StaleEvidence
            : future ? PdfSignatureRevocationReason.FutureEvidence : PdfSignatureRevocationReason.NoApplicableEvidence;
        return (status, status == PdfSignatureRevocationStatus.ConflictingEvidence
            ? PdfSignatureRevocationReason.ConflictingEvidence : status == PdfSignatureRevocationStatus.Unknown
            ? unknownReason : PdfSignatureRevocationReason.None);
    }

    private PdfRevocationArtifactReport Artifact(SignatureRevocationArtifact artifact, CmsCertificate target,
        CmsCertificate issuer, string serial)
    {
        budget.Reserve(320); budget.Work(1);
        var authentication = PdfRevocationEvidenceAuthentication.NotEvaluated;
        var applicability = PdfRevocationEvidenceApplicability.NotEvaluated;
        var signed = PdfRevocationEvidenceSignedStatus.NotEvaluated;
        var freshness = PdfRevocationEvidenceFreshness.NotEvaluated;
        var reason = artifact.Failure; var crl = artifact.Crl;
        DateTimeOffset? revoked = null; int? reasonCode = null;
        if (artifact.Binding is { } binding && !BindingMatches(binding, target, issuer))
        { reason = PdfSignatureRevocationReason.NoApplicableEvidence; return Result(); }
        if (reason != PdfSignatureRevocationReason.None || crl is null) return Result();
        if (crl.Unsupported)
        { applicability = PdfRevocationEvidenceApplicability.Unsupported; reason = PdfSignatureRevocationReason.UnsupportedProfile; return Result(); }
        if (!budget.Equal(crl.Issuer.Span, issuer.Subject.Span) || !budget.Equal(target.Issuer.Span, issuer.Subject.Span)
            || issuer.KeyIdentifier.IsEmpty || !budget.Equal(crl.KeyIdentifier.Span, issuer.KeyIdentifier.Span))
        { applicability = PdfRevocationEvidenceApplicability.IssuerMismatch; reason = PdfSignatureRevocationReason.IssuerBindingUnavailable; return Result(); }
        applicability = PdfRevocationEvidenceApplicability.Applicable;
        if (crl.Signature.Length != (issuer.KeyBits + 7) / 8)
        { reason = PdfSignatureRevocationReason.MalformedEvidence; return Result(); }
        (authentication, reason) = Authenticate(crl, issuer);
        if (authentication != PdfRevocationEvidenceAuthentication.Authenticated) return Result();
        budget.Work(serial.Length);
        if (crl.Entries.TryGetValue(serial, out var entry))
        { signed = PdfRevocationEvidenceSignedStatus.Revoked; revoked = entry.Time; reasonCode = entry.Reason; }
        else signed = PdfRevocationEvidenceSignedStatus.NoRevocationReported;
        if (crl.ThisUpdate > time.Add(settings.Skew))
        { freshness = PdfRevocationEvidenceFreshness.Future; reason = PdfSignatureRevocationReason.FutureEvidence; }
        else if (time > crl.Expiry!.Value.Add(settings.Skew))
        { freshness = PdfRevocationEvidenceFreshness.Stale; reason = PdfSignatureRevocationReason.StaleEvidence; }
        else
        {
            freshness = PdfRevocationEvidenceFreshness.Fresh;
            reason = revoked is { } revocationTime && revocationTime > time
                ? PdfSignatureRevocationReason.FutureEvidence : PdfSignatureRevocationReason.None;
        }
        return Result();

        PdfRevocationArtifactReport Result() => new(artifact.Index, authentication, applicability, signed,
            freshness, reason, crl?.ThisUpdate, crl?.NextUpdate, crl?.Expiry, revoked, reasonCode,
            embeddedArtifactIndex: artifact.EmbeddedArtifactIndex);
    }

    private (PdfRevocationEvidenceAuthentication, PdfSignatureRevocationReason) Authenticate(SignatureCrl crl, CmsCertificate issuer)
        => VerifyEvidence(issuer, crl.Algorithm, crl.Tbs, crl.Signature, true);

    private (PdfRevocationEvidenceAuthentication, PdfSignatureRevocationReason) VerifyEvidence(CmsCertificate issuer,
        CmsAlgorithm signatureAlgorithm, ReadOnlyMemory<byte> tbs, ReadOnlyMemory<byte> signature, bool requireCrlSign)
    {
        budget.Admit("MaxRevocationPublicKeyChecks", 1, settings.PublicKeyChecks);
        long allowance = 1179648L + 8L * issuer.Der.Length;
        budget.Reserve(allowance);
        X509Certificate2? loaded = null; RSA? rsa = null; IncrementalHash? hash = null; byte[]? digest = null;
        Exception? primary = null;
        try
        {
            budget.Work(4096L + issuer.Der.Length + 16L * issuer.KeyBits); budget.Check();
            loaded = X509CertificateLoader.LoadCertificate(issuer.Der.Span); budget.Check();
            bool authorized = !requireCrlSign;
            foreach (var extension in loaded.Extensions)
            {
                budget.Work(1);
                if (requireCrlSign && extension is X509KeyUsageExtension usage) authorized = (usage.KeyUsages & X509KeyUsageFlags.CrlSign) != 0;
            }
            if (!authorized) return (PdfRevocationEvidenceAuthentication.UnauthorizedIssuer, PdfSignatureRevocationReason.UnauthorizedIssuer);
            budget.Check(); rsa = loaded.GetRSAPublicKey(); budget.Check();
            if (rsa is null || rsa.KeySize != issuer.KeyBits)
                return (PdfRevocationEvidenceAuthentication.ProviderUnavailable, PdfSignatureRevocationReason.ProviderUnavailable);
            var algorithm = SignatureCrl.Hash(signatureAlgorithm); digest = budget.Bytes(SignatureCms.DigestBytes(algorithm));
            budget.Work(4096); budget.Check(); hash = IncrementalHash.CreateHash(algorithm); budget.Check();
            budget.HashBytes(tbs.Length);
            for (int offset = 0; offset < tbs.Length;)
            {
                int take = Math.Min(1024, tbs.Length - offset); budget.Check();
                hash.AppendData(tbs.Span.Slice(offset, take)); offset += take;
            }
            budget.Check();
            if (!hash.TryGetHashAndReset(digest, out int length) || length != digest.Length)
                return (PdfRevocationEvidenceAuthentication.ProviderUnavailable, PdfSignatureRevocationReason.ProviderUnavailable);
            budget.Check();
            bool verified = rsa.VerifyHash(digest, signature.Span, algorithm, RSASignaturePadding.Pkcs1);
            budget.Check();
            return verified ? (PdfRevocationEvidenceAuthentication.Authenticated, PdfSignatureRevocationReason.None)
                : (PdfRevocationEvidenceAuthentication.SignatureMismatch, PdfSignatureRevocationReason.EvidenceSignatureMismatch);
        }
        catch (Exception error) when (error is CryptographicException or NotSupportedException)
        { return (PdfRevocationEvidenceAuthentication.ProviderUnavailable, PdfSignatureRevocationReason.ProviderUnavailable); }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            Exception? cleanup = null;
            try { hash?.Dispose(); } catch (Exception error) { cleanup ??= error; }
            try { rsa?.Dispose(); } catch (Exception error) { cleanup ??= error; }
            try { loaded?.Dispose(); } catch (Exception error) { cleanup ??= error; }
            budget.Clear(digest); budget.Release(allowance);
            if (primary is null && cleanup is not null)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cleanup).Throw();
        }
    }

    public void Dispose()
    {
        foreach (var buffer in owned) budget.Clear(buffer);
        owned.Clear(); artifacts.Clear();
        providerAttempts.Clear();
    }
}
