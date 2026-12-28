namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureOcspSample
{
    internal const string Status = "Implemented — verification deferred";
    internal static readonly string[] Controls = ["ocsp-bytes-cap", "responses-cap", "artifacts-cap", "targets-cap", "aggregate-bytes-cap",
        "extensions-cap", "public-key-checks-cap", "certificates-cap", "certificate-bytes-cap", "certificate-total-cap",
        "asn-depth-cap", "asn-nodes-cap", "work-cap", "storage-cap", "invalid-age", "invalid-skew", "invalid-limit", "pre-cancel"];

    private static PdfSignatureVerificationOptions Options(TeachingSource source, bool requested, string? control) => new() {
        Inspection = new() { MaxInputBytes = 65536, MaxScratchBytes = 65536, MaxRevisions = 8, MaxSignatures = 16,
            MaxFieldNodes = 64, MaxByteRangePairs = 8, MaxContentsBytes = 8192, MaxAggregateContentsBytes = 32768,
            MaxAccountedStorageBytes = 33554432, MaxWorkPerOperation = 50000000, Deadline = TimeSpan.FromSeconds(30) },
        MaxSignersPerSignature = 4, MaxCertificates = control == "certificates-cap" ? 1 : 8,
        MaxCertificateBytes = control == "certificate-bytes-cap" ? 1 : 8192,
        MaxAggregateCertificateBytes = control == "certificate-total-cap" ? 1 : 65536,
        MaxAsn1Depth = control == "asn-depth-cap" ? 1 : 32, MaxAsn1Nodes = control == "asn-nodes-cap" ? 1 : 32768,
        MaxAttributesPerSigner = 32, MaxSignedAttributesBytes = 8192, MaxHashedBytes = 1048576,
        MaxAccountedStorageBytes = control == "storage-cap" ? 1 : 33554432,
        MaxWorkPerOperation = control == "work-cap" ? 1 : 50000000, Deadline = TimeSpan.FromSeconds(30),
        Trust = new() {
            TrustAnchors = source.Anchors.Select(value => (ReadOnlyMemory<byte>)value).ToArray(),
            IntermediateCertificates = source.Intermediates.Select(value => (ReadOnlyMemory<byte>)value).ToArray(),
            EvaluationTime = Instant, MaxTrustAnchors = 4, MaxIntermediateCertificates = 8, MaxPathDepth = 6,
            MaxCertificateBytes = 8192, MaxAggregateCertificateBytes = 65536, MaxChainBuilds = 16,
            Revocation = !requested ? null : new() {
                Evidence = source.Evidence.Select(value => new PdfSignatureRevocationEvidence(value.Kind, value.Bytes)).ToArray(),
                MaxCrlAge = TimeSpan.FromDays(7), MaxOcspAge = control == "invalid-age" ? TimeSpan.Zero : TimeSpan.FromHours(24),
                ClockSkew = control == "invalid-skew" ? TimeSpan.FromMinutes(6) : TimeSpan.Zero,
                Limits = new() { MaxRevocationArtifacts = control == "invalid-limit" ? 0 : control == "artifacts-cap" ? 1 : 8,
                    MaxRevocationTargets = control == "targets-cap" ? 1 : 8,
                    MaxCrlBytes = 8192, MaxOcspBytes = control == "ocsp-bytes-cap" ? 1 : 16384,
                    MaxAggregateRevocationBytes = control == "aggregate-bytes-cap" ? 1 : 65536,
                    MaxCrlEntries = 16, MaxOcspResponses = control == "responses-cap" ? 1 : 16,
                    MaxRevocationExtensions = control == "extensions-cap" ? 1 : 32,
                    MaxRevocationPublicKeyChecks = control == "public-key-checks-cap" ? 1 : 16 }
            }
        }
    };
    private static async Task<object> Observe(TeachingSource source, bool asynchronous, bool requested, string? control, CancellationToken token)
    {
        var input = new SignatureInventorySample.Input(source.Pdf, asynchronous, true);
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
                ? await PdfSignatureVerifier.VerifyAsync(input, open, Options(source, requested, control), token).ConfigureAwait(false)
                : PdfSignatureVerifier.Verify(input, open, Options(source, requested, control), token);
            sourceClosedByVerifier = input.Closed; scratchClosedByVerifier = scratch.Last?.Closed ?? false;
        }
        catch (Exception error) { primary = error; throw; }
        finally { await SignatureInventorySample.Close(input, scratch, asynchronous, primary).ConfigureAwait(false); }
        return new { report,
            findings = report!.Signatures.Select(item => new { item.SignatureIndex, integrity = item.CmsIntegrity.ToString(),
                coverage = report.Inventory.Signatures[item.SignatureIndex].Coverage.ToString(),
                signers = item.Signers.Select(signer => new { signer.SignerIndex, integrity = signer.Status.ToString(),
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
        int sourceBytes = source.Pdf.Length, artifacts = source.Evidence.Length, intermediates = source.Intermediates.Length;
        var withoutRevocation = await Observe(source, asynchronous, false, null, token).ConfigureAwait(false);
        bool requested = recipe != "default-not-evaluated";
        var first = await Observe(source, asynchronous, requested, null, token).ConfigureAwait(false);
        var second = await Observe(source, asynchronous, requested, null, token).ConfigureAwait(false);
        source.Dispose();
        return new { status = Status, recipe, asynchronous, sourceBytes, artifacts, intermediates, evaluationTime = Instant,
            requested, callerBuffersRetired = source.Closed, withoutRevocation, first, second,
            interpretation = "Actual detached offline evidence findings, not inferred recipe outcomes. Per-artifact responder authorization/revocation is distinct from overall target status: a supplied complete issuer CRL can independently establish a leaf assertion even when a delegated response is unusable. Protocol SHA1 identifiers are distinct from signature digests; the SHA1 signature recipe is explicitly unsupported. No nonce challenge, provider transport, trusted time or permitted-change acceptance is claimed. No check ran during implementation." };
    }
    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        string recipe = control switch { "responses-cap" => "two-responses", "extensions-cap" => "delegated-crl",
            "certificates-cap" => "delegated-nocheck",
            "targets-cap" or "artifacts-cap" or "public-key-checks-cap" => "chain-complete", _ => "issuer-name" };
        using var source = Create(recipe, token);
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token);
        if (control == "pre-cancel") cancelled.Cancel();
        object observation;
        try
        {
            await Observe(source, asynchronous, true, control, cancelled.Token).ConfigureAwait(false);
            throw new InvalidOperationException("The fixed OCSP control did not produce its selected observation.");
        }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
            && error.Operation == (asynchronous ? "VerifyAsync" : "Verify") && Limit(control) is { } limit && error.LimitName == limit)
        { observation = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        catch (ArgumentException error) when ((control is "invalid-age" or "invalid-skew" or "invalid-limit") && error.ParamName == "options")
        { observation = new { code = error.GetType().Name, error.ParamName }; }
        catch (OperationCanceledException error) when (control == "pre-cancel" && error.CancellationToken == cancelled.Token)
        { observation = new { code = "OperationCanceledException", originalToken = true }; }
        var retry = await Observe(source, asynchronous, true, null, token).ConfigureAwait(false);
        source.Dispose();
        return new { status = Status, control, asynchronous, observation, retry, callerBuffersRetired = source.Closed,
            interpretation = "Fixed construction precedes narrow catches and an independent retry. Artifact findings are not swallowed as exceptions; resource, cancellation and I/O failures cannot become a complete successful report." };
    }
    private static string? Limit(string control) => control switch {
        "ocsp-bytes-cap" => "MaxOcspBytes", "responses-cap" => "MaxOcspResponses", "artifacts-cap" => "MaxRevocationArtifacts",
        "targets-cap" => "MaxRevocationTargets", "aggregate-bytes-cap" => "MaxAggregateRevocationBytes",
        "extensions-cap" => "MaxRevocationExtensions", "public-key-checks-cap" => "MaxRevocationPublicKeyChecks",
        "certificates-cap" => "MaxCertificates", "certificate-bytes-cap" => "MaxCertificateBytes", "certificate-total-cap" => "MaxAggregateCertificateBytes",
        "asn-depth-cap" => "MaxAsn1Depth", "asn-nodes-cap" => "MaxAsn1Nodes", "work-cap" => "MaxWorkPerOperation", "storage-cap" => "MaxAccountedStorageBytes", _ => null
    };
}
