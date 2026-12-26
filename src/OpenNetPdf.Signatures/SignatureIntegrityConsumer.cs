using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace OpenNetPdf;

internal sealed class SignatureIntegrityConsumer(SignatureVerificationSettings settings, SignatureBudget? sharedBudget = null,
    SignatureTimestampBinding? timestampBinding = null) : IPdfSignatureIntegrityConsumer
{
    internal PdfSignatureVerificationInfo[]? Results;
    internal PdfEmbeddedValidationEvidenceReport? EmbeddedReport;

    public async ValueTask InspectAsync(PdfSignatureIntegrityContext context, CancellationToken cancellationToken)
    {
        using var ownedBudget = sharedBudget is null
            ? new SignatureBudget(settings, context.Operation, context.Work, context.Reserve, context.Release, context.Check) : null;
        var budget = sharedBudget ?? ownedBudget!;
        using var trust = SignatureTrustSession.Create(settings.Trust, budget, context.Asynchronous, cancellationToken);
        if (settings.DocumentTimestamps is not null) budget.Reserve(512);
        using var documents = settings.DocumentTimestamps is { } documentSettings
            ? new SignatureDocumentTimestampSession(documentSettings, budget, context, cancellationToken) : null;
        try
        {
        documents?.CapturePolicy();
        if (settings.EmbeddedEvidence is { } embedded)
            EmbeddedReport = await SignatureEmbeddedEvidence.AcquireAsync(context, embedded, budget, trust,
                documents is null ? null : documents.SetEmbedded,
                documents is null ? null : () => budget.Admit("MaxChronologyReferences", 1, settings.DocumentTimestamps!.References)).ConfigureAwait(false);
        int count = context.Inventory.Signatures.Count;
        budget.Reserve(checked(256L + 16L * count)); budget.Work(count);
        var results = new PdfSignatureVerificationInfo[count];
        for (int index = 0; index < count; index++)
        {
            budget.Reserve(160); results[index] = new(index, PdfCmsIntegrityStatus.NotEvaluated, Array.Empty<PdfCmsSignerIntegrity>());
        }
        foreach (var candidate in context.Candidates)
        {
            budget.Work(1); PdfSignatureVerificationInfo result;
            try
            {
                if (documents is not null && (candidate.Info.DictionaryType == "DocTimeStamp" || candidate.Info.SubFilter == "ETSI.RFC3161"))
                {
                    var document = await documents.VerifyAsync(candidate).ConfigureAwait(false);
                    budget.Reserve(160);
                    results[candidate.Index] = new(candidate.Index, PdfCmsIntegrityStatus.NotEvaluated,
                        Array.Empty<PdfCmsSignerIntegrity>(), document);
                    continue;
                }
                if (candidate.Info.DictionaryType is not (null or "Sig")) throw CmsFault.Unsupported();
                if (candidate.Info.SubFilter != "adbe.pkcs7.detached") throw CmsFault.Unsupported();
                var cms = SignatureCms.Parse(candidate.Contents, budget);
                trust?.AdmitEmbedded(cms);
                result = await Verify(candidate, cms, context, budget, trust).ConfigureAwait(false);
            }
            catch (SignatureRevocationProviderException failure) { failure.Rethrow(); throw; }
            catch (CmsFault failure) { result = Failure(candidate.Index, failure.Status, budget); }
            catch (AsnContentException) { result = Failure(candidate.Index, PdfCmsIntegrityStatus.InvalidCms, budget); }
            results[candidate.Index] = result;
        }
        documents?.CompareIntervals(results);
        budget.Check(); Results = results;
        }
        catch { documents?.PreservePrimaryFailure(); throw; }
    }

    private static PdfSignatureVerificationInfo Failure(int index, PdfCmsIntegrityStatus status, SignatureBudget budget)
    { budget.Reserve(160); return new(index, status, Array.Empty<PdfCmsSignerIntegrity>()); }

    private async ValueTask<PdfSignatureVerificationInfo> Verify(PdfSignatureIntegrityCandidate candidate,
        CmsDocument cms, PdfSignatureIntegrityContext context, SignatureBudget budget, SignatureTrustSession? trust)
    {
        budget.Reserve(512L + cms.Signers.Count * 16L); budget.Work(cms.Signers.Count + 3);
        var results = new PdfCmsSignerIntegrity[cms.Signers.Count];
        var hashes = new IncrementalHash?[3]; var digests = new byte[]?[3];
        bool validRanges = candidate.Info.Coverage is not PdfSignatureCoverage.InvalidByteRange and not PdfSignatureCoverage.UnsignedPlaceholder;
        bool providerFailed = false; Exception? primary = null; int hashAllowances = 0;
        try
        {
            if (validRanges)
            {
                foreach (var signer in cms.Signers)
                {
                    budget.Work(1); if (signer.Failure is not null) continue;
                    int slot = HashSlot(SignatureCms.Digest(signer.Digest));
                    if (slot < 0 || hashes[slot] is not null) continue;
                    budget.Reserve(131072); hashAllowances++; budget.Work(4096);
                    try { hashes[slot] = IncrementalHash.CreateHash(HashName(slot)); }
                    catch (Exception error) when (ProviderFailure(error)) { providerFailed = true; break; }
                    budget.Check();
                }
                if (!providerFailed)
                {
                    int active = 0; foreach (var hash in hashes) if (hash is not null) active++;
                    if (active != 0)
                        await context.VisitRangesAsync(candidate.Index, bytes =>
                        {
                            if (providerFailed) return ValueTask.CompletedTask;
                            budget.HashBytes(bytes.Length, active);
                            foreach (var hash in hashes)
                            {
                                if (hash is null) continue;
                                try { hash.AppendData(bytes.Span); }
                                catch (Exception error) when (ProviderFailure(error)) { providerFailed = true; break; }
                            }
                            budget.Check(); return ValueTask.CompletedTask;
                        }).ConfigureAwait(false);
                    for (int slot = 0; slot < hashes.Length; slot++)
                    {
                        if (hashes[slot] is not { } hash) continue;
                        digests[slot] = budget.Bytes(SignatureCms.DigestBytes(HashName(slot)));
                        budget.Work(4096);
                        try
                        {
                            if (!hash.TryGetHashAndReset(digests[slot]!, out int length) || length != digests[slot]!.Length)
                                providerFailed = true;
                        }
                        catch (Exception error) when (ProviderFailure(error)) { providerFailed = true; }
                        budget.Check();
                    }
                }
            }
            for (int index = 0; index < cms.Signers.Count; index++)
            {
                var signer = cms.Signers[index]; budget.Work(1);
                var status = !validRanges ? PdfCmsIntegrityStatus.InvalidByteRange : signer.Failure
                    ?? (providerFailed ? PdfCmsIntegrityStatus.CryptoProviderUnavailable : PdfCmsIntegrityStatus.NotEvaluated);
                PdfSignerCertificateInfo? certificateInfo = null;
                CmsCertificate? selectedCertificate = null;
                if (status == PdfCmsIntegrityStatus.NotEvaluated)
                {
                    int slot = HashSlot(SignatureCms.Digest(signer.Digest));
                    try { status = VerifySigner(signer, cms.Certificates, digests[slot]!, budget, out certificateInfo, out selectedCertificate); }
                    catch (Exception error) when (ProviderFailure(error)) { status = PdfCmsIntegrityStatus.CryptoProviderUnavailable; }
                }
                budget.Reserve(256);
                var path = trust is null ? null : status == PdfCmsIntegrityStatus.Verified
                    ? await trust.EvaluateAsync(selectedCertificate!, cms.Certificates).ConfigureAwait(false) : trust.Prerequisite();
                var timestamp = settings.TimestampTokens is null ? PdfSignatureTimestampReport.Disabled
                    : SignatureTimestamp.Inspect(signer, budget, timestampBinding is not null
                        && budget.Equal(timestampBinding.Signature.Span, signer.Signature.Span) ? timestampBinding : null);
                results[index] = new(index, status, signer.Digest.Oid, signer.Algorithm.Oid,
                    signer.SubjectKeyIdentifier ? "SubjectKeyIdentifier" : "IssuerAndSerialNumber", certificateInfo,
                    !signer.Attributes.IsEmpty, signer.UnsignedAttributes, path, timestamp);
            }
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            // Disposal does not call quota/cancellation callbacks; all byte retirement was prepaid.
            Exception? cleanup = null;
            foreach (var hash in hashes)
                try { hash?.Dispose(); } catch (Exception error) { cleanup ??= error; }
            foreach (var bytes in digests) budget.Clear(bytes);
            budget.Release(131072L * hashAllowances);
            Array.Clear(hashes); Array.Clear(digests);
            if (primary is null && cleanup is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cleanup).Throw();
        }
        var overall = PdfCmsIntegrityStatus.AllSignersVerified;
        foreach (var result in results) { budget.Work(1); if (result.Status != PdfCmsIntegrityStatus.Verified) { overall = result.Status; break; } }
        budget.Reserve(160); return new(candidate.Index, overall, results);
    }

    internal static PdfCmsIntegrityStatus VerifySigner(CmsSigner signer, List<CmsCertificate> certificates,
        byte[] contentDigest, SignatureBudget budget, out PdfSignerCertificateInfo? information,
        out CmsCertificate? selectedCertificate)
    {
        information = null; selectedCertificate = null; CmsCertificate? selected = null;
        foreach (var certificate in certificates)
        {
            budget.Work(1);
            bool match = signer.SubjectKeyIdentifier
                ? !certificate.KeyIdentifier.IsEmpty && budget.Equal(signer.KeyIdentifier.Span, certificate.KeyIdentifier.Span)
                : budget.Equal(signer.Serial.Span, certificate.Serial.Span) && budget.Equal(signer.Issuer.Span, certificate.Issuer.Span);
            if (!match) continue;
            if (selected is not null) return PdfCmsIntegrityStatus.AmbiguousSignerCertificate;
            selected = certificate;
        }
        if (selected is null) return PdfCmsIntegrityStatus.SignerCertificateUnavailable;
        selectedCertificate = selected;
        if (selected.KeyFailure is { } failure) return failure;
        if (signer.Signature.Length != (selected.KeyBits + 7) / 8) return PdfCmsIntegrityStatus.InvalidCms;
        byte[]? attributeCopy = null, attributeDigest = null;
        X509Certificate2? loaded = null; RSA? rsa = null; IncrementalHash? attributeHash = null;
        Exception? primary = null; long providerStorage = 0; bool attributeAllowance = false;
        try
        {
            ReadOnlySpan<byte> signatureDigest = contentDigest;
            if (!signer.Attributes.IsEmpty)
            {
                budget.Work(contentDigest.Length);
                if (!CryptographicOperations.FixedTimeEquals(signer.MessageDigest.Span, contentDigest))
                    return PdfCmsIntegrityStatus.ContentDigestMismatch;
                attributeCopy = budget.Bytes(signer.Attributes.Length); signer.Attributes.CopyTo(attributeCopy);
                if (attributeCopy[0] != 0xA0) throw CmsFault.Invalid();
                attributeCopy[0] = 0x31; // Preserve the exact admitted DER length and contents.
                attributeDigest = budget.Bytes(contentDigest.Length); budget.HashBytes(attributeCopy.Length);
                budget.Reserve(131072); attributeAllowance = true; budget.Work(4096);
                attributeHash = IncrementalHash.CreateHash(SignatureCms.Digest(signer.Digest));
                {
                    for (int offset = 0; offset < attributeCopy.Length;)
                    {
                        int take = Math.Min(1024, attributeCopy.Length - offset); budget.Check();
                        attributeHash.AppendData(attributeCopy.AsSpan(offset, take)); offset += take;
                    }
                    if (!attributeHash.TryGetHashAndReset(attributeDigest, out int length) || length != attributeDigest.Length)
                        throw new CryptographicException("Digest provider returned an invalid result.");
                }
                budget.Check(); signatureDigest = attributeDigest;
            }
            // The provider sees only a bounded, schema-checked RSA public certificate.
            // This allowance bounds our admission, not the provider's exact native allocation/time.
            long allowance = 1048576L + 8L * selected.Der.Length;
            budget.Reserve(allowance); providerStorage = allowance;
            budget.Work(4096L + selected.Der.Length + 16L * selected.KeyBits);
            loaded = X509CertificateLoader.LoadCertificate(selected.Der.Span);
            rsa = loaded.GetRSAPublicKey(); budget.Check();
            if (rsa is null || rsa.KeySize != selected.KeyBits) return PdfCmsIntegrityStatus.CryptoProviderUnavailable;
            budget.Reserve(256L + 8L * selected.Der.Length); budget.Work(selected.Der.Length);
            information = new(loaded.Subject, loaded.Issuer, Convert.ToHexString(selected.Serial.Span), selected.KeyBits);
            budget.Check(); bool verified = rsa.VerifyHash(signatureDigest, signer.Signature.Span,
                SignatureCms.Digest(signer.Digest), RSASignaturePadding.Pkcs1);
            budget.Check(); return verified ? PdfCmsIntegrityStatus.Verified : PdfCmsIntegrityStatus.SignatureMismatch;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            Exception? cleanup = null;
            try { rsa?.Dispose(); } catch (Exception error) { cleanup ??= error; }
            try { loaded?.Dispose(); } catch (Exception error) { cleanup ??= error; }
            try { attributeHash?.Dispose(); } catch (Exception error) { cleanup ??= error; }
            budget.Clear(attributeDigest); budget.Clear(attributeCopy);
            budget.Release(providerStorage); if (attributeAllowance) budget.Release(131072);
            if (primary is null && cleanup is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cleanup).Throw();
        }
    }

    private static int HashSlot(HashAlgorithmName hash) => hash == HashAlgorithmName.SHA256 ? 0
        : hash == HashAlgorithmName.SHA384 ? 1 : hash == HashAlgorithmName.SHA512 ? 2 : -1;
    private static HashAlgorithmName HashName(int slot) => slot == 0 ? HashAlgorithmName.SHA256
        : slot == 1 ? HashAlgorithmName.SHA384 : HashAlgorithmName.SHA512;
    private static bool ProviderFailure(Exception error)
        => error is CryptographicException or NotSupportedException;
}
