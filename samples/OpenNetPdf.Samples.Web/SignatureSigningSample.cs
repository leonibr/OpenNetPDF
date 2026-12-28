using System.Runtime.ExceptionServices;

namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureSigningSample
{
    internal const string Status = "Implemented — verification deferred";
    private const int SourceLimit = 65536;
    internal static readonly string[] Recipes = ["native", "authored", "widgetless", "null-value", "hierarchy", "claims", "nonseekable", "leave-open"];
    internal static readonly string[] Controls = ["provider-key", "provider-size", "provider-throw", "provider-cancel", "reservation",
        "seed", "lock", "read-only", "already-signed", "field-missing", "source-cap", "output-cap", "scratch-cap", "certificates-cap",
        "certificate-bytes-cap", "cms-cap", "objects-cap", "references-cap", "depth-cap", "storage-cap", "work-cap",
        "invalid-limit", "missing-factory", "async-factory-required", "nonempty-scratch", "pre-cancel",
        "destination-readonly", "destination-nonempty", "destination-prefix", "destination-dispose"];
    internal sealed record Result(byte[] Pdf, object Description);
    internal sealed record Signed(byte[] Bytes, PdfSignatureSigningReport Report, object Ownership);
    internal sealed class Attempt
    {
        internal object? Ownership;
        internal int ProviderCalls;
    }

    private static PdfOpenOptions OpenOptions(SignatureInventorySample.ScratchFactory scratch, bool asynchronous, bool leaveOpen = false) => new() {
        LeaveOpen = leaveOpen, MaxInputBytes = SourceLimit, MaxScratchBytes = SourceLimit, MaxIndirectObjects = 128, MaxPages = 2,
        MaxFormFields = 32, MaxFormWidgets = 32, MaxAccountedStorageBytes = 33554432, MaxWorkPerOperation = 50000000,
        Deadline = TimeSpan.FromSeconds(30), ScratchFactory = asynchronous ? null : scratch, AsyncScratchFactory = asynchronous ? scratch : null
    };
    private static PdfSignatureSigningOptions Options(string recipe, string? control, TeachingProvider provider,
        SignatureInventorySample.ScratchFactory scratch, bool asynchronous, string? fieldName, bool preserveApprovals,
        PdfSignatureTimestampOptions? timestamp) => new() {
        Timestamp = timestamp,
        FieldName = fieldName ?? (control == "field-missing" ? "Absent" : recipe == "hierarchy" ? "Review.Approval" : control == "already-signed" ? "Teaching field" : "Approval"),
        ExistingSignatures = control == "invalid-policy" ? (PdfExistingSignatureSigningPolicy)int.MaxValue
            : preserveApprovals ? PdfExistingSignatureSigningPolicy.PreserveApprovalSignatures : PdfExistingSignatureSigningPolicy.RequireNone,
        SigningCertificate = provider.Certificate,
        AdditionalCertificates = control == "certificates-cap" ? [provider.Certificate.AsMemory()] : [],
        ContentsReservationBytes = control == "reservation" ? 1 : 8192,
        SigningTime = recipe == "claims" ? new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero) : null,
        Reason = recipe == "claims" ? "Fixed teaching approval" : null, Location = recipe == "claims" ? "Local example" : null,
        LeaveOpen = recipe == "leave-open", Deadline = TimeSpan.FromSeconds(30),
        ScratchFactory = control == "missing-factory" ? null : !asynchronous || control == "async-factory-required" ? scratch : null,
        AsyncScratchFactory = control is "missing-factory" or "async-factory-required" || !asynchronous ? null : scratch,
        Limits = new() {
            MaxSigningSourceBytes = control == "source-cap" ? 1 : SourceLimit,
            MaxSigningOutputBytes = control == "output-cap" ? 1 : SourceLimit,
            MaxSigningScratchBytes = control == "scratch-cap" ? 1 : SourceLimit,
            MaxSigningCertificates = control == "certificates-cap" ? 1 : 4,
            MaxSigningCertificateBytes = control == "certificate-bytes-cap" ? 1 : 16384,
            MaxSigningCmsBytes = control == "cms-cap" ? 1 : 16384,
            MaxSigningRevisionObjects = control == "objects-cap" ? 1 : 64,
            MaxSigningReferences = control == "references-cap" ? 1 : 4096,
            MaxSigningDepth = control == "depth-cap" ? 1 : 32,
            MaxSigningAccountedStorageBytes = control == "storage-cap" ? 1 : 33554432,
            MaxSigningWork = control == "invalid-limit" ? 0 : control == "work-cap" ? 1 : 100000000,
            MaxSigningPriorSignatures = control == "prior-cap" ? 1 : 16 }
    };

    internal static async Task<Signed> Sign(byte[] source, string recipe, bool asynchronous, TeachingProvider provider,
        string? control, Attempt attempt, CancellationToken token, CancellationTokenSource? providerCancellation = null,
        string? fieldName = null, bool preserveApprovals = false, PdfSignatureTimestampOptions? timestamp = null)
    {
        var input = new SignatureInventorySample.Input(source, asynchronous, recipe != "nonseekable");
        var sourceScratch = new SignatureInventorySample.ScratchFactory(false);
        var signingScratch = new SignatureInventorySample.ScratchFactory(control == "nonempty-scratch");
        var destination = new Destination(asynchronous, recipe != "nonseekable", control);
        var options = Options(recipe, control, provider, signingScratch, asynchronous, fieldName, preserveApprovals, timestamp);
        Exception? primary = null; byte[]? bytes = null; PdfSignatureSigningReport? report = null;
        bool sourceClosedBySigner = false, destinationClosedBySigner = false;
        int initialCalls = provider.Calls;
        void CancelProvider(CancellationToken supplied)
        {
            if (control == "provider-cancel")
            {
                provider.Calls++; if (asynchronous) provider.AsyncCalls++;
                providerCancellation!.Cancel(); supplied.ThrowIfCancellationRequested();
            }
        }
        try
        {
            if (asynchronous)
                report = await PdfSignatureSigner.SignAsync(input, destination, options,
                    (hash, supplied) => { CancelProvider(supplied); return provider.SignAsync(hash, supplied, control); },
                    OpenOptions(sourceScratch, true, recipe == "leave-open"), token).ConfigureAwait(false);
            else
                report = PdfSignatureSigner.Sign(input, destination, options,
                    (hash, supplied) => { CancelProvider(supplied); return provider.Sign(hash, supplied, control); },
                    OpenOptions(sourceScratch, false, recipe == "leave-open"), token);
            bytes = destination.Snapshot();
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            sourceClosedBySigner = input.Closed; destinationClosedBySigner = destination.Closed;
            Exception? failure = primary;
            try { await SignatureInventorySample.Close(input, sourceScratch, asynchronous, failure).ConfigureAwait(false); }
            catch (Exception error) { failure ??= error; }
            try { await signingScratch.Close().ConfigureAwait(false); }
            catch (Exception error) { if (failure is null) failure = error; else failure.Data["PdfLibrary.SampleCleanupFailed"] = true; }
            try { if (asynchronous) await destination.DisposeAsync().ConfigureAwait(false); else destination.Dispose(); }
            catch (Exception error) { if (failure is null) failure = error; else failure.Data["PdfLibrary.SampleCleanupFailed"] = true; }
            attempt.ProviderCalls = provider.Calls - initialCalls;
            attempt.Ownership = new { sourceClosedBySigner, destinationClosedBySigner, sourceClosed = input.Closed,
                input.SyncReads, input.AsyncReads, input.AsyncDisposed, destination = destination.Facts(),
                sourceScratch = sourceScratch.Facts(), signingScratch = signingScratch.Facts(), providerCalls = attempt.ProviderCalls };
            destination.Wipe();
            if (primary is null && failure is not null) { if (bytes is not null) Array.Clear(bytes); ExceptionDispatchInfo.Capture(failure).Throw(); }
        }
        return new(bytes!, report!, attempt.Ownership!);
    }

    internal static async Task<object> Verify(byte[] bytes, bool asynchronous, CancellationToken token, bool multipleSignatures = false,
        PdfSignatureTimestampVerificationOptions? timestamps = null)
    {
        var input = new SignatureInventorySample.Input(bytes, asynchronous, true);
        var scratch = new SignatureInventorySample.ScratchFactory(false);
        Exception? primary = null; PdfSignatureVerificationReport? result = null;
        try
        {
            var options = new PdfSignatureVerificationOptions {
                TimestampVerification = timestamps,
                Inspection = new() { MaxInputBytes = SourceLimit, MaxScratchBytes = SourceLimit, MaxRevisions = 8,
                    MaxSignatures = multipleSignatures ? 64 : 16, MaxFieldNodes = 64, MaxByteRangePairs = 8, MaxContentsBytes = 16384,
                    MaxAggregateContentsBytes = multipleSignatures ? 262144 : 32768, MaxAccountedStorageBytes = 33554432, MaxWorkPerOperation = 50000000,
                    Deadline = TimeSpan.FromSeconds(30) },
                MaxCertificates = multipleSignatures ? 32 : 4, MaxCertificateBytes = 16384, MaxAggregateCertificateBytes = 32768,
                MaxAsn1Depth = 32, MaxAsn1Nodes = 16384, MaxSignedAttributesBytes = 8192,
                MaxHashedBytes = multipleSignatures ? 2097152 : 262144, MaxAccountedStorageBytes = 33554432, MaxWorkPerOperation = 50000000,
                Deadline = TimeSpan.FromSeconds(30) };
            result = asynchronous ? await PdfSignatureVerifier.VerifyAsync(input, OpenOptions(scratch, true), options, token).ConfigureAwait(false)
                : PdfSignatureVerifier.Verify(input, OpenOptions(scratch, false), options, token);
        }
        catch (Exception error) { primary = error; throw; }
        finally { await SignatureInventorySample.Close(input, scratch, asynchronous, primary).ConfigureAwait(false); }
        return new { result, sourceClosed = input.Closed, scratch = scratch.Facts() };
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        byte[] source = await Source(recipe, asynchronous, token).ConfigureAwait(false);
        Signed? first = null, second = null; bool returned = false;
        TeachingProvider? provider = null;
        try
        {
            provider = new TeachingProvider();
            first = await Sign(source, recipe, asynchronous, provider, null, new(), token).ConfigureAwait(false);
            second = await Sign(source, recipe, asynchronous, provider, null, new(), token).ConfigureAwait(false);
            var firstVerification = await Verify(first.Bytes, asynchronous, token).ConfigureAwait(false);
            var secondVerification = await Verify(second.Bytes, asynchronous, token).ConfigureAwait(false);
            provider.Dispose();
            var description = new { status = Status, recipe, asynchronous, sourceBytes = source.Length,
                first = new { bytes = first.Bytes.Length, first.Report, first.Ownership, verification = firstVerification },
                second = new { bytes = second.Bytes.Length, second.Report, second.Ownership, verification = secondVerification },
                provider = new { provider.Calls, provider.AsyncCalls, provider.Disposed },
                interpretation = "Two independent first-approval appends to the same unsigned bytes, followed by public I58 verification after each signing transport closes. The native widget AP is pre-existing and not regenerated; the authored case is widgetless. Self-signed request-owned teaching identities establish no trust, revocation, trusted time or permitted modifications. No check was executed during implementation." };
            returned = true; return new(first.Bytes, description);
        }
        finally
        {
            try { provider?.Dispose(); }
            finally { Array.Clear(source); if (second is not null) Array.Clear(second.Bytes); if (!returned && first is not null) Array.Clear(first.Bytes); }
        }
    }
}
