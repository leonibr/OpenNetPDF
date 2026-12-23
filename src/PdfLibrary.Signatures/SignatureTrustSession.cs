using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PdfLibrary;

/// <summary>Operation-owned policy snapshot; native path processing never supplies new trusted material.</summary>
internal sealed partial class SignatureTrustSession(SignatureTrustSettings settings, SignatureBudget budget) : IDisposable
{
    private SignatureTrustSettings TrustSettings => settings;
    private SignatureBudget TrustBudget => budget;
    private readonly List<CmsCertificate> anchors = new(), intermediates = new();
    private readonly List<byte[]> owned = new();
    private SignatureRevocationSession? revocation;
    private long bytes;
    private int intermediateCount;
    private bool timestampPurpose;

    internal static SignatureTrustSession? Create(SignatureTrustSettings? settings, SignatureBudget budget,
        bool asynchronous, CancellationToken token, bool timestampPurpose = false)
    {
        if (settings is null) return null;
        settings.Revocation?.RequireMode(asynchronous);
        budget.Reserve(384);
        var session = new SignatureTrustSession(settings, budget);
        session.timestampPurpose = timestampPurpose;
        try
        {
            session.Copy(settings.Anchors, true);
            session.Copy(settings.Intermediates, false);
            session.revocation = SignatureRevocationSession.Create(settings.Revocation, settings.Time, budget,
                session.AdmitOcspCertificate, session.AuthorizeOcspResponder, asynchronous, token,
                timestampPurpose ? "DocumentTimestampTsaPath" : "DocumentSignerPath");
            return session;
        }
        catch { session.Dispose(); throw; }
    }

    private void Copy(IReadOnlyList<ReadOnlyMemory<byte>> source, bool anchor)
    {
        int count = source.Count;
        if (anchor && count == 0) throw new ArgumentException("Explicit anchors are required.", "options");
        if (count > (anchor ? settings.MaxAnchors : settings.MaxIntermediates))
            throw budget.Limit(anchor ? "MaxTrustAnchors" : "MaxIntermediateCertificates");
        budget.Admit(anchor ? "MaxTrustAnchors" : "MaxIntermediateCertificates", count,
            anchor ? settings.MaxAnchors : settings.MaxIntermediates);
        for (int index = 0; index < count; index++)
        {
            budget.Work(1); var input = source[index];
            if (input.IsEmpty) throw new ArgumentException("Trust certificates must contain DER.", "options");
            Admit(input.Length); budget.Certificate(input.Length);
            if (!anchor) intermediateCount++;
            // Register ownership before parsing, including failure paths.
            var copy = budget.Bytes(input.Length);
            try { budget.Add(owned, copy); }
            catch { budget.Clear(copy); throw; }
            for (int at = 0; at < copy.Length;)
            {
                int take = Math.Min(1024, copy.Length - at); budget.Work(take);
                input.Span.Slice(at, take).CopyTo(copy.AsSpan(at, take)); at += take;
            }
            CmsCertificate certificate;
            try { certificate = SignatureCms.TrustCertificate(copy, budget); }
            catch (AsnContentException) { throw new ArgumentException("A trust certificate is not supported DER X.509.", "options"); }
            catch (CmsFault)
            { throw new ArgumentException("A trust certificate is outside the bounded DER X.509 grammar.", "options"); }
            // A structurally valid but unsupported certificate is still explicit material;
            // its selected path will report UnsupportedProfile rather than borrowing another profile.
            budget.Add(anchor ? anchors : intermediates, certificate);
        }
        if (source.Count != count) throw new ArgumentException("Trust input collections changed during capture.", "options");
    }

    private void Admit(int length)
    {
        budget.Work(1);
        if (length > settings.CertificateBytes) throw budget.Limit("MaxCertificateBytes");
        if (length > settings.TotalBytes - bytes) throw budget.Limit("MaxAggregateCertificateBytes");
        budget.Admit("MaxAggregateCertificateBytes", length, settings.TotalBytes);
        bytes += length;
    }

    private void AdmitOcspCertificate(int length)
    {
        Admit(length);
        budget.Admit("MaxIntermediateCertificates", 1, settings.MaxIntermediates);
        if (++intermediateCount > settings.MaxIntermediates) throw budget.Limit("MaxIntermediateCertificates");
    }

    internal void IngestEmbeddedIntermediate(CmsCertificate certificate)
    {
        Admit(certificate.Der.Length);
        budget.Admit("MaxIntermediateCertificates", 1, settings.MaxIntermediates);
        if (++intermediateCount > settings.MaxIntermediates) throw budget.Limit("MaxIntermediateCertificates");
        budget.Add(intermediates, certificate); // ExtraStore only; never CustomTrustStore or CMS signer resolution.
    }
    internal bool IngestEmbeddedRevocation(ReadOnlyMemory<byte> der, PdfSignatureRevocationEvidenceKind kind, int artifactIndex)
    {
        if (revocation is null) return false;
        revocation.IngestEmbedded(der, kind, artifactIndex); return true;
    }

    internal void AdmitEmbedded(CmsDocument cms)
    {
        // Embedded bytes already belong to the immutable CMS snapshot and already debit
        // SignatureBudget.Certificate. Do not give them a second independent certificate pool.
        foreach (var certificate in cms.Certificates)
        {
            Admit(certificate.Der.Length);
            bool signerCertificate = false;
            foreach (var signer in cms.Signers)
            {
                budget.Work(1);
                if (signer.SubjectKeyIdentifier
                    ? !certificate.KeyIdentifier.IsEmpty && budget.Equal(signer.KeyIdentifier.Span, certificate.KeyIdentifier.Span)
                    : budget.Equal(signer.Serial.Span, certificate.Serial.Span) && budget.Equal(signer.Issuer.Span, certificate.Issuer.Span))
                { signerCertificate = true; break; }
            }
            if (!signerCertificate)
            {
                budget.Admit("MaxIntermediateCertificates", 1, settings.MaxIntermediates);
                if (++intermediateCount > settings.MaxIntermediates) throw budget.Limit("MaxIntermediateCertificates");
            }
        }
    }

    internal PdfSignatureTrustReport Prerequisite()
        => Report(PdfSignaturePathStatus.NotEvaluated, reason: "CmsIntegrityNotVerified");

    private PdfSignatureTrustReport Report(PdfSignaturePathStatus status, int length = 0,
        int? anchor = null, X509ChainStatusFlags flags = X509ChainStatusFlags.NoError, string? reason = null,
        PdfSignatureRevocationReport? revocationReport = null)
    {
        budget.Reserve(160); budget.Work(1);
        return new(status, settings.Time, length, anchor, flags, reason, revocationReport ?? revocation?.Prerequisite());
    }

    internal async ValueTask<PdfSignatureTrustReport> EvaluateAsync(CmsCertificate leaf, List<CmsCertificate> embedded,
        Action<CmsCertificate[]>? selectedPath = null)
    {
        budget.Check();
        // An unsupported key is not sent to native arithmetic merely to discover
        // an out-of-profile path. Initial policy conservatively rejects such extra
        // material too; it does not search for a different supported alternative.
        if (leaf.KeyFailure is not null || UnsupportedKey(anchors) || UnsupportedKey(intermediates)
            || UnsupportedKey(embedded))
            return Report(PdfSignaturePathStatus.UnsupportedProfile, reason: "CertificateKeyProfileUnsupported");
        budget.Admit("MaxChainBuilds", 1, settings.Builds);
        // Prepay conservative native admission and returned-element inspection. This is
        // not an exact measurement or a preemptive bound on native allocation/runtime.
        long allowance = checked(1048576L + 131072L * settings.Depth);
        foreach (var item in anchors) allowance = checked(allowance + 1048576L + 8L * item.Der.Length);
        foreach (var item in intermediates) allowance = checked(allowance + 1048576L + 8L * item.Der.Length);
        foreach (var item in embedded) allowance = checked(allowance + 1048576L + 8L * item.Der.Length);
        allowance = checked(allowance + 1048576L + 8L * leaf.Der.Length);
        budget.Reserve(allowance);
        X509Chain? chain = null;
        var loaded = new List<X509Certificate2>();
        Exception? primary = null; bool pathComplete = false;
        try
        {
            budget.Reserve(128); chain = new X509Chain(); budget.Check();
            var policy = chain.ChainPolicy;
            ConfigureChainPolicy(policy, settings.Time);
            if (timestampPurpose) policy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.8"));
            foreach (var item in anchors) policy.CustomTrustStore.Add(Load(item));
            foreach (var item in intermediates) policy.ExtraStore.Add(Load(item));
            foreach (var item in embedded)
                if (!budget.Equal(item.Der.Span, leaf.Der.Span)) policy.ExtraStore.Add(Load(item));
            var signer = Load(leaf);
            budget.Work(4096); budget.Check();
            bool built = chain.Build(signer); budget.Check();
            int length = chain.ChainElements.Count;
            if (length > settings.Depth) throw budget.Limit("MaxPathDepth");
            budget.Reserve(64L + 8L * length); var path = new CmsCertificate[length];
            X509ChainStatusFlags flags = X509ChainStatusFlags.NoError;
            foreach (var status in chain.ChainStatus) { budget.Work(1); flags |= status.Status; }
            bool supported = true;
            for (int index = 0; index < length; index++)
            {
                budget.Work(1); var element = chain.ChainElements[index];
                var raw = element.Certificate.RawDataMemory;
                if (raw.Length > settings.CertificateBytes || raw.Length > budget.Limits.CertificateBytes)
                    return Report(PdfSignaturePathStatus.UnsupportedPathMaterial, length, flags: flags, reason: "UnexpectedPathCertificate");
                var material = Find(raw, leaf, embedded);
                if (material is null || (index == 0 && !budget.Equal(raw.Span, leaf.Der.Span)))
                    return Report(PdfSignaturePathStatus.UnsupportedPathMaterial, length, flags: flags, reason: "UnexpectedPathCertificate");
                supported &= SignatureCms.TrustCertificateProfile(material, budget);
                path[index] = material;
                foreach (var status in element.ChainElementStatus) { budget.Work(1); flags |= status.Status; }
            }
            int? anchorIndex = null;
            if (length != 0)
            {
                var terminal = chain.ChainElements[length - 1].Certificate.RawDataMemory;
                for (int index = 0; index < anchors.Count; index++)
                    if (budget.Equal(terminal.Span, anchors[index].Der.Span)) { anchorIndex = index; break; }
            }
            if (!supported) return Report(PdfSignaturePathStatus.UnsupportedProfile, length, anchorIndex, flags, "CertificateAlgorithmUnsupported");
            foreach (var extension in signer.Extensions)
            {
                budget.Work(1);
                if (extension is X509KeyUsageExtension usage
                    && (usage.KeyUsages & (X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation)) == 0)
                    return Report(PdfSignaturePathStatus.InvalidPath, length, anchorIndex, flags, "DocumentSigningUsageRequired");
                if (extension is X509EnhancedKeyUsageExtension purposes)
                    foreach (var purpose in purposes.EnhancedKeyUsages)
                    {
                        budget.Work(1);
                        if (!timestampPurpose && purpose.Value == "1.3.6.1.5.5.7.3.8")
                            return Report(PdfSignaturePathStatus.UnsupportedProfile, length, anchorIndex, flags, "TimestampPurposeNotDocumentSigning");
                    }
            }
            if (anchorIndex is null || (flags & (X509ChainStatusFlags.UntrustedRoot | X509ChainStatusFlags.PartialChain)) != 0)
                return Report(PdfSignaturePathStatus.Untrusted, length, anchorIndex, flags, "ExplicitAnchorNotEstablished");
            if (!built || flags != X509ChainStatusFlags.NoError)
                return Report(PdfSignaturePathStatus.InvalidPath, length, anchorIndex, flags, "PathValidationFailed");
            pathComplete = true;
            selectedPath?.Invoke(path);
            PdfSignatureRevocationReport? revocationReport = null;
            if (revocation is not null)
            {
                budget.Reserve(128); var candidates = new List<CmsCertificate>();
                foreach (var item in anchors) budget.Add(candidates, item);
                foreach (var item in intermediates) budget.Add(candidates, item);
                foreach (var item in embedded) budget.Add(candidates, item);
                revocationReport = await revocation.EvaluateAsync(path, candidates).ConfigureAwait(false);
            }
            return Report(PdfSignaturePathStatus.TrustedPathAtSuppliedTime, length, anchorIndex,
                revocationReport: revocationReport);

            X509Certificate2 Load(CmsCertificate certificate)
            {
                budget.Work(4096L + certificate.Der.Length + 16L * certificate.KeyBits); budget.Check();
                var result = X509CertificateLoader.LoadCertificate(certificate.Der.Span);
                try { budget.Add(loaded, result); }
                catch { result.Dispose(); throw; }
                budget.Check(); return result;
            }
        }
        catch (Exception error) when (!pathComplete && (error is CryptographicException or NotSupportedException))
        {
            try { return Report(PdfSignaturePathStatus.ProviderUnavailable, reason: "ChainProviderUnavailable"); }
            catch (Exception fatal) { primary = fatal; throw; }
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            Exception? cleanup = null;
            try { chain?.Dispose(); } catch (Exception error) { cleanup ??= error; }
            foreach (var certificate in loaded)
                try { certificate.Dispose(); } catch (Exception error) { cleanup ??= error; }
            loaded.Clear(); budget.Release(allowance);
            if (primary is null && cleanup is not null)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cleanup).Throw();
        }
    }

    private bool UnsupportedKey(List<CmsCertificate> certificates)
    {
        foreach (var certificate in certificates)
        { budget.Work(1); if (certificate.KeyFailure is not null) return true; }
        return false;
    }

    private CmsCertificate? Find(ReadOnlyMemory<byte> raw, CmsCertificate leaf, List<CmsCertificate> embedded)
    {
        if (budget.Equal(raw.Span, leaf.Der.Span)) return leaf;
        foreach (var item in anchors) if (budget.Equal(raw.Span, item.Der.Span)) return item;
        foreach (var item in intermediates) if (budget.Equal(raw.Span, item.Der.Span)) return item;
        foreach (var item in embedded) if (budget.Equal(raw.Span, item.Der.Span)) return item;
        return null;
    }

    public void Dispose()
    {
        revocation?.Dispose(); revocation = null;
        foreach (var buffer in owned) budget.Clear(buffer);
        owned.Clear(); anchors.Clear(); intermediates.Clear();
    }
}
