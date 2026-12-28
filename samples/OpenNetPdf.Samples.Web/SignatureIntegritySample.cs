namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureIntegritySample
{
    internal const string Status = "Implemented — verification deferred";
    internal static readonly string[] Controls = ["input-cap", "contents-cap", "certificate-cap", "certificate-bytes-cap",
        "asn-depth-cap", "asn-nodes-cap", "attributes-cap", "signed-attributes-cap", "hashed-bytes-cap",
        "work-cap", "storage-cap", "pre-cancel", "invalid-limit", "missing-factory", "signers-cap"];

    internal static async Task<object> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        byte[] source = CreateSource(recipe, token);
        try
        {
            var first = await Observe(source, asynchronous, null, token).ConfigureAwait(false);
            var second = await Observe(source, asynchronous, null, token).ConfigureAwait(false);
            return new { status = Status, recipe, asynchronous, sourceBytes = source.Length, first, second,
                interpretation = "Actual independent verification reports after source/scratch closure. Teaching identities are self-signed and request-owned. Integrity, PDF coverage and later bytes are distinct; trust, revocation, trusted time and permitted changes remain NotEvaluated. No expected result is substituted for a product finding." };
        }
        finally { Array.Clear(source); }
    }

    private static PdfSignatureVerificationOptions Options(string? control) => new() {
        Inspection = new() {
            MaxInputBytes = control == "input-cap" ? 1 : SourceLimit, MaxScratchBytes = SourceLimit,
            MaxRevisions = 8, MaxSignatures = 32, MaxFieldNodes = 128, MaxByteRangePairs = 8,
            MaxContentsBytes = control == "contents-cap" ? 1 : ContentsReservation,
            MaxAggregateContentsBytes = 131072, MaxAccountedStorageBytes = 33554432,
            MaxWorkPerOperation = 50000000, Deadline = TimeSpan.FromSeconds(30) },
        MaxSignersPerSignature = control == "signers-cap" ? 1 : 4, MaxCertificates = 8,
        MaxCertificateBytes = control == "certificate-bytes-cap" ? 1 : 8192,
        MaxAggregateCertificateBytes = control == "certificate-cap" ? 1 : 65536,
        MaxAsn1Depth = control == "asn-depth-cap" ? 1 : 32,
        MaxAsn1Nodes = control == "invalid-limit" ? 0 : control == "asn-nodes-cap" ? 1 : 16384,
        MaxAttributesPerSigner = control == "attributes-cap" ? 1 : 32,
        MaxSignedAttributesBytes = control == "signed-attributes-cap" ? 1 : 8192,
        MaxHashedBytes = control == "hashed-bytes-cap" ? 1 : 1048576,
        MaxAccountedStorageBytes = control == "storage-cap" ? 1 : 33554432,
        MaxWorkPerOperation = control == "work-cap" ? 1 : 50000000, Deadline = TimeSpan.FromSeconds(30)
    };

    private static async Task<object> Observe(byte[] source, bool asynchronous, string? control, CancellationToken token)
    {
        var input = new SignatureInventorySample.Input(source, asynchronous, seekable: true);
        var scratch = new SignatureInventorySample.ScratchFactory(false);
        var sourceOptions = new PdfOpenOptions {
            LeaveOpen = false, MaxInputBytes = SourceLimit, MaxScratchBytes = SourceLimit,
            MaxIndirectObjects = 128, MaxPages = 2, MaxAccountedStorageBytes = 33554432,
            MaxWorkPerOperation = 50000000, Deadline = TimeSpan.FromSeconds(30),
            ScratchFactory = !asynchronous && control != "missing-factory" ? scratch : null,
            AsyncScratchFactory = asynchronous && control != "missing-factory" ? scratch : null
        };
        Exception? primary = null; PdfSignatureVerificationReport? report = null;
        bool sourceClosedByVerifier = false, scratchClosedByVerifier = false;
        try
        {
            report = asynchronous
                ? await PdfSignatureVerifier.VerifyAsync(input, sourceOptions, Options(control), token).ConfigureAwait(false)
                : PdfSignatureVerifier.Verify(input, sourceOptions, Options(control), token);
            sourceClosedByVerifier = input.Closed; scratchClosedByVerifier = scratch.Last?.Closed ?? false;
        }
        catch (Exception error) { primary = error; throw; }
        finally { await SignatureInventorySample.Close(input, scratch, asynchronous, primary).ConfigureAwait(false); }
        return new { report,
            findings = report!.Signatures.Select(item => new { item.SignatureIndex, integrity = item.CmsIntegrity.ToString(),
                item.DiagnosticReason, item.Trust, item.Revocation, item.TrustedTime, item.PermittedChanges,
                coverage = report.Inventory.Signatures[item.SignatureIndex].Coverage.ToString(),
                report.Inventory.Signatures[item.SignatureIndex].CurrentWholeCoverage,
                report.Inventory.Signatures[item.SignatureIndex].HasLaterBytes,
                signers = item.Signers.Select(signer => new { signer.SignerIndex, status = signer.Status.ToString(),
                    signer.DigestAlgorithm, signer.SignatureAlgorithm, signer.Certificate,
                    signer.HasSignedAttributes, signer.UnsignedAttributeCount }).ToArray() }).ToArray(),
            ownership = new { sourceClosedByVerifier, scratchClosedByVerifier, sourceClosed = input.Closed,
                input.SyncReads, input.AsyncReads, input.AsyncDisposed, scratch = scratch.Facts() } };
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        byte[] source = CreateSource(control == "signers-cap" ? "two-signers" : "signed-attributes", token);
        try
        {
            using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token);
            if (control == "pre-cancel") cancelled.Cancel();
            object observation;
            try
            {
                await Observe(source, asynchronous, control, cancelled.Token).ConfigureAwait(false);
                throw new InvalidOperationException("The fixed control did not produce its selected failure.");
            }
            catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
                && error.Operation == (asynchronous ? "VerifyAsync" : "Verify") && error.LimitName == Limit(control))
            { observation = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
            catch (ArgumentException error) when (control is "invalid-limit" or "missing-factory")
            { observation = new { code = error.GetType().Name, error.ParamName }; }
            catch (OperationCanceledException error) when (control == "pre-cancel" && error.CancellationToken == cancelled.Token)
            { observation = new { code = "OperationCanceledException", originalToken = true }; }
            var retry = await Observe(source, asynchronous, null, token).ConfigureAwait(false);
            return new { status = Status, control, asynchronous, observation, retry,
                interpretation = "The fixed consumer reports actual limits/cancellation/errors and an independent retry. No test or trust assertion is inferred." };
        }
        finally { Array.Clear(source); }
    }

    private static string? Limit(string control) => control switch {
        "input-cap" => "MaxInputBytes", "contents-cap" => "MaxContentsBytes",
        "certificate-cap" => "MaxAggregateCertificateBytes", "certificate-bytes-cap" => "MaxCertificateBytes",
        "asn-depth-cap" => "MaxAsn1Depth", "asn-nodes-cap" => "MaxAsn1Nodes",
        "attributes-cap" => "MaxAttributesPerSigner", "signed-attributes-cap" => "MaxSignedAttributesBytes",
        "hashed-bytes-cap" => "MaxHashedBytes", "work-cap" => "MaxWorkPerOperation",
        "storage-cap" => "MaxAccountedStorageBytes", "signers-cap" => "MaxSignersPerSignature", _ => null
    };
}
