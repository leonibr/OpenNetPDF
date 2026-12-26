using System.Runtime.ExceptionServices;

namespace OpenNetPdf.Samples.Web;

internal static partial class RedactionTextSample
{
    internal const string Status = "Integration pending — verification deferred";
    private const int SourceLimit = 131072;
    internal static readonly string[] Recipes = ["single-show", "tj-array", "adjacent-shows", "quote-show", "double-quote-show",
        "whole-show", "invisible", "actual-text", "shared-program", "independent-programs", "no-match", "no-fabricated-space", "leave-open", "nonseekable"];
    internal static readonly string[] Controls = ["shared-font", "refuse-shared", "clip-text", "text-cap", "glyph-cap", "font-cap",
        "requests-cap", "decoded-cap", "rewritten-cap", "output-cap", "scratch-cap", "work-cap", "missing-factory", "wrong-factory-mode",
        "nonempty-scratch", "empty-match", "invalid-utf16", "no-requests", "pre-cancel", "destination-prefix", "destination-dispose"];
    private sealed record Attempt(byte[] Bytes, PdfRedactionReport Report, object Ownership);
    private sealed class Observation { internal object? Ownership; }

    private static PdfOpenOptions OpenOptions(SignatureInventorySample.ScratchFactory scratch, bool asynchronous, bool leaveOpen = false) => new() {
        MaxInputBytes = SourceLimit, MaxScratchBytes = SourceLimit, MaxPages = 2, MaxIndirectObjects = 256,
        MaxTokenBytes = 8192, MaxCollectionEntries = 2048, MaxDirectNesting = 32, MaxReferenceTraversalDepth = 32,
        MaxContentOperatorsPerPage = 4096, MaxContentBytesPerStream = SourceLimit, MaxLifetimeContentBytes = 4194304,
        MaxAccountedStorageBytes = 33554432, MaxWorkPerOperation = 100000000, MaxLifetimeWork = 600000000,
        Deadline = TimeSpan.FromSeconds(30), LeaveOpen = leaveOpen,
        ScratchFactory = asynchronous ? null : scratch, AsyncScratchFactory = asynchronous ? scratch : null
    };

    private static PdfRedactionOptions Options(string recipe, string? control, bool asynchronous,
        SignatureInventorySample.ScratchFactory scratch) => new() {
        TextMatches = control switch { "empty-match" => [""], "invalid-utf16" => ["\uD800"], "no-requests" => [],
            "requests-cap" => ["SECRET", "Public"], _ => [recipe == "no-fabricated-space" ? "SEC RET" : "SECRET"] },
        SharedContentPolicy = control == "refuse-shared" ? PdfRedactionSharedContentPolicy.RefuseShared
            : PdfRedactionSharedContentPolicy.RemoveAllAffectedUses,
        LeaveOpen = recipe == "leave-open", Deadline = TimeSpan.FromSeconds(30),
        ScratchFactory = control == "missing-factory" || (control == "wrong-factory-mode" ? !asynchronous : asynchronous) ? null : scratch,
        AsyncScratchFactory = control == "missing-factory" || (control == "wrong-factory-mode" ? asynchronous : !asynchronous) ? null : scratch,
        Limits = new() { MaxRequests = control == "requests-cap" ? 1 : 4, MaxPages = 2,
            MaxTextCodeUnits = control == "text-cap" ? 1 : 8192, MaxGlyphs = control == "glyph-cap" ? 1 : 4096,
            MaxFontBytes = control == "font-cap" ? 1 : 262144,
            MaxProgramObjects = 64, MaxProgramInvocations = 128, MaxGraphEdges = 4096, MaxDepth = 16,
            MaxPaintUnits = 256, MaxPathSegments = 4096, MaxDecodedBytes = control == "decoded-cap" ? 1 : 524288,
            MaxRewrittenBytes = control == "rewritten-cap" ? 1 : 524288,
            MaxOutputBytes = control == "output-cap" ? 1 : SourceLimit,
            MaxScratchBytes = control == "scratch-cap" ? 1 : SourceLimit,
            MaxAccountedStorageBytes = 33554432, MaxWork = control == "work-cap" ? 1 : 100000000, MaxDiagnostics = 256 }
    };

    private static async Task<Attempt> Remove(PdfDocument source, string recipe, string? control, bool asynchronous,
        Observation observation, CancellationToken token)
    {
        var scratch = new SignatureInventorySample.ScratchFactory(control == "nonempty-scratch", capacity: SourceLimit);
        var output = new SignatureSigningSample.Destination(asynchronous, recipe != "nonseekable", control, capacity: SourceLimit);
        Exception? primary = null; byte[]? bytes = null; PdfRedactionReport? report = null;
        try
        {
            var options = Options(recipe, control, asynchronous, scratch);
            report = asynchronous ? await PdfRedactor.RedactAsync(source, output, options, token).ConfigureAwait(false)
                : PdfRedactor.Redact(source, output, options, token);
            bytes = output.Snapshot();
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            bool outputClosedByRedactor = output.Closed; Exception? failure = primary;
            try { await scratch.Close().ConfigureAwait(false); }
            catch (Exception error) { if (failure is null) failure = error; else failure.Data["PdfLibrary.SampleCleanupFailed"] = true; }
            try { if (asynchronous) await output.DisposeAsync().ConfigureAwait(false); else output.Dispose(); }
            catch (Exception error) {
                if (failure is null) {
                    if (control == "destination-dispose" && report is { CleanupFailed: true }) { }
                    else failure = error;
                }
                else failure.Data["PdfLibrary.SampleCleanupFailed"] = true;
            }
            observation.Ownership = new { outputClosedByRedactor, output = output.Facts(), scratch = scratch.Facts() };
            output.Wipe();
            if (primary is null && failure is not null) {
                if (bytes is not null) Array.Clear(bytes); ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }
        return new(bytes!, report!, observation.Ownership!);
    }

    private static async Task<object> Inspect(PdfDocument source, bool asynchronous, CancellationToken token)
    {
        var pages = new List<object>();
        for (int page = 0; page < source.PageCount; page++)
        {
            var textOptions = new PdfTextExtractionOptions { OptionalContentMode = PdfOptionalContentMode.AllContent,
                MaxTextCodeUnits = 8192, MaxGlyphs = 4096, MaxCMapEntries = 1024, MaxCMapCodeUnits = 4096,
                MaxFormInvocations = 64, MaxFormDepth = 16, Deadline = TimeSpan.FromSeconds(30) };
            var text = asynchronous ? await source.GetPageTextAsync(page, textOptions, token).ConfigureAwait(false)
                : source.GetPageText(page, textOptions, token);
            var assetOptions = new PdfAssetExtractionOptions { Kinds = PdfAssetKinds.All, MaxAssets = 64, MaxOccurrences = 256,
                MaxFormDepth = 16, MaxFormInvocations = 64, MaxPathSegments = 4096, MaxMetadataNodes = 4096, MaxMetadataDepth = 16,
                MaxEncodedBytes = 524288, MaxDecodedBytes = 524288, MaxAccountedStorageBytes = 33554432,
                MaxWork = 32000000, Deadline = TimeSpan.FromSeconds(30) };
            var assets = asynchronous ? await source.GetPageAssetsAsync(page, assetOptions, token).ConfigureAwait(false)
                : source.GetPageAssets(page, assetOptions, token);
            // Metadata byte strings, glyph character codes and text itself never enter
            // the response. These bounded observations do not replace the runtime audit.
            pages.Add(new { page, geometry = source.GetPageInfo(page, token), textCodeUnits = text.Text.Length, glyphs = text.Glyphs.Count,
                assets = assets.Assets.Select(asset => new { asset.Index, asset.Kind, asset.EncodedByteLength,
                    asset.SourceObjectNumber, asset.SourceGeneration, asset.SourceOffset,
                    font = asset.Font is { } font ? new { font.Subtype, font.ProgramSubtype, font.IsEmbedded } : null }).ToArray(),
                occurrences = assets.Occurrences.Select(occurrence => new { occurrence.Index, occurrence.AssetIndex,
                    occurrence.InvocationPath, occurrence.Transform, occurrence.HasClipping, occurrence.HasTransparency,
                    occurrence.DependencyAssetIndices }).ToArray() });
        }
        return pages.ToArray();
    }

    private static async Task Close(PdfDocument? document, SignatureInventorySample.Input input,
        SignatureInventorySample.ScratchFactory scratch, bool asynchronous, Exception? primary)
    {
        Exception? failure = primary;
        try { if (document is not null) await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        catch (Exception error) { if (failure is null) failure = error; else failure.Data["PdfLibrary.SampleCleanupFailed"] = true; }
        try { await SignatureInventorySample.Close(input, scratch, asynchronous, failure).ConfigureAwait(false); }
        catch (Exception error) { failure ??= error; }
        if (primary is null && failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static async Task<object> Reopen(byte[] bytes, bool asynchronous, CancellationToken token)
    {
        var input = new SignatureInventorySample.Input(bytes, asynchronous, true);
        var scratch = new SignatureInventorySample.ScratchFactory(false, capacity: SourceLimit);
        PdfDocument? source = null; Exception? primary = null;
        try
        {
            source = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(scratch, true), token).ConfigureAwait(false)
                : PdfDocument.Open(input, OpenOptions(scratch, false), token);
            return await Inspect(source, asynchronous, token).ConfigureAwait(false);
        }
        catch (Exception error) { primary = error; throw; }
        finally { await Close(source, input, scratch, asynchronous, primary).ConfigureAwait(false); }
    }

    internal static async Task<SignatureMultipleSample.Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        byte[] bytes = await Source(recipe, asynchronous, token).ConfigureAwait(false);
        var input = new SignatureInventorySample.Input(bytes, asynchronous, recipe != "nonseekable");
        var scratch = new SignatureInventorySample.ScratchFactory(false, capacity: SourceLimit);
        PdfDocument? source = null; Attempt? first = null, second = null; Exception? primary = null; bool returned = false;
        try
        {
            var options = OpenOptions(scratch, asynchronous, recipe == "leave-open");
            source = asynchronous ? await PdfDocument.OpenAsync(input, options, token).ConfigureAwait(false) : PdfDocument.Open(input, options, token);
            var before = await Inspect(source, asynchronous, token).ConfigureAwait(false);
            first = await Remove(source, recipe, null, asynchronous, new(), token).ConfigureAwait(false);
            second = await Remove(source, recipe, null, asynchronous, new(), token).ConfigureAwait(false);
            var unchanged = await Inspect(source, asynchronous, token).ConfigureAwait(false);
            await Close(source, input, scratch, asynchronous, null).ConfigureAwait(false); source = null;
            var firstInventory = await Reopen(first.Bytes, asynchronous, token).ConfigureAwait(false);
            var secondInventory = await Reopen(second.Bytes, asynchronous, token).ConfigureAwait(false);
            var result = new SignatureMultipleSample.Result(first.Bytes, new { status = Status, recipe, asynchronous, before,
                first = new { first.Report, first.Ownership, bytes = first.Bytes.Length, inventory = firstInventory },
                second = new { second.Report, second.Ownership, bytes = second.Bytes.Length, inventory = secondInventory },
                unchangedSource = unchanged, sourceClosed = input.Closed, input.SyncReads, input.AsyncReads, input.AsyncDisposed,
                sourceScratch = scratch.Facts(),
                interpretation = "Two actual independent Redact operations reuse one immutable caller-owned source, which closes before either output is reopened. Counts and inventories are observations, not independent security proof. No source/matched text, byte strings or short-secret hashes are reported. Full rewrite/audit belongs to the actual redactor; original files, prior downloads and external storage remain outside its artifact guarantee." });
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
        string recipe = control == "refuse-shared" ? "shared-program" : control;
        byte[] bytes = await Source(recipe, asynchronous, token).ConfigureAwait(false);
        var input = new SignatureInventorySample.Input(bytes, asynchronous, true);
        var scratch = new SignatureInventorySample.ScratchFactory(false, capacity: SourceLimit);
        PdfDocument? source = null; Attempt? result = null; Exception? primary = null; var attempt = new Observation();
        try
        {
            source = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(scratch, true), token).ConfigureAwait(false)
                : PdfDocument.Open(input, OpenOptions(scratch, false), token);
            using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token); if (control == "pre-cancel") cancelled.Cancel();
            object finding;
            try
            {
                result = await Remove(source, recipe, control, asynchronous, attempt, cancelled.Token).ConfigureAwait(false);
                if (control != "destination-dispose" || !result.Report.CleanupFailed)
                    throw new InvalidOperationException("The fixed literal-redaction control unexpectedly completed.");
                finding = new { result.Report };
            }
            catch (PdfException error) when (error.Operation == (asynchronous ? "RedactAsync" : "Redact")
                && (Limit(control) is { } limit && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == limit
                    || Reason(control) is { } reason && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-053"
                    && Equals(error.Data["PdfLibrary.RedactionReason"], reason)))
            { finding = new { error.Code, error.FeatureId, error.Operation, error.LimitName, reason = error.Data["PdfLibrary.RedactionReason"]?.ToString() }; }
            catch (ArgumentException error) when ((control is "missing-factory" or "wrong-factory-mode" or "empty-match" or "invalid-utf16" or "no-requests") && error.ParamName == "options"
                || control == "nonempty-scratch" && error.ParamName == "ScratchFactory")
            { finding = new { code = error.GetType().Name, error.ParamName }; }
            catch (OperationCanceledException error) when (control == "pre-cancel" && cancelled.IsCancellationRequested && error.CancellationToken == cancelled.Token)
            { finding = new { code = "OperationCanceledException", originalToken = true }; }
            catch (SignatureSigningSample.TeachingDestinationFailure) when (control == "destination-prefix")
            { finding = new { code = "TeachingDestinationFailure" }; }
            var unchanged = await Inspect(source, asynchronous, token).ConfigureAwait(false);
            await Close(source, input, scratch, asynchronous, null).ConfigureAwait(false); source = null;
            return new { status = Status, control, asynchronous, finding, attempt.Ownership, unchangedSource = unchanged,
                sourceClosed = input.Closed, input.SyncReads, input.AsyncReads, input.AsyncDisposed, sourceScratch = scratch.Facts(),
                interpretation = "Only the exact declared operation/limit/profile failure is caught; setup and unrelated failures propagate. Pre-output refusal yields no successful candidate. Final destination I/O may leave an audited candidate prefix; destination-only disposal failure is the explicit CleanupFailed report." };
        }
        catch (Exception error) { primary = error; throw; }
        finally { try { await Close(source, input, scratch, asynchronous, primary).ConfigureAwait(false); }
            finally { Array.Clear(bytes); if (result is not null) Array.Clear(result.Bytes); } }
    }

    private static string? Limit(string control) => control switch {
        "text-cap" => "MaxTextCodeUnits", "glyph-cap" => "MaxGlyphs", "font-cap" => "MaxFontBytes", "requests-cap" => "MaxRequests",
        "decoded-cap" => "MaxDecodedBytes", "rewritten-cap" => "MaxRewrittenBytes", "output-cap" => "MaxOutputBytes",
        "scratch-cap" => "MaxScratchBytes", "work-cap" => "MaxWork", _ => null
    };
    private static string? Reason(string control) => control switch {
        "shared-font" => "I63-font-closure", "refuse-shared" => "I63-shared-content", "clip-text" => "I63-clip-dependency", _ => null
    };
}
