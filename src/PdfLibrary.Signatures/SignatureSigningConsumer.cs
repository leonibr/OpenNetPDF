using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PdfLibrary;

internal sealed partial class SignatureSigningConsumer(PdfSignatureSigningOptions options, PdfSignHash? syncProvider,
    PdfSignHashAsync? asyncProvider, bool asynchronous) : IPdfSignatureSigningConsumer
{
    private readonly List<byte[]> owners = new();
    private byte[][] certificates = [];
    private SignatureBudget? budget;
    private SignatureVerificationSettings? verificationSettings;
    internal string? FieldName;
    private string? reason, location;
    private DateTimeOffset? signingTime;
    internal int KeyBits, CmsLength;
    internal PdfSignatureAppendFacts? Facts;
    internal PdfSignatureVerificationReport? Verification;

    internal static PdfSignatureSigningRequest Validate(PdfSignatureSigningOptions signingOptions, bool asynchronous = false)
    {
        ArgumentNullException.ThrowIfNull(signingOptions);
        ValidateTimestamp(signingOptions.Timestamp, asynchronous);
        var o = signingOptions; var l = o.Limits;
        if (l is null || l.MaxSigningSourceBytes <= 0 || l.MaxSigningOutputBytes <= 0 || l.MaxSigningScratchBytes <= 0
            || l.MaxSigningCertificates <= 0 || l.MaxSigningCertificateBytes <= 0 || l.MaxSigningCmsBytes <= 0
            || l.MaxSigningRevisionObjects <= 0 || l.MaxSigningReferences <= 0 || l.MaxSigningDepth <= 0 || l.MaxSigningPriorSignatures <= 0
            || l.MaxSigningAccountedStorageBytes <= 0 || l.MaxSigningWork <= 0 || o.Deadline <= TimeSpan.Zero
            || o.Deadline == Timeout.InfiniteTimeSpan || o.ContentsReservationBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(signingOptions), "Positive finite signing limits are required.");
        if (o.FieldName is null || o.FieldName.Length == 0 || o.SigningCertificate.IsEmpty || o.AdditionalCertificates is null)
            throw new ArgumentException("A field name and signing certificate are required.", nameof(signingOptions));
        CheckText(o.FieldName); CheckText(o.Reason); CheckText(o.Location);
        if (o.ExistingSignatures is not PdfExistingSignatureSigningPolicy.RequireNone and not PdfExistingSignatureSigningPolicy.PreserveApprovalSignatures)
            throw new ArgumentOutOfRangeException(nameof(signingOptions), "Unknown existing-signature policy.");
        return new(l.MaxSigningSourceBytes, l.MaxSigningOutputBytes, l.MaxSigningScratchBytes, l.MaxSigningRevisionObjects,
            l.MaxSigningReferences, l.MaxSigningDepth, l.MaxSigningAccountedStorageBytes, l.MaxSigningWork, o.Deadline,
            o.LeaveOpen, o.ScratchFactory, o.AsyncScratchFactory,
            o.ExistingSignatures == PdfExistingSignatureSigningPolicy.PreserveApprovalSignatures, l.MaxSigningPriorSignatures);
        static void CheckText(string? value)
        {
            if (value is null) return;
            if (value.Length > 4096) throw new ArgumentException("Signing text exceeds the selected 4096-code-unit profile.", nameof(signingOptions));
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (char.IsHighSurrogate(c)) { if (++i == value.Length || !char.IsLowSurrogate(value[i])) throw new ArgumentException("Invalid UTF-16 signing text.", nameof(signingOptions)); }
                else if (char.IsLowSurrogate(c)) throw new ArgumentException("Invalid UTF-16 signing text.", nameof(signingOptions));
            }
        }
    }

    public void Snapshot(PdfSignatureSigningContext operation)
    {
        var l = options.Limits;
        int count = options.AdditionalCertificates.Count;
        if (count < 0 || count == int.MaxValue || count + 1 > l.MaxSigningCertificates) throw operationLimit("MaxSigningCertificates");
        operation.Reserve(checked(512L + 16L * (count + 1))); operation.Work(count + 1L);
        certificates = new byte[count + 1][];
        long total = 0;
        certificates[0] = Copy(options.SigningCertificate);
        for (int i = 0; i < count; i++) certificates[i + 1] = Copy(options.AdditionalCertificates[i]);
        if (options.AdditionalCertificates.Count != count) throw new ArgumentException("Signing certificates changed during snapshot.", "signingOptions");
        FieldName = Text(options.FieldName); reason = Text(options.Reason); location = Text(options.Location); signingTime = options.SigningTime;
        if (options.Timestamp is { } timestamp)
        {
            timestampProvider = timestamp.Provider; timestampProviderAsync = timestamp.AsyncProvider;
            timestampPolicy = Text(timestamp.RequestedPolicyOid);
            timestampRequestLimit = timestamp.MaxRequestBytes; timestampResponseLimit = timestamp.MaxResponseBytes;
        }
        if (options.ContentsReservationBytes > 1048576) throw operationLimit("MaxContentsBytes");
        var inspection = new PdfSignatureInspectionOptions {
            MaxInputBytes = l.MaxSigningOutputBytes, MaxScratchBytes = l.MaxSigningScratchBytes,
            MaxContentsBytes = Math.Min(1048576, options.ContentsReservationBytes),
            MaxAggregateContentsBytes = Math.Min(8388608L, options.ContentsReservationBytes),
            MaxAccountedStorageBytes = l.MaxSigningAccountedStorageBytes, MaxWorkPerOperation = l.MaxSigningWork, Deadline = options.Deadline };
        // Trust/revocation retain null defaults: final-candidate integrity does not build a chain.
        verificationSettings = SignatureVerificationSettings.Snapshot(new PdfSignatureVerificationOptions { Inspection = inspection,
            TimestampVerification = options.Timestamp is null ? null : new PdfSignatureTimestampVerificationOptions(),
            MaxAccountedStorageBytes = l.MaxSigningAccountedStorageBytes, MaxWorkPerOperation = l.MaxSigningWork, Deadline = options.Deadline });
        budget = new SignatureBudget(verificationSettings, operation.Operation, operation.Work, operation.Reserve, operation.Release, operation.Check);
        byte[] Copy(ReadOnlyMemory<byte> source)
        {
            if (source.IsEmpty) throw new ArgumentException("An empty signing certificate is not allowed.", "signingOptions");
            if (source.Length > l.MaxSigningCertificateBytes - total) throw operationLimit("MaxSigningCertificateBytes");
            total += source.Length; operation.Work(2L * source.Length); operation.Reserve(64L + source.Length);
            var bytes = new byte[source.Length];
            try
            {
                for (int at = 0; at < bytes.Length;)
                { int take = Math.Min(1024, bytes.Length - at); operation.Work(take); source.Span.Slice(at, take).CopyTo(bytes.AsSpan(at)); at += take; }
                operation.Reserve(128); owners.Add(bytes); return bytes;
            }
            catch { CryptographicOperations.ZeroMemory(bytes); throw; }
        }
        string? Text(string? text)
        {
            if (text is null) return null;
            operation.Work(text.Length); operation.Reserve(64L + 2L * text.Length);
            return new string(text.AsSpan());
        }
        PdfException operationLimit(string name) => PdfException.ResourceLimit(operation.Operation, name);
    }

    public async ValueTask SignAsync(PdfSignatureSigningContext operation, CancellationToken token)
    {
        var b = budget!;
        await VerifyPriorSignatures(operation, b).ConfigureAwait(false);
        CmsCertificate leaf;
        try
        {
            foreach (var certificate in certificates) { b.Certificate(certificate.Length); SignatureDer.Preflight(certificate, b, AsnEncodingRules.DER); }
            leaf = SignatureCms.Certificate(certificates[0], b);
            // All supplied certificate branches are admitted before loading a provider.
            for (int i = 1; i < certificates.Length; i++) SignatureCms.Certificate(certificates[i], b);
            if (leaf.KeyFailure is not null || leaf.KeyBits is < 2048 or > 4096
                || leaf.Exponent.Length != 3 || leaf.Exponent.Span[0] != 1 || leaf.Exponent.Span[1] != 0
                || leaf.Exponent.Span[2] != 1) throw Failure("SigningCertificateProfile");
        }
        catch (CmsFault) { throw Failure("SigningCertificateProfile"); }
        catch (AsnContentException) { throw Failure("SigningCertificateProfile"); }
        KeyBits = leaf.KeyBits;
        byte[]? pdfDigest = null, attributes = null, attributeDigest = null, signature = null, cms = null,
            timestampResponse = null, timestampNonce = null;
        IncrementalHash? hash = null; X509Certificate2? certificateHandle = null; RSA? key = null; Exception? primary = null;
        try
        {
            b.Reserve(1048576L + 8L * leaf.Der.Length + 131072); b.Work(8192L + leaf.Der.Length);
            try
            {
                certificateHandle = X509CertificateLoader.LoadCertificate(leaf.Der.Span);
                key = certificateHandle.GetRSAPublicKey(); hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            }
            catch (Exception error) when (IsProvider(error)) { throw Failure("CryptoProviderUnavailable"); }
            b.Check(); if (key is null || key.KeySize != leaf.KeyBits) throw Failure("SigningCertificateProfile");
            Facts = await operation.StageAsync(FieldName!, options.ContentsReservationBytes, reason, location, signingTime).ConfigureAwait(false);
            await operation.VisitRangesAsync(bytes => {
                b.HashBytes(bytes.Length);
                try { hash.AppendData(bytes.Span); } catch (Exception error) when (IsProvider(error)) { throw Failure("CryptoProviderUnavailable"); }
                b.Check(); return ValueTask.CompletedTask;
            }).ConfigureAwait(false);
            pdfDigest = b.Bytes(32); b.Work(4096);
            FinishHash(hash, pdfDigest);
            attributes = Attributes(pdfDigest, b); attributeDigest = b.Bytes(32); b.HashBytes(attributes.Length);
            try { hash.AppendData(attributes); } catch (Exception error) when (IsProvider(error)) { throw Failure("CryptoProviderUnavailable"); }
            FinishHash(hash, attributeDigest);
            b.Check(); ReadOnlyMemory<byte> returned;
            try { returned = asynchronous ? await asyncProvider!(attributeDigest, token).ConfigureAwait(false) : syncProvider!(attributeDigest, token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception) { throw Failure("ProviderFailure"); }
            b.Check();
            if (returned.Length != (leaf.KeyBits + 7) / 8) throw Failure("ProviderSignatureSize");
            signature = b.Bytes(returned.Length); b.Work(returned.Length);
            try { returned.CopyTo(signature); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception) { throw Failure("ProviderFailure"); }
            b.Work(4096L + 16L * leaf.KeyBits);
            bool valid;
            try { valid = key.VerifyHash(attributeDigest, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1); }
            catch (Exception error) when (IsProvider(error)) { throw Failure("CryptoProviderUnavailable"); }
            b.Check(); if (!valid) throw Failure("ProviderSignatureMismatch");
            ReadOnlyMemory<byte> timestampToken = default;
            if (timestampProvider is not null || timestampProviderAsync is not null)
            {
                var acquired = await AcquireTimestamp(signature, b, token).ConfigureAwait(false);
                timestampResponse = acquired.Response; timestampNonce = acquired.Nonce; timestampToken = acquired.Token;
            }
            cms = Cms(leaf, attributes, signature, b, timestampToken); CmsLength = cms.Length;
            if (cms.Length > options.ContentsReservationBytes) throw Failure("ContentsReservationTooSmall");
            b.Reserve(256);
            var verifier = new SignatureIntegrityConsumer(verificationSettings!, b, timestampNonce is null
                ? null : new SignatureTimestampBinding(signature, timestampNonce, timestampPolicy));
            var inventory = await operation.CompleteAsync(cms, verificationSettings!.Inspection, verifier, FieldName!).ConfigureAwait(false);
            int verified = 0; bool timestampVerified = timestampNonce is null;
            for (int i = 0; i < inventory.Signatures.Count; i++)
            {
                b.Work(1); if (inventory.Signatures[i].Coverage == PdfSignatureCoverage.UnsignedPlaceholder) continue;
                var result = verifier.Results![i];
                if (result.CmsIntegrity != PdfCmsIntegrityStatus.AllSignersVerified) throw Failure("FinalCandidateIntegrity"); verified++;
                if (timestampNonce is not null && inventory.Signatures[i].FieldPath == FieldName
                    && inventory.Signatures[i].RevisionIndex == 0)
                {
                    if (result.Signers.Count != 1 || result.Signers[0].Timestamp.Status != PdfTimestampIntegrityStatus.Verified
                        || result.Signers[0].Timestamp.RequestBinding != PdfTimestampRequestBinding.Matches)
                        throw Failure("FinalCandidateTimestampIntegrity");
                    Timestamp = result.Signers[0].Timestamp;
                    timestampVerified = true;
                }
            }
            if (verified < operation.PriorSignatures.Count + 1) throw Failure("FinalCandidateIntegrity");
            if (!timestampVerified) throw Failure("FinalCandidateTimestampIntegrity");
            BuildPriorFacts(operation, inventory, verifier.Results!, b);
            b.Reserve(512); Verification = new(inventory, verifier.Results!);
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            Exception? cleanup = null;
            try { hash?.Dispose(); } catch (Exception error) { cleanup ??= error; }
            try { key?.Dispose(); } catch (Exception error) { cleanup ??= error; }
            try { certificateHandle?.Dispose(); } catch (Exception error) { cleanup ??= error; }
            b.Clear(timestampResponse); b.Clear(timestampNonce);
            b.Clear(cms); b.Clear(signature); b.Clear(attributeDigest); b.Clear(attributes); b.Clear(pdfDigest);
            if (primary is null && cleanup is not null)
            {
                if (IsProvider(cleanup)) throw Failure("CryptoProviderUnavailable");
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cleanup).Throw();
            }
        }
        PdfException Failure(string why) => PdfSignatureSigningBridge.Failure(operation.Operation, why);
        void FinishHash(IncrementalHash digest, byte[] output)
        {
            try { if (!digest.TryGetHashAndReset(output, out int length) || length != 32) throw Failure("CryptoProviderUnavailable"); }
            catch (Exception error) when (IsProvider(error)) { throw Failure("CryptoProviderUnavailable"); }
            b.Check();
        }
    }

    public void Retire()
    {
        foreach (var bytes in owners) CryptographicOperations.ZeroMemory(bytes);
        owners.Clear(); Array.Clear(certificates); certificates = [];
        budget?.Dispose(); budget = null;
    }
    private static bool IsProvider(Exception error) => error is CryptographicException or NotSupportedException;
}
