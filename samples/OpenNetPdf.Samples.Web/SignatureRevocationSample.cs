namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureRevocationSample
{
    internal const string Status = "Implemented — verification deferred";
    internal static readonly string[] Controls = ["artifacts-cap", "targets-cap", "crl-bytes-cap", "aggregate-bytes-cap",
        "entries-cap", "extensions-cap", "public-key-checks-cap", "asn-depth-cap", "asn-nodes-cap", "work-cap", "storage-cap",
        "invalid-age", "invalid-skew", "invalid-limit", "missing-time", "pre-cancel"];

    private static PdfSignatureVerificationOptions Options(TeachingSource source, bool revocation, string? control) => new() {
        Inspection = new() { MaxInputBytes = 65536, MaxScratchBytes = 65536, MaxRevisions = 8, MaxSignatures = 16,
            MaxFieldNodes = 64, MaxByteRangePairs = 8, MaxContentsBytes = 8192, MaxAggregateContentsBytes = 32768,
            MaxAccountedStorageBytes = 33554432, MaxWorkPerOperation = 50000000, Deadline = TimeSpan.FromSeconds(30) },
        MaxSignersPerSignature = 4, MaxCertificates = 8, MaxCertificateBytes = 8192, MaxAggregateCertificateBytes = 65536,
        MaxAsn1Depth = control == "asn-depth-cap" ? 1 : 32, MaxAsn1Nodes = control == "asn-nodes-cap" ? 1 : 32768,
        MaxAttributesPerSigner = 32, MaxSignedAttributesBytes = 8192, MaxHashedBytes = 1048576,
        MaxAccountedStorageBytes = control == "storage-cap" ? 1 : 33554432,
        MaxWorkPerOperation = control == "work-cap" ? 1 : 50000000, Deadline = TimeSpan.FromSeconds(30),
        Trust = new() {
            TrustAnchors = source.Anchors.Select(value => (ReadOnlyMemory<byte>)value).ToArray(),
            IntermediateCertificates = source.Intermediates.Select(value => (ReadOnlyMemory<byte>)value).ToArray(),
            EvaluationTime = control == "missing-time" ? null : EvaluationInstant,
            MaxTrustAnchors = 4, MaxIntermediateCertificates = 4, MaxPathDepth = 6,
            MaxCertificateBytes = 8192, MaxAggregateCertificateBytes = 65536, MaxChainBuilds = 8,
            Revocation = !revocation ? null : new() {
                Evidence = source.Evidence.Select(value => new PdfSignatureRevocationEvidence(PdfSignatureRevocationEvidenceKind.Crl, value)).ToArray(),
                MaxCrlAge = control == "invalid-age" ? TimeSpan.Zero : TimeSpan.FromDays(7),
                ClockSkew = control == "invalid-skew" ? TimeSpan.FromMinutes(6) : TimeSpan.Zero,
                Limits = new() {
                    MaxRevocationArtifacts = control == "invalid-limit" ? 0 : control == "artifacts-cap" ? 1 : 8,
                    MaxRevocationTargets = control == "targets-cap" ? 1 : 8,
                    MaxCrlBytes = control == "crl-bytes-cap" ? 1 : 8192,
                    MaxAggregateRevocationBytes = control == "aggregate-bytes-cap" ? 1 : 32768,
                    MaxCrlEntries = control == "entries-cap" ? 1 : 16,
                    MaxRevocationExtensions = control == "extensions-cap" ? 1 : 32,
                    MaxRevocationPublicKeyChecks = control == "public-key-checks-cap" ? 1 : 8 }
            }
        }
    };

    private static async Task<object> Observe(TeachingSource source, bool asynchronous, bool revocation, string? control, CancellationToken token)
    {
        var input = new SignatureInventorySample.Input(source.Bytes, asynchronous, seekable: true);
        var scratch = new SignatureInventorySample.ScratchFactory(false);
        var open = new PdfOpenOptions { LeaveOpen = false, MaxInputBytes = 65536, MaxScratchBytes = 65536,
            MaxPages = 2, MaxIndirectObjects = 128, MaxAccountedStorageBytes = 33554432,
            MaxWorkPerOperation = 50000000, Deadline = TimeSpan.FromSeconds(30),
            ScratchFactory = asynchronous ? null : scratch, AsyncScratchFactory = asynchronous ? scratch : null };
        Exception? primary = null; PdfSignatureVerificationReport? report = null;
        bool sourceClosedByVerifier = false, scratchClosedByVerifier = false;
        try
        {
            report = asynchronous
                ? await PdfSignatureVerifier.VerifyAsync(input, open, Options(source, revocation, control), token).ConfigureAwait(false)
                : PdfSignatureVerifier.Verify(input, open, Options(source, revocation, control), token);
            sourceClosedByVerifier = input.Closed; scratchClosedByVerifier = scratch.Last?.Closed ?? false;
        }
        catch (Exception error) { primary = error; throw; }
        finally { await SignatureInventorySample.Close(input, scratch, asynchronous, primary).ConfigureAwait(false); }
        return new { report,
            findings = report!.Signatures.Select(signature => new { signature.SignatureIndex,
                integrity = signature.CmsIntegrity.ToString(), coverage = report.Inventory.Signatures[signature.SignatureIndex].Coverage.ToString(),
                signers = signature.Signers.Select(signer => new { signer.SignerIndex, integrity = signer.Status.ToString(),
                    path = signer.Trust.PathStatus.ToString(), revocationSummary = signer.Trust.Revocation,
                    details = signer.Trust.RevocationDetails }).ToArray() }).ToArray(),
            ownership = new { sourceClosedByVerifier, scratchClosedByVerifier, sourceClosed = input.Closed,
                input.SyncReads, input.AsyncReads, input.AsyncDisposed, scratch = scratch.Facts() } };
    }

    internal static async Task<object> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var source = Create(recipe, token);
        int sourceBytes = source.Bytes.Length, artifacts = source.Evidence.Length, intermediates = source.Intermediates.Length;
        var withoutRevocation = await Observe(source, asynchronous, false, null, token).ConfigureAwait(false);
        bool requested = recipe != "default-not-evaluated";
        var first = await Observe(source, asynchronous, requested, null, token).ConfigureAwait(false);
        var second = await Observe(source, asynchronous, requested, null, token).ConfigureAwait(false);
        source.Dispose();
        return new { status = Status, recipe, asynchronous, sourceBytes, artifacts, intermediates,
            evaluationTime = EvaluationInstant, revocationRequested = requested, callerBuffersRetired = source.Closed,
            withoutRevocation, first, second,
            interpretation = "Actual detached findings after input/scratch closure and caller DER retirement. CRLs apply to every selected non-anchor certificate with its actual next issuer. Missing/unsupported/stale evidence is not Good; NoRevocationReported is only the supplied authenticated assertion at caller time. CMS integrity, path policy, coverage, revocation and trusted time are independent. No check was executed during implementation." };
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        string recipe = control == "entries-cap" ? "complete-unrelated"
            : control is "artifacts-cap" or "targets-cap" or "public-key-checks-cap" ? "chain-complete" : "complete-empty";
        using var source = Create(recipe, token);
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token);
        if (control == "pre-cancel") cancelled.Cancel();
        object observation;
        try
        {
            await Observe(source, asynchronous, true, control, cancelled.Token).ConfigureAwait(false);
            throw new InvalidOperationException("The fixed revocation control did not produce its selected observation.");
        }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
            && error.Operation == (asynchronous ? "VerifyAsync" : "Verify") && Limit(control) is { } limit && error.LimitName == limit)
        { observation = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        catch (ArgumentException error) when ((control is "invalid-age" or "invalid-skew" or "invalid-limit" or "missing-time") && error.ParamName == "options")
        { observation = new { code = error.GetType().Name, error.ParamName }; }
        catch (OperationCanceledException error) when (control == "pre-cancel" && error.CancellationToken == cancelled.Token)
        { observation = new { code = "OperationCanceledException", originalToken = true }; }
        var retry = await Observe(source, asynchronous, true, null, token).ConfigureAwait(false);
        source.Dispose();
        return new { status = Status, control, asynchronous, observation, retry, callerBuffersRetired = source.Closed,
            interpretation = "Fixed setup is outside narrow caps/options/cancellation catches; an independent retry reports actual findings. No expected CRL conclusion, assertion or timing claim is substituted." };
    }
    private static string? Limit(string control) => control switch {
        "artifacts-cap" => "MaxRevocationArtifacts", "targets-cap" => "MaxRevocationTargets", "crl-bytes-cap" => "MaxCrlBytes",
        "aggregate-bytes-cap" => "MaxAggregateRevocationBytes", "entries-cap" => "MaxCrlEntries", "extensions-cap" => "MaxRevocationExtensions",
        "public-key-checks-cap" => "MaxRevocationPublicKeyChecks", "asn-depth-cap" => "MaxAsn1Depth", "asn-nodes-cap" => "MaxAsn1Nodes",
        "work-cap" => "MaxWorkPerOperation", "storage-cap" => "MaxAccountedStorageBytes", _ => null
    };
}
