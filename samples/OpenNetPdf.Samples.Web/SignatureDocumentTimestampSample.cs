namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureDocumentTimestampSample
{
    internal const string Status = "Implemented — verification deferred";
    internal static readonly string[] Controls = ["timestamps-cap", "chronology-cap", "claim-time-cap", "input-cap",
        "scratch-cap", "contents-cap", "work-cap", "storage-cap", "invalid-limit", "invalid-accuracy",
        "reversed-window", "missing-time", "pre-cancel"];

    private static PdfSignatureVerificationOptions Options(TeachingSource source, string recipe, bool requested, string? control) => new() {
        Inspection = new() { MaxInputBytes = control == "input-cap" ? 1 : 65536,
            MaxScratchBytes = control == "scratch-cap" ? 1 : 65536, MaxRevisions = 8, MaxSignatures = 16,
            MaxFieldNodes = 32, MaxByteRangePairs = 8, MaxContentsBytes = control == "contents-cap" ? 1 : 8192,
            MaxAggregateContentsBytes = 65536, MaxAccountedStorageBytes = 33554432, MaxWorkPerOperation = 50000000,
            Deadline = TimeSpan.FromSeconds(30) },
        MaxSignersPerSignature = 4, MaxCertificates = 32, MaxCertificateBytes = 8192, MaxAggregateCertificateBytes = 131072,
        MaxAsn1Depth = 32, MaxAsn1Nodes = 65536, MaxAttributesPerSigner = 32, MaxSignedAttributesBytes = 8192,
        MaxHashedBytes = 1048576, MaxAccountedStorageBytes = control == "storage-cap" ? 1 : 33554432,
        MaxWorkPerOperation = control == "work-cap" ? 1 : 50000000, Deadline = TimeSpan.FromSeconds(30),
        EmbeddedEvidence = new() { IncludeHistoricalStores = recipe != "current-only", Limits = new() {
            MaxEmbeddedStores = 8, MaxEmbeddedVriEntries = 8, MaxEmbeddedArtifacts = 16, MaxEmbeddedCertificateBytes = 8192,
            MaxEmbeddedCrlBytes = 8192, MaxEmbeddedOcspBytes = 16384, MaxEmbeddedTimestampBytes = 8192,
            MaxEmbeddedDecodedBytes = 65536, MaxEmbeddedReferences = 128, MaxEmbeddedDepth = 16, MaxEmbeddedIdentifierBytes = 65536 } },
        DocumentTimestamps = !requested ? null : new() {
            Trust = recipe == "unknown-trust" ? null : new() {
                TrustAnchors = [source.Anchor], IntermediateCertificates = [],
                EvaluationTime = control == "missing-time" ? null : recipe == "expired-caller" ? Instant.AddDays(3) : Instant.AddHours(2),
                MaxTrustAnchors = 4, MaxIntermediateCertificates = 16, MaxPathDepth = 6, MaxCertificateBytes = 8192,
                MaxAggregateCertificateBytes = 131072, MaxChainBuilds = 32,
                Revocation = new() { Evidence = recipe == "status-missing" ? [] : recipe == "conflicting-status"
                    ? [new(PdfSignatureRevocationEvidenceKind.Crl, source.Crl), new(PdfSignatureRevocationEvidenceKind.Crl, source.ConflictingCrl)]
                    : [new(PdfSignatureRevocationEvidenceKind.Crl, source.Crl)], MaxCrlAge = TimeSpan.FromDays(7),
                    Limits = new() { MaxRevocationArtifacts = 16, MaxRevocationTargets = 16, MaxCrlBytes = 8192,
                        MaxAggregateRevocationBytes = 65536, MaxCrlEntries = 16, MaxRevocationExtensions = 64, MaxRevocationPublicKeyChecks = 32 } }
            },
            TrustTimeMode = recipe == "caller-time" ? PdfDocumentTimestampTrustTimeMode.CallerEvaluationTime
                : PdfDocumentTimestampTrustTimeMode.ClaimedGenerationTime,
            AcceptedPolicyOids = recipe == "policy-not-accepted" ? [] : [Policy],
            EarliestGenerationTime = recipe == "window-outside" ? Instant.AddDays(1) : Instant.AddSeconds(-10),
            LatestGenerationTime = control == "reversed-window" ? Instant.AddDays(-1) : recipe == "window-outside" ? Instant.AddDays(2) : Instant.AddHours(2),
            MaxAccuracy = control == "invalid-accuracy" ? TimeSpan.Zero : TimeSpan.FromSeconds(5),
            MaxDocumentTimestamps = control == "invalid-limit" ? 0 : control == "timestamps-cap" ? 1 : 8,
            MaxChronologyReferences = control == "chronology-cap" ? 1 : 128,
            MaxClaimTimeBytes = control == "claim-time-cap" ? 1 : 64
        }
    };

    private static async Task<object> Observe(TeachingSource source, string recipe, bool asynchronous, bool requested, string? control, CancellationToken token)
    {
        var input = new SignatureInventorySample.Input(source.Pdf, asynchronous, recipe != "nonseekable");
        var scratch = new SignatureInventorySample.ScratchFactory(false);
        var open = new PdfOpenOptions { LeaveOpen = false, MaxInputBytes = 65536, MaxScratchBytes = 65536,
            MaxIndirectObjects = 128, MaxPages = 2, MaxAccountedStorageBytes = 33554432,
            MaxWorkPerOperation = 50000000, Deadline = TimeSpan.FromSeconds(30),
            ScratchFactory = asynchronous ? null : scratch, AsyncScratchFactory = asynchronous ? scratch : null };
        PdfSignatureVerificationReport? report = null; Exception? primary = null;
        bool sourceClosedByVerifier = false, scratchClosedByVerifier = false;
        try
        {
            report = asynchronous
                ? await PdfSignatureVerifier.VerifyAsync(input, open, Options(source, recipe, requested, control), token).ConfigureAwait(false)
                : PdfSignatureVerifier.Verify(input, open, Options(source, recipe, requested, control), token);
            sourceClosedByVerifier = input.Closed; scratchClosedByVerifier = scratch.Last?.Closed ?? false;
        }
        catch (Exception error) { primary = error; throw; }
        finally { await SignatureInventorySample.Close(input, scratch, asynchronous, primary).ConfigureAwait(false); }
        return new { report, documentTimestampsRequested = requested, ownership = new { sourceClosedByVerifier, scratchClosedByVerifier,
            sourceClosed = input.Closed, input.Seekable, input.SyncReads, input.AsyncReads, input.AsyncDisposed, scratch = scratch.Facts() } };
    }

    internal static async Task<object> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var source = Create(recipe, token);
        var disabled = await Observe(source, recipe, asynchronous, false, null, token).ConfigureAwait(false);
        var first = await Observe(source, recipe, asynchronous, recipe != "default-null", null, token).ConfigureAwait(false);
        var second = await Observe(source, recipe, asynchronous, recipe != "default-null", null, token).ConfigureAwait(false);
        source.Dispose();
        return new { status = Status, recipe, asynchronous, source.Construction, disabled, first, second,
            callerBuffersRetired = source.Closed,
            interpretation = "Actual document ByteRange imprint and token/TSA policy observations are separate from approval integrity. A teaching source label is not an expected finding. Explicit historical-time/anchor/status/policy/accuracy/window inputs are conditional trust policy, not an external-clock proof. Later DSS bytes remain unsealed; no nonce request context, PAdES, LTV, renewal or modification acceptance is inferred. No generators/crypto/verification/checks ran during implementation." };
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        string recipe = control == "timestamps-cap" ? "two-timestamps" : "same-revision-dss";
        using var source = Create(recipe, token);
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token); if (control == "pre-cancel") cancelled.Cancel();
        object observation;
        try
        {
            await Observe(source, recipe, asynchronous, true, control, cancelled.Token).ConfigureAwait(false);
            throw new InvalidOperationException("The fixed document timestamp control unexpectedly completed.");
        }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
            && error.Operation == (asynchronous ? "VerifyAsync" : "Verify") && Limit(control) is { } limit && error.LimitName == limit)
        { observation = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        catch (ArgumentException error) when ((control is "invalid-limit" or "invalid-accuracy" or "reversed-window" or "missing-time") && error.ParamName == "options")
        { observation = new { code = error.GetType().Name, error.ParamName }; }
        catch (OperationCanceledException error) when (control == "pre-cancel" && error.CancellationToken == cancelled.Token)
        { observation = new { code = "OperationCanceledException", originalToken = true }; }
        var retry = await Observe(source, recipe, asynchronous, true, null, token).ConfigureAwait(false);
        source.Dispose(); return new { status = Status, control, asynchronous, observation, retry, callerBuffersRetired = source.Closed };
    }
    private static string? Limit(string control) => control switch {
        "timestamps-cap" => "MaxDocumentTimestamps", "chronology-cap" => "MaxChronologyReferences", "claim-time-cap" => "MaxClaimTimeBytes",
        "input-cap" => "MaxInputBytes", "scratch-cap" => "MaxScratchBytes", "contents-cap" => "MaxContentsBytes",
        "work-cap" => "MaxWorkPerOperation", "storage-cap" => "MaxAccountedStorageBytes", _ => null
    };
}
