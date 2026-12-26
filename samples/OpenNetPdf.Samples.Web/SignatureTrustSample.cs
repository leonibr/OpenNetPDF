namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureTrustSample
{
    internal const string Status = "Implemented — verification deferred";
    internal static readonly string[] Controls = ["anchors-cap", "intermediates-cap", "path-depth-cap",
        "certificate-bytes-cap", "certificate-total-cap", "chain-builds-cap", "work-cap", "storage-cap",
        "missing-time", "empty-anchors", "invalid-limit", "pre-cancel"];

    internal static async Task<object> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        using var source = Create(recipe, token);
        var withoutTrust = await Observe(source, asynchronous, false, null, token).ConfigureAwait(false);
        bool requested = recipe != "default-no-trust";
        var first = await Observe(source, asynchronous, requested, null, token).ConfigureAwait(false);
        var second = await Observe(source, asynchronous, requested, null, token).ConfigureAwait(false);
        return new { status = Status, recipe, asynchronous, sourceBytes = source.Bytes.Length,
            callerEvaluationTime = source.Instant, trustRequested = requested,
            explicitAnchors = source.Anchors.Length, suppliedIntermediates = source.Intermediates.Length,
            withoutTrust, first, second,
            interpretation = "Actual per-signer path findings under explicit caller policy, separate from CMS integrity and byte coverage. Teaching roots are trusted only if explicitly supplied; no expected path outcome is substituted. Caller evaluation time is not trusted signing time; revocation and permitted changes remain NotEvaluated." };
    }

    private static PdfSignatureVerificationOptions Options(TeachingSource source, bool requested, string? control) => new() {
        Inspection = new() { MaxInputBytes = 65536, MaxScratchBytes = 65536, MaxRevisions = 8,
            MaxSignatures = 32, MaxFieldNodes = 128, MaxByteRangePairs = 8, MaxContentsBytes = 8192,
            MaxAggregateContentsBytes = 131072, MaxAccountedStorageBytes = 33554432,
            MaxWorkPerOperation = 50000000, Deadline = TimeSpan.FromSeconds(30) },
        MaxSignersPerSignature = 4, MaxCertificates = 8, MaxCertificateBytes = 8192,
        MaxAggregateCertificateBytes = 65536, MaxAsn1Depth = 32, MaxAsn1Nodes = 32768,
        MaxAttributesPerSigner = 32, MaxSignedAttributesBytes = 8192, MaxHashedBytes = 1048576,
        MaxAccountedStorageBytes = control == "storage-cap" ? 1 : 33554432,
        MaxWorkPerOperation = control == "work-cap" ? 1 : 50000000, Deadline = TimeSpan.FromSeconds(30),
        Trust = !requested ? null : new PdfSignatureTrustOptions {
            TrustAnchors = control == "empty-anchors" ? [] : source.Anchors.Select(bytes => (ReadOnlyMemory<byte>)bytes).ToArray(),
            IntermediateCertificates = source.Intermediates.Select(bytes => (ReadOnlyMemory<byte>)bytes).ToArray(),
            EvaluationTime = control == "missing-time" ? null : source.Instant,
            MaxTrustAnchors = control == "invalid-limit" ? 0 : control == "anchors-cap" ? 1 : 4,
            MaxIntermediateCertificates = control == "intermediates-cap" ? 1 : 4,
            MaxPathDepth = control == "path-depth-cap" ? 1 : 6,
            MaxCertificateBytes = control == "certificate-bytes-cap" ? 1 : 8192,
            MaxAggregateCertificateBytes = control == "certificate-total-cap" ? 1 : 65536,
            MaxChainBuilds = control == "chain-builds-cap" ? 1 : 8
        }
    };

    private static async Task<object> Observe(TeachingSource source, bool asynchronous, bool trust, string? control, CancellationToken token)
    {
        var input = new SignatureInventorySample.Input(source.Bytes, asynchronous, seekable: true);
        var scratch = new SignatureInventorySample.ScratchFactory(false);
        var open = new PdfOpenOptions { LeaveOpen = false, MaxInputBytes = 65536, MaxScratchBytes = 65536,
            MaxIndirectObjects = 128, MaxPages = 2, MaxAccountedStorageBytes = 33554432,
            MaxWorkPerOperation = 50000000, Deadline = TimeSpan.FromSeconds(30),
            ScratchFactory = asynchronous ? null : scratch, AsyncScratchFactory = asynchronous ? scratch : null };
        Exception? primary = null; PdfSignatureVerificationReport? report = null;
        bool sourceClosedByVerifier = false, scratchClosedByVerifier = false;
        try
        {
            report = asynchronous
                ? await PdfSignatureVerifier.VerifyAsync(input, open, Options(source, trust, control), token).ConfigureAwait(false)
                : PdfSignatureVerifier.Verify(input, open, Options(source, trust, control), token);
            sourceClosedByVerifier = input.Closed; scratchClosedByVerifier = scratch.Last?.Closed ?? false;
        }
        catch (Exception error) { primary = error; throw; }
        finally { await SignatureInventorySample.Close(input, scratch, asynchronous, primary).ConfigureAwait(false); }
        return new { report,
            signatures = report!.Signatures.Select(item => new { item.SignatureIndex, integrity = item.CmsIntegrity.ToString(),
                coverage = report.Inventory.Signatures[item.SignatureIndex].Coverage.ToString(),
                report.Inventory.Signatures[item.SignatureIndex].CurrentWholeCoverage,
                report.Inventory.Signatures[item.SignatureIndex].HasLaterBytes,
                signers = item.Signers.Select(signer => new { signer.SignerIndex, integrity = signer.Status.ToString(),
                    signer.Certificate, path = signer.Trust.PathStatus.ToString(), signer.Trust.EvaluationTime,
                    signer.Trust.PathLength, signer.Trust.ExplicitAnchorIndex, statusFlags = signer.Trust.StatusFlags.ToString(),
                    signer.Trust.DiagnosticReason }).ToArray(), item.Revocation, item.TrustedTime, item.PermittedChanges }).ToArray(),
            ownership = new { sourceClosedByVerifier, scratchClosedByVerifier, sourceClosed = input.Closed,
                input.SyncReads, input.AsyncReads, input.AsyncDisposed, scratch = scratch.Facts() } };
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        string recipe = control switch { "anchors-cap" => "duplicate-anchors", "intermediates-cap" => "duplicate-intermediates",
            "chain-builds-cap" => "two-signers", _ => "explicit-root" };
        using var source = Create(recipe, token);
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token);
        if (control == "pre-cancel") cancelled.Cancel();
        object observation;
        try
        {
            await Observe(source, asynchronous, true, control, cancelled.Token).ConfigureAwait(false);
            throw new InvalidOperationException("The selected fixed trust control did not produce its failure.");
        }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
            && error.Operation == (asynchronous ? "VerifyAsync" : "Verify") && error.LimitName == Limit(control))
        { observation = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        catch (ArgumentException error) when (control is "missing-time" or "empty-anchors" or "invalid-limit")
        { observation = new { code = error.GetType().Name, error.ParamName }; }
        catch (OperationCanceledException error) when (control == "pre-cancel" && error.CancellationToken == cancelled.Token)
        { observation = new { code = "OperationCanceledException", originalToken = true }; }
        var retry = await Observe(source, asynchronous, true, null, token).ConfigureAwait(false);
        return new { status = Status, control, asynchronous, observation, retry,
            interpretation = "Actual named limit/argument/cancellation observations with independent retry; no chain, trust, integrity or timing assertion is synthesized." };
    }

    private static string? Limit(string control) => control switch {
        "anchors-cap" => "MaxTrustAnchors", "intermediates-cap" => "MaxIntermediateCertificates",
        "path-depth-cap" => "MaxPathDepth", "certificate-bytes-cap" => "MaxCertificateBytes",
        "certificate-total-cap" => "MaxAggregateCertificateBytes", "chain-builds-cap" => "MaxChainBuilds",
        "work-cap" => "MaxWorkPerOperation", "storage-cap" => "MaxAccountedStorageBytes", _ => null
    };
}
