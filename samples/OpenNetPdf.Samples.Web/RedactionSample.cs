using System.Runtime.ExceptionServices;

namespace OpenNetPdf.Samples.Web;

internal static partial class RedactionSample
{
    internal const string Status = "Implemented — verification deferred";
    internal static readonly string[] Recipes = ["fill", "stroke", "curve", "nonuniform", "reflection", "shear", "boundary",
        "rotation", "nonzero-origin", "outside-crop", "shared-program", "independent-programs", "no-match", "leave-open", "nonseekable",
        "mixed-ctm", "save-restore-path", "curve-v", "curve-y", "compound", "miter-dash", "close-stroke", "negative-origin"];
    internal static readonly string[] Controls = ["clip", "hairline", "singular", "tagged", "form-root", "appearance-root",
        "tiling-root", "image-root", "hidden-root", "metadata-root", "refuse-shared", "output-cap",
        "scratch-cap", "work-cap", "paint-cap", "decoded-cap", "rewritten-cap", "segments-cap", "missing-factory",
        "nonempty-scratch", "invalid-region", "pre-cancel", "destination-prefix", "destination-dispose"];
    internal sealed record Attempt(byte[] Bytes, PdfRedactionReport Report, object Ownership);
    internal sealed class Observation { internal object? Ownership; }

    internal static PdfOpenOptions OpenOptions(SignatureInventorySample.ScratchFactory scratch, bool asynchronous) => new() {
        MaxInputBytes = 65536, MaxScratchBytes = 65536, MaxPages = 2, MaxIndirectObjects = 256,
        MaxTokenBytes = 8192, MaxCollectionEntries = 2048, MaxDirectNesting = 32, MaxReferenceTraversalDepth = 32,
        MaxContentOperatorsPerPage = 4096, MaxContentBytesPerStream = 65536, MaxLifetimeContentBytes = 262144,
        MaxAccountedStorageBytes = 33554432, MaxWorkPerOperation = 100000000, MaxLifetimeWork = 300000000,
        Deadline = TimeSpan.FromSeconds(30), LeaveOpen = false,
        ScratchFactory = asynchronous ? null : scratch, AsyncScratchFactory = asynchronous ? scratch : null
    };
    private static PdfRedactionOptions Options(string recipe, string? control, bool asynchronous,
        SignatureInventorySample.ScratchFactory scratch) => new() {
        Regions = [new(0, control == "invalid-region" ? new(10, 10, 10, 80)
            : recipe == "no-match" ? new(100, 100, 110, 110)
            : recipe == "negative-origin" ? new(-100, -80, -20, 0) : new(10, 10, 80, 80))],
        SharedContentPolicy = control == "refuse-shared" ? PdfRedactionSharedContentPolicy.RefuseShared
            : PdfRedactionSharedContentPolicy.RemoveAllAffectedUses,
        LeaveOpen = recipe == "leave-open", Deadline = TimeSpan.FromSeconds(30),
        ScratchFactory = control == "missing-factory" || asynchronous ? null : scratch,
        AsyncScratchFactory = control == "missing-factory" || !asynchronous ? null : scratch,
        Limits = new() { MaxRequests = 4, MaxPages = 2, MaxProgramObjects = 64, MaxProgramInvocations = 128,
            MaxGraphEdges = 4096, MaxDepth = 16, MaxPaintUnits = control == "paint-cap" ? 1 : 256,
            MaxPathSegments = control == "segments-cap" ? 1 : 4096,
            MaxDecodedBytes = control == "decoded-cap" ? 1 : 262144,
            MaxRewrittenBytes = control == "rewritten-cap" ? 1 : 262144,
            MaxOutputBytes = control == "output-cap" ? 1 : 65536,
            MaxScratchBytes = control == "scratch-cap" ? 1 : 65536,
            MaxAccountedStorageBytes = 33554432, MaxWork = control == "work-cap" ? 1 : 100000000, MaxDiagnostics = 256 }
    };

    internal static async Task<Attempt> Remove(PdfDocument source, string recipe, string? control,
        bool asynchronous, Observation observation, CancellationToken token,
        Func<SignatureInventorySample.ScratchFactory, PdfRedactionOptions>? configure = null)
    {
        var scratch = new SignatureInventorySample.ScratchFactory(control == "nonempty-scratch");
        var output = new SignatureSigningSample.Destination(asynchronous, recipe != "nonseekable", control);
        Exception? primary = null; byte[]? bytes = null; PdfRedactionReport? report = null;
        bool outputClosedByRedactor = false;
        try
        {
            var options = configure is null ? Options(recipe, control, asynchronous, scratch) : configure(scratch);
            report = asynchronous ? await PdfRedactor.RedactAsync(source, output, options, token).ConfigureAwait(false)
                : PdfRedactor.Redact(source, output, options, token);
            bytes = output.Snapshot();
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            outputClosedByRedactor = output.Closed;
            Exception? failure = primary;
            try { await scratch.Close().ConfigureAwait(false); }
            catch (Exception error) { failure ??= error; }
            try { if (asynchronous) await output.DisposeAsync().ConfigureAwait(false); else output.Dispose(); }
            catch (Exception error) {
                if (failure is null) failure = error; else failure.Data["PdfLibrary.SampleCleanupFailed"] = true;
            }
            observation.Ownership = new { outputClosedByRedactor, output = output.Facts(), scratch = scratch.Facts() };
            output.Wipe();
            if (primary is null && failure is not null) {
                if (bytes is not null) Array.Clear(bytes); ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }
        return new(bytes!, report!, observation.Ownership!);
    }

    private static async Task<object> Paths(PdfDocument source, bool asynchronous, CancellationToken token)
    {
        var pages = new List<object>();
        for (int page = 0; page < source.PageCount; page++)
        {
            var options = new PdfAssetExtractionOptions { Kinds = PdfAssetKinds.Path, MaxAssets = 64, MaxOccurrences = 256,
                MaxPathSegments = 4096, MaxEncodedBytes = 262144, MaxDecodedBytes = 262144,
                MaxAccountedStorageBytes = 33554432, MaxWork = 20000000, Deadline = TimeSpan.FromSeconds(30) };
            var assets = asynchronous ? await source.GetPageAssetsAsync(page, options, token).ConfigureAwait(false)
                : source.GetPageAssets(page, options, token);
            pages.Add(new { page, geometry = source.GetPageInfo(page, token), assets });
        }
        return pages.ToArray();
    }
    private static async Task<object> Reopen(byte[] bytes, bool asynchronous, CancellationToken token)
    {
        var input = new SignatureInventorySample.Input(bytes, asynchronous, true);
        var scratch = new SignatureInventorySample.ScratchFactory(false); PdfDocument? document = null; Exception? primary = null;
        try
        {
            document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(scratch, true), token).ConfigureAwait(false)
                : PdfDocument.Open(input, OpenOptions(scratch, false), token);
            return await Paths(document, asynchronous, token).ConfigureAwait(false);
        }
        catch (Exception error) { primary = error; throw; }
        finally { await Close(document, input, scratch, asynchronous, primary).ConfigureAwait(false); }
    }
    internal static async Task Close(PdfDocument? document, SignatureInventorySample.Input input,
        SignatureInventorySample.ScratchFactory scratch, bool asynchronous, Exception? primary)
    {
        Exception? failure = primary;
        try { if (document is not null) await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        catch (Exception error) { if (failure is null) failure = error; else failure.Data["PdfLibrary.SampleCleanupFailed"] = true; }
        try { await SignatureInventorySample.Close(input, scratch, asynchronous, failure).ConfigureAwait(false); }
        catch (Exception error) { failure ??= error; }
        if (primary is null && failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    internal static async Task<SignatureMultipleSample.Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        byte[] bytes = Source(recipe);
        var input = new SignatureInventorySample.Input(bytes, asynchronous, true);
        var scratch = new SignatureInventorySample.ScratchFactory(false); PdfDocument? source = null;
        Attempt? first = null, second = null; Exception? primary = null; bool returned = false;
        try
        {
            source = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(scratch, true), token).ConfigureAwait(false)
                : PdfDocument.Open(input, OpenOptions(scratch, false), token);
            var before = await Paths(source, asynchronous, token).ConfigureAwait(false);
            first = await Remove(source, recipe, null, asynchronous, new(), token).ConfigureAwait(false);
            second = await Remove(source, recipe, null, asynchronous, new(), token).ConfigureAwait(false);
            var unchanged = await Paths(source, asynchronous, token).ConfigureAwait(false);
            var firstInventory = await Reopen(first.Bytes, asynchronous, token).ConfigureAwait(false);
            var secondInventory = await Reopen(second.Bytes, asynchronous, token).ConfigureAwait(false);
            await Close(source, input, scratch, asynchronous, null).ConfigureAwait(false); source = null;
            var result = new SignatureMultipleSample.Result(first.Bytes, new { status = Status, recipe, asynchronous, before,
                first = new { first.Report, first.Ownership, bytes = first.Bytes.Length, inventory = firstInventory },
                second = new { second.Report, second.Ownership, bytes = second.Bytes.Length, inventory = secondInventory },
                unchangedSource = unchanged, sourceClosed = input.Closed, input.SyncReads, input.AsyncReads, input.AsyncDisposed,
                sourceScratch = scratch.Facts(),
                interpretation = "Two independent actual full redactions reuse one caller-owned immutable source. It stays live through both operations and closes before detached results/download. Public reopened path inventories are observations, not independent audit or security acceptance. Regions use unrotated page-default coordinates; all uses of selected shared root programs are removed, while independently identical programs remain independent. No text/image/document-wide secret or external storage erasure claim." });
            returned = true; return result;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { await Close(source, input, scratch, asynchronous, primary).ConfigureAwait(false); }
            finally { Array.Clear(bytes); if (second is not null) Array.Clear(second.Bytes); if (!returned && first is not null) Array.Clear(first.Bytes); }
        }
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        byte[] bytes = Source(control == "refuse-shared" ? "shared-program" : control);
        var input = new SignatureInventorySample.Input(bytes, asynchronous, true);
        var scratch = new SignatureInventorySample.ScratchFactory(false); PdfDocument? source = null;
        Attempt? result = null; Exception? primary = null; var attempt = new Observation();
        try
        {
            source = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(scratch, true), token).ConfigureAwait(false)
                : PdfDocument.Open(input, OpenOptions(scratch, false), token);
            using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token); if (control == "pre-cancel") cancelled.Cancel();
            object finding;
            try
            {
                result = await Remove(source, "fill", control, asynchronous, attempt, cancelled.Token).ConfigureAwait(false);
                if (control != "destination-dispose" || !result.Report.CleanupFailed)
                    throw new InvalidOperationException("The fixed path-redaction control unexpectedly completed.");
                finding = new { result.Report };
            }
            catch (PdfException error) when (error.Operation == (asynchronous ? "RedactAsync" : "Redact")
                && (Limit(control) is { } limit && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == limit
                    || Reason(control) is { } reason && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-053"
                    && Equals(error.Data["PdfLibrary.RedactionReason"], reason)))
            { finding = new { error.Code, error.FeatureId, error.Operation, error.LimitName,
                reason = error.Data["PdfLibrary.RedactionReason"]?.ToString() }; }
            catch (ArgumentException error) when ((control is "missing-factory" or "invalid-region") && error.ParamName == "options"
                || control == "nonempty-scratch" && error.ParamName == "ScratchFactory")
            { finding = new { code = error.GetType().Name, error.ParamName }; }
            catch (OperationCanceledException error) when (control == "pre-cancel" && cancelled.IsCancellationRequested
                && error.CancellationToken == cancelled.Token)
            { finding = new { code = "OperationCanceledException", originalToken = true }; }
            catch (SignatureSigningSample.TeachingDestinationFailure) when (control == "destination-prefix")
            { finding = new { code = "TeachingDestinationFailure" }; }
            var unchanged = await Paths(source, asynchronous, token).ConfigureAwait(false);
            await Close(source, input, scratch, asynchronous, null).ConfigureAwait(false); source = null;
            return new { status = Status, control, asynchronous, finding, attempt.Ownership, unchangedSource = unchanged,
                sourceClosed = input.Closed, input.SyncReads, input.AsyncReads, input.AsyncDisposed, sourceScratch = scratch.Facts(),
                interpretation = "Setup precedes narrow actual failure observations. A pre-output refusal is not a partial redaction; final destination I/O may leave an audited candidate prefix. No check executed during implementation." };
        }
        catch (Exception error) { primary = error; throw; }
        finally { try { await Close(source, input, scratch, asynchronous, primary).ConfigureAwait(false); }
            finally { Array.Clear(bytes); if (result is not null) Array.Clear(result.Bytes); } }
    }
    private static string? Limit(string control) => control switch {
        "output-cap" => "MaxOutputBytes", "scratch-cap" => "MaxScratchBytes", "work-cap" => "MaxWork",
        "paint-cap" => "MaxPaintUnits", "decoded-cap" => "MaxDecodedBytes", "rewritten-cap" => "MaxRewrittenBytes",
        "segments-cap" => "MaxPathSegments", _ => null
    };
    private static string? Reason(string control) => control switch {
        "clip" => "I63-clip-dependency", "hairline" or "singular" => "I63-geometry-profile",
        "tagged" or "appearance-root" => "I63-semantic-closure",
        "form-root" or "tiling-root" or "hidden-root" or "metadata-root" => "I63-content-profile",
        "image-root" => "I63-image-required", "refuse-shared" => "I63-shared-content", _ => null
    };
}
