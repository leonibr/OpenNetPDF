namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureEmbeddedEvidenceSample
{
    internal const string Status = "Implemented — verification deferred";
    internal static readonly string[] Controls = ["stores-cap", "vri-cap", "artifacts-cap", "certificate-bytes-cap", "crl-bytes-cap",
        "ocsp-bytes-cap", "timestamp-bytes-cap", "decoded-cap", "references-cap", "depth-cap", "identifier-cap",
        "work-cap", "storage-cap", "invalid-limit", "missing-time", "pre-cancel"];
    private static PdfSignatureVerificationOptions Options(TeachingSource source, string recipe, bool embedded, bool trust, string? control) => new() {
        Inspection = new() { MaxInputBytes = 65536, MaxScratchBytes = 65536, MaxRevisions = 8, MaxSignatures = 16,
            MaxFieldNodes = 64, MaxByteRangePairs = 8, MaxContentsBytes = 8192, MaxAggregateContentsBytes = 65536,
            MaxAccountedStorageBytes = 33554432, MaxWorkPerOperation = 50000000, Deadline = TimeSpan.FromSeconds(30) },
        MaxSignersPerSignature = 4, MaxCertificates = 16, MaxCertificateBytes = 8192, MaxAggregateCertificateBytes = 65536,
        MaxAsn1Depth = 32, MaxAsn1Nodes = 32768, MaxAttributesPerSigner = 32, MaxSignedAttributesBytes = 8192,
        MaxHashedBytes = 1048576, MaxAccountedStorageBytes = control == "storage-cap" ? 1 : 33554432,
        MaxWorkPerOperation = control == "work-cap" ? 1 : 50000000, Deadline = TimeSpan.FromSeconds(30),
        EmbeddedEvidence = !embedded ? null : new() {
            IncludeHistoricalStores = recipe != "current-only", UseCertificatesAsIntermediates = recipe != "certificates-disabled",
            UseForRevocation = recipe != "revocation-disabled", Limits = new() {
                MaxEmbeddedStores = control == "invalid-limit" ? 0 : control == "stores-cap" ? 1 : 8,
                MaxEmbeddedVriEntries = control == "vri-cap" ? 1 : 8, MaxEmbeddedArtifacts = control == "artifacts-cap" ? 1 : 16,
                MaxEmbeddedCertificateBytes = control == "certificate-bytes-cap" ? 1 : 8192,
                MaxEmbeddedCrlBytes = control == "crl-bytes-cap" ? 1 : 8192,
                MaxEmbeddedOcspBytes = control == "ocsp-bytes-cap" ? 1 : 16384,
                MaxEmbeddedTimestampBytes = control == "timestamp-bytes-cap" ? 1 : 8192,
                MaxEmbeddedDecodedBytes = control == "decoded-cap" ? 1 : 65536,
                MaxEmbeddedReferences = control == "references-cap" ? 1 : 128,
                MaxEmbeddedDepth = control == "depth-cap" ? 1 : 16, MaxEmbeddedIdentifierBytes = control == "identifier-cap" ? 1 : 65536 }
        },
        Trust = !trust ? null : new() {
            TrustAnchors = [source.Anchor], IntermediateCertificates = [], EvaluationTime = control == "missing-time" ? null : Instant,
            MaxTrustAnchors = 4, MaxIntermediateCertificates = 16, MaxPathDepth = 6, MaxCertificateBytes = 8192,
            MaxAggregateCertificateBytes = 65536, MaxChainBuilds = 16,
            Revocation = new() { Evidence = [], MaxCrlAge = TimeSpan.FromDays(7), MaxOcspAge = TimeSpan.FromHours(24),
                Limits = new() { MaxRevocationArtifacts = 16, MaxRevocationTargets = 8, MaxCrlBytes = 8192, MaxOcspBytes = 16384,
                    MaxAggregateRevocationBytes = 65536, MaxCrlEntries = 16, MaxOcspResponses = 16,
                    MaxRevocationExtensions = 64, MaxRevocationPublicKeyChecks = 32 } }
        }
    };
    private static async Task<object> Observe(TeachingSource source, string recipe, bool asynchronous, bool embedded, bool trust, string? control, CancellationToken token)
    {
        var input = new SignatureInventorySample.Input(source.Pdf, asynchronous, true);
        var scratch = new SignatureInventorySample.ScratchFactory(false);
        var open = new PdfOpenOptions { LeaveOpen = false, MaxInputBytes = 65536, MaxScratchBytes = 65536, MaxPages = 2,
            MaxIndirectObjects = 128, MaxAccountedStorageBytes = 33554432, MaxWorkPerOperation = 50000000,
            Deadline = TimeSpan.FromSeconds(30), ScratchFactory = asynchronous ? null : scratch, AsyncScratchFactory = asynchronous ? scratch : null };
        Exception? primary = null; PdfSignatureVerificationReport? report = null;
        bool sourceClosedByVerifier = false, scratchClosedByVerifier = false;
        try
        {
            report = asynchronous
                ? await PdfSignatureVerifier.VerifyAsync(input, open, Options(source, recipe, embedded, trust, control), token).ConfigureAwait(false)
                : PdfSignatureVerifier.Verify(input, open, Options(source, recipe, embedded, trust, control), token);
            sourceClosedByVerifier = input.Closed; scratchClosedByVerifier = scratch.Last?.Closed ?? false;
        }
        catch (Exception error) { primary = error; throw; }
        finally { await SignatureInventorySample.Close(input, scratch, asynchronous, primary).ConfigureAwait(false); }
        return new { report, embeddedRequested = embedded, trustRequested = trust,
            ownership = new { sourceClosedByVerifier, scratchClosedByVerifier, sourceClosed = input.Closed,
                input.SyncReads, input.AsyncReads, input.AsyncDisposed, scratch = scratch.Facts() } };
    }
    internal static async Task<object> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var source = Create(recipe, token); int sourceBytes = source.Pdf.Length;
        bool trust = recipe != "embedded-root-no-trust", embedded = recipe != "default-null";
        var withoutEmbedded = await Observe(source, recipe, asynchronous, false, trust, null, token).ConfigureAwait(false);
        var inventoryOnly = await Observe(source, recipe, asynchronous, true, false, null, token).ConfigureAwait(false);
        var first = await Observe(source, recipe, asynchronous, embedded, trust, null, token).ConfigureAwait(false);
        var second = await Observe(source, recipe, asynchronous, embedded, trust, null, token).ConfigureAwait(false);
        source.Dispose();
        return new { status = Status, recipe, asynchronous, sourceBytes, source.Construction, evaluationTime = trust ? Instant : (DateTimeOffset?)null,
            withoutEmbedded, inventoryOnly, first, second, callerBuffersRetired = source.Closed,
            interpretation = "Actual historical-view inventory and opt-in policy findings after source/scratch and caller-buffer retirement. Embedded certificates are untrusted intermediates, never anchors. Later DSS membership/TU/TS and a VRI identifier establish no trusted historical existence time or PAdES level. The copied-definition source is deliberately not a new valid signature. No generation/crypto/verification/check ran during implementation." };
    }
    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        string recipe = control switch { "stores-cap" => "historical-replaced", "vri-cap" => "shared-refs",
            "ocsp-bytes-cap" => "global-ocsp", "timestamp-bytes-cap" => "ts-presence",
            "depth-cap" or "identifier-cap" => "vri-padded", _ => "both-global" };
        using var source = Create(recipe, token);
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token);
        if (control == "pre-cancel") cancelled.Cancel(); object observation;
        try
        {
            await Observe(source, recipe, asynchronous, true, true, control, cancelled.Token).ConfigureAwait(false);
            throw new InvalidOperationException("The fixed embedded-evidence control did not produce its selected observation.");
        }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
            && error.Operation == (asynchronous ? "VerifyAsync" : "Verify") && Limit(control) is { } limit && error.LimitName == limit)
        { observation = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        catch (ArgumentException error) when ((control is "invalid-limit" or "missing-time") && error.ParamName == "options")
        { observation = new { code = error.GetType().Name, error.ParamName }; }
        catch (OperationCanceledException error) when (control == "pre-cancel" && error.CancellationToken == cancelled.Token)
        { observation = new { code = "OperationCanceledException", originalToken = true }; }
        var retry = await Observe(source, recipe, asynchronous, true, true, null, token).ConfigureAwait(false);
        source.Dispose(); return new { status = Status, control, asynchronous, observation, retry, callerBuffersRetired = source.Closed,
            interpretation = "Fixed original source setup precedes narrow cap/options/cancellation catches and an independent retry. No unrelated source/filter/I/O failure is swallowed or converted into complete evidence." };
    }
    private static string? Limit(string control) => control switch {
        "stores-cap" => "MaxEmbeddedStores", "vri-cap" => "MaxEmbeddedVriEntries", "artifacts-cap" => "MaxEmbeddedArtifacts",
        "certificate-bytes-cap" => "MaxEmbeddedCertificateBytes", "crl-bytes-cap" => "MaxEmbeddedCrlBytes", "ocsp-bytes-cap" => "MaxEmbeddedOcspBytes",
        "timestamp-bytes-cap" => "MaxEmbeddedTimestampBytes", "decoded-cap" => "MaxEmbeddedDecodedBytes", "references-cap" => "MaxEmbeddedReferences",
        "depth-cap" => "MaxEmbeddedDepth", "identifier-cap" => "MaxEmbeddedIdentifierBytes", "work-cap" => "MaxWorkPerOperation",
        "storage-cap" => "MaxAccountedStorageBytes", _ => null
    };
}
