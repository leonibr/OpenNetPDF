namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureRevocationProviderSample
{
    internal const string Status = "Implemented — verification deferred";
    internal static readonly string[] Recipes = ["ocsp-echo", "crl-returned", "unavailable", "nonce-missing", "nonce-wrong", "cache-replay",
        "stale-ocsp", "stale-crl", "fresh-no-call", "revoked-no-call", "conflict-no-call", "unknown-no-call",
        "chain-targets", "owned-response", "async-yield", "offline-only"];
    internal static readonly string[] Controls = ["calls-cap", "provider-artifacts-cap", "request-bytes-cap", "artifacts-cap",
        "ocsp-bytes-cap", "crl-bytes-cap", "aggregate-bytes-cap", "work-cap", "storage-cap", "mode-mismatch",
        "invalid-kind", "invalid-limit", "invalid-result", "wrong-kind", "provider-throw", "provider-cancel", "pre-cancel"];
    private static readonly DateTimeOffset Instant = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static PdfSignatureVerificationOptions Options(Host host, string recipe, bool asynchronous, bool requested, string? control)
    {
        bool sync = !asynchronous; if (control == "mode-mismatch") sync = !sync;
        bool configured = requested && recipe != "offline-only";
        bool crl = recipe is "crl-returned" or "stale-crl";
        return new() {
            Inspection = new() { MaxInputBytes = 65536, MaxScratchBytes = 65536, MaxRevisions = 8, MaxSignatures = 16,
                MaxFieldNodes = 64, MaxByteRangePairs = 8, MaxContentsBytes = 8192, MaxAggregateContentsBytes = 32768,
                MaxAccountedStorageBytes = 33554432, MaxWorkPerOperation = 50000000, Deadline = TimeSpan.FromSeconds(30) },
            MaxSignersPerSignature = 4, MaxCertificates = 8, MaxCertificateBytes = 8192, MaxAggregateCertificateBytes = 65536,
            MaxAsn1Depth = 32, MaxAsn1Nodes = 32768, MaxAttributesPerSigner = 32, MaxSignedAttributesBytes = 8192,
            MaxHashedBytes = 1048576, MaxAccountedStorageBytes = control == "storage-cap" ? 1 : 33554432,
            MaxWorkPerOperation = control == "work-cap" ? 1 : 50000000, Deadline = TimeSpan.FromSeconds(30),
            Trust = new() {
                TrustAnchors = [host.Source.Anchor], IntermediateCertificates = host.Source.IntermediateDer.Length == 0 ? [] : [host.Source.IntermediateDer],
                EvaluationTime = Instant, MaxTrustAnchors = 4, MaxIntermediateCertificates = 8, MaxPathDepth = 6,
                MaxCertificateBytes = 8192, MaxAggregateCertificateBytes = 65536, MaxChainBuilds = 16,
                Revocation = new() {
                    Evidence = host.Initial.ToArray(), MaxCrlAge = TimeSpan.FromDays(7), MaxOcspAge = TimeSpan.FromHours(24), ClockSkew = TimeSpan.Zero,
                    ProviderKind = !configured ? null : control == "invalid-kind" ? (PdfSignatureRevocationEvidenceKind)999
                        : crl ? PdfSignatureRevocationEvidenceKind.Crl : PdfSignatureRevocationEvidenceKind.Ocsp,
                    Provider = configured && sync ? host.Resolve : null, AsyncProvider = configured && !sync ? host.ResolveAsync : null,
                    Limits = new() {
                        MaxRevocationArtifacts = control == "artifacts-cap" ? 1 : 8, MaxRevocationTargets = 8,
                        MaxCrlBytes = control == "crl-bytes-cap" ? 1 : 8192, MaxOcspBytes = control == "ocsp-bytes-cap" ? 1 : 16384,
                        MaxAggregateRevocationBytes = control == "aggregate-bytes-cap" ? 1 : 65536,
                        MaxCrlEntries = 16, MaxOcspResponses = 16, MaxRevocationExtensions = 32, MaxRevocationPublicKeyChecks = 16,
                        MaxRevocationProviderCalls = control == "invalid-limit" ? 0 : control == "calls-cap" ? 1 : 4,
                        MaxProviderArtifacts = control == "provider-artifacts-cap" ? 1 : 4,
                        MaxRevocationRequestBytes = control == "request-bytes-cap" ? 1 : 4096 }
                }
            }
        };
    }
    private static async Task<object> Observe(Host host, string recipe, bool asynchronous, bool requested, string? control, CancellationToken token)
    {
        var input = new SignatureInventorySample.Input(host.Source.Pdf, asynchronous, true);
        var scratch = new SignatureInventorySample.ScratchFactory(false);
        var open = new PdfOpenOptions { LeaveOpen = false, MaxInputBytes = 65536, MaxScratchBytes = 65536, MaxPages = 2,
            MaxIndirectObjects = 128, MaxAccountedStorageBytes = 33554432, MaxWorkPerOperation = 50000000,
            Deadline = TimeSpan.FromSeconds(30), ScratchFactory = asynchronous ? null : scratch, AsyncScratchFactory = asynchronous ? scratch : null };
        Exception? primary = null; PdfSignatureVerificationReport? report = null;
        bool sourceClosedByVerifier = false, scratchClosedByVerifier = false;
        try
        {
            report = asynchronous
                ? await PdfSignatureVerifier.VerifyAsync(input, open, Options(host, recipe, asynchronous, requested, control), token).ConfigureAwait(false)
                : PdfSignatureVerifier.Verify(input, open, Options(host, recipe, asynchronous, requested, control), token);
            sourceClosedByVerifier = input.Closed; scratchClosedByVerifier = scratch.Last?.Closed ?? false;
        }
        catch (Exception error) { primary = error; throw; }
        finally { await SignatureInventorySample.Close(input, scratch, asynchronous, primary).ConfigureAwait(false); }
        return new { report, provider = host.Facts(),
            ownership = new { sourceClosedByVerifier, scratchClosedByVerifier, sourceClosed = input.Closed,
                input.SyncReads, input.AsyncReads, input.AsyncDisposed, scratch = scratch.Facts() } };
    }
    internal static async Task<object> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var host = new Host(recipe, null, null, token);
        var offline = await Observe(host, recipe, asynchronous, false, null, token).ConfigureAwait(false);
        var first = await Observe(host, recipe, asynchronous, true, null, token).ConfigureAwait(false);
        var second = await Observe(host, recipe, asynchronous, true, null, token).ConfigureAwait(false);
        var beforeRetirement = host.Facts(); host.Dispose();
        return new { status = Status, recipe, asynchronous, evaluationTime = Instant, offline, first, second, beforeRetirement,
            hostClosed = host.Closed, sourceKeysAndCallerBuffersRetired = host.Source.Closed,
            interpretation = "Actual provider calls/target findings and independent snapshots; no expected status is substituted. Requests are borrowed only during callback/await. The replay recipe returns prior response DER to the next fresh request, never a cached trusted status. No URL or network is involved; no nonce/certificate/response generation or verification ran during implementation." };
    }
    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token);
        string recipe = control == "crl-bytes-cap" ? "crl-returned" : "ocsp-echo";
        using var host = new Host(recipe, control, cancelled, token);
        if (control == "pre-cancel") cancelled.Cancel();
        object observation;
        try
        {
            await Observe(host, recipe, asynchronous, true, control, cancelled.Token).ConfigureAwait(false);
            throw new InvalidOperationException("The fixed provider control did not produce its selected observation.");
        }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
            && error.Operation == (asynchronous ? "VerifyAsync" : "Verify") && Limit(control) is { } limit && error.LimitName == limit)
        { observation = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        catch (ArgumentException error) when ((control is "mode-mismatch" or "invalid-kind" or "invalid-limit") && error.ParamName == "options"
            || (control is "invalid-result" or "wrong-kind") && error.ParamName == "providerResult")
        { observation = new { code = error.GetType().Name, error.ParamName }; }
        catch (TeachingProviderFailure) when (control == "provider-throw")
        { observation = new { code = "TeachingProviderFailure", explanation = "The original typed host failure propagated, without becoming Unavailable or an integrity mismatch." }; }
        catch (OperationCanceledException error) when ((control is "pre-cancel" or "provider-cancel")
            && cancelled.IsCancellationRequested && error.CancellationToken == cancelled.Token)
        { observation = new { code = "OperationCanceledException", originalToken = true }; }
        var beforeRetirement = host.Facts(); host.Dispose();
        string retryRecipe = control == "calls-cap" ? "chain-targets" : recipe;
        using var retryHost = new Host(retryRecipe, null, null, token);
        var retry = await Observe(retryHost, retryRecipe, asynchronous, true, null, token).ConfigureAwait(false);
        retryHost.Dispose();
        return new { status = Status, control, asynchronous, observation, beforeRetirement, hostClosed = host.Closed,
            sourceKeysAndCallerBuffersRetired = host.Source.Closed, retry, retryHostClosed = retryHost.Closed,
            interpretation = "Fixed setup precedes narrow original-failure/cap/options/cancellation catches. Retry uses a fresh host and original uncancelled request token. No failed callback is converted into a successful evidence conclusion." };
    }
    private static string? Limit(string control) => control switch {
        "calls-cap" => "MaxRevocationProviderCalls", "provider-artifacts-cap" => "MaxProviderArtifacts", "request-bytes-cap" => "MaxRevocationRequestBytes",
        "artifacts-cap" => "MaxRevocationArtifacts", "ocsp-bytes-cap" => "MaxOcspBytes", "crl-bytes-cap" => "MaxCrlBytes",
        "aggregate-bytes-cap" => "MaxAggregateRevocationBytes", "work-cap" => "MaxWorkPerOperation", "storage-cap" => "MaxAccountedStorageBytes", _ => null
    };
}
