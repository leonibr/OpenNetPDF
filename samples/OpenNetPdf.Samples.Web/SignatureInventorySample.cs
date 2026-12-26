using System.Runtime.ExceptionServices;

namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureInventorySample
{
    internal const string Status = "Implemented — verification deferred";
    private const int SourceLimit = 65536;
    internal static readonly string[] Recipes = ["unsigned", "unsigned-null", "whole-current", "direct-signature",
        "empty-contents", "unknown-subfilter", "partial-prefix", "extra-gap", "overlap", "out-of-file", "odd-range",
        "wrong-contents", "previous-revision", "removed-field", "replaced-signature", "stale-range-replacement",
        "two-signatures", "catalog-docmdp", "catalog-usage-rights", "unreferenced", "trailing-whitespace", "seekable-snapshot",
        "encrypted-user", "encrypted-owner", "encrypted-signature-user", "encrypted-signature-owner"];
    internal static readonly string[] Controls = ["input-cap", "scratch-cap", "revisions-cap", "signatures-cap",
        "fields-cap", "pairs-cap", "contents-cap", "aggregate-contents-cap", "storage-cap", "work-cap",
        "pre-cancel", "invalid-limit", "missing-factory", "async-factory-required", "nonempty-scratch", "missing-password", "wrong-password"];

    internal static async Task<object> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(90));
        token = deadline.Token; byte[] source = Source(recipe, token);
        try
        {
            string? profile = recipe.StartsWith("encrypted-", StringComparison.Ordinal) ? recipe : null;
            var first = await Observe(source, recipe == "seekable-snapshot", asynchronous, profile, token).ConfigureAwait(false);
            var second = await Observe(source, recipe == "seekable-snapshot", asynchronous, profile, token).ConfigureAwait(false);
            return new { status = Status, recipe, asynchronous, bytes = source.Length, first, second,
                interpretation = "Two independent actual inspections of the same fixed bytes. Reports remain readable after source and scratch closure. Contents is inert teaching data, not CMS: coverage is not cryptographic integrity, trust, trusted time, permission or modification acceptance. encrypted-user/owner retain the unchanged empty-inventory I55 fixture; encrypted-signature-user/owner append an original typed incremental signature revision to its unchanged R6 prefix, exercising the direct Contents security role without cryptographic validity claims." };
        }
        finally { Array.Clear(source); }
    }

    private static PdfOpenOptions SourceOptions(ScratchFactory scratch, bool asynchronous, string? control) => new() {
        LeaveOpen = false, Password = control switch { "encrypted-user" or "encrypted-signature-user" => "sample-user".AsMemory(),
            "encrypted-owner" or "encrypted-signature-owner" => "sample-owner".AsMemory(), "wrong-password" => "incorrect-fixed-input".AsMemory(), _ => null },
        MaxInputBytes = SourceLimit, MaxScratchBytes = SourceLimit,
        MaxIndirectObjects = 128, MaxPages = 2, MaxAccountedStorageBytes = 16777216,
        MaxWorkPerOperation = SecurityProfile(control) ? 200000000 : 10000000, MaxLifetimeWork = 500000000,
        Deadline = TimeSpan.FromSeconds(30),
        ScratchFactory = control == "missing-factory" ? null : !asynchronous || control == "async-factory-required" ? scratch : null,
        AsyncScratchFactory = control is "missing-factory" or "async-factory-required" || !asynchronous ? null : scratch
    };

    private static PdfSignatureInspectionOptions InspectionOptions(string? control) => new() {
        MaxInputBytes = control == "input-cap" ? 1 : SourceLimit,
        MaxScratchBytes = control == "scratch-cap" ? 1 : SourceLimit,
        MaxRevisions = control == "revisions-cap" ? 1 : 8,
        MaxSignatures = control == "signatures-cap" ? 1 : 64,
        MaxFieldNodes = control == "fields-cap" ? 1 : 128,
        MaxByteRangePairs = control == "pairs-cap" ? 1 : 8,
        MaxContentsBytes = control == "contents-cap" ? 1 : 256,
        MaxAggregateContentsBytes = control == "aggregate-contents-cap" ? 1 : 4096,
        MaxAccountedStorageBytes = control == "storage-cap" ? 1 : 16777216,
        MaxWorkPerOperation = control == "invalid-limit" ? 0 : control == "work-cap" ? 1 : SecurityProfile(control) ? 200000000 : 10000000,
        Deadline = TimeSpan.FromSeconds(30)
    };
    private static bool SecurityProfile(string? control) => control is "encrypted-user" or "encrypted-owner"
        or "encrypted-signature-user" or "encrypted-signature-owner" or "missing-password" or "wrong-password";

    private static async Task<object> Observe(byte[] source, bool seekable, bool asynchronous, string? control, CancellationToken token)
    {
        var input = new Input(source, asynchronous, seekable);
        var scratch = new ScratchFactory(control == "nonempty-scratch");
        var sourceOptions = SourceOptions(scratch, asynchronous, control); var limits = InspectionOptions(control);
        PdfSignatureInventory? inventory = null; Exception? primary = null;
        bool sourceClosedByInspector = false, scratchClosedByInspector = false;
        try
        {
            inventory = asynchronous
                ? await PdfSignatureInspector.InspectAsync(input, sourceOptions, limits, token).ConfigureAwait(false)
                : PdfSignatureInspector.Inspect(input, sourceOptions, limits, token);
            sourceClosedByInspector = input.Closed; scratchClosedByInspector = scratch.Last?.Closed ?? false;
        }
        catch (Exception error) { primary = error; throw; }
        finally { await Close(input, scratch, asynchronous, primary).ConfigureAwait(false); }
        return new { inventory,
            coverage = inventory!.Signatures.Select(item => new { item.RevisionIndex, item.FieldPath, item.Role,
                coverage = item.Coverage.ToString(), cmsIntegrity = item.CmsIntegrity.ToString(), item.CurrentWholeCoverage,
                item.CoveredRevision, item.HasLaterBytes, item.DiagnosticReason }).ToArray(),
            ownership = new { sourceClosedByInspector, scratchClosedByInspector, sourceClosed = input.Closed,
                input.Seekable, input.SyncReads, input.AsyncReads, input.AsyncDisposed, scratch = scratch.Facts() } };
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(90));
        token = deadline.Token;
        // Fixed valid source construction precedes the narrow library catch.
        string recipe = control is "missing-password" or "wrong-password" ? "encrypted-user"
            : control is "revisions-cap" or "signatures-cap" or "fields-cap" ? "two-signatures" : "whole-current";
        byte[] source = Source(recipe, token);
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token);
        if (control == "pre-cancel") cancelled.Cancel();
        var operationToken = control == "pre-cancel" ? cancelled.Token : token;
        try
        {
            object observation;
            try
            {
                var completed = await Observe(source, false, asynchronous, control, operationToken).ConfigureAwait(false);
                if (control != "async-factory-required" || asynchronous)
                    throw new InvalidOperationException("The selected bounded inventory control was not observed.");
                observation = new { completed, explanation = "A sync factory is valid for Inspect; InspectAsync requires the matching async factory." };
            }
            catch (PdfException error) when (ExpectedLimit(error, control, asynchronous))
            { observation = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
            catch (PdfException error) when (error.Operation == (asynchronous ? "InspectAsync" : "Inspect")
                && error.FeatureId == "PDF-050" && (control == "missing-password" && error.Code == "PasswordRequired"
                    || control == "wrong-password" && error.Code == "InvalidPassword"))
            { observation = new { error.Code, error.FeatureId, error.Operation }; }
            catch (ArgumentException error) when (control == "invalid-limit" && error.ParamName == "options"
                || (control == "missing-factory" || control == "async-factory-required" && asynchronous) && error.ParamName == "sourceOptions"
                || control == "nonempty-scratch" && error.ParamName == "ScratchFactory")
            { observation = new { code = error.GetType().Name, error.ParamName }; }
            catch (OperationCanceledException error) when (control == "pre-cancel" && error.CancellationToken == operationToken)
            { observation = new { code = "OperationCanceledException", originalToken = true }; }
            return new { status = Status, control, asynchronous, observation,
                interpretation = "Narrow actual library limit/argument/cancellation observation. No CMS verification, timing assertion, fixture execution or passing-check claim." };
        }
        finally { Array.Clear(source); }
    }

    private static bool ExpectedLimit(PdfException error, string control, bool asynchronous)
    {
        string? limit = control switch {
            "input-cap" => "MaxInputBytes", "scratch-cap" => "MaxScratchBytes", "revisions-cap" => "MaxRevisions",
            "signatures-cap" => "MaxSignatures", "fields-cap" => "MaxFieldNodes", "pairs-cap" => "MaxByteRangePairs",
            "contents-cap" => "MaxContentsBytes", "aggregate-contents-cap" => "MaxAggregateContentsBytes",
            "storage-cap" => "MaxAccountedStorageBytes", "work-cap" => "MaxWorkPerOperation", _ => null
        };
        return limit is not null && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
            && error.Operation == (asynchronous ? "InspectAsync" : "Inspect") && error.LimitName == limit;
    }

    internal static async Task Close(Input input, ScratchFactory factory, bool asynchronous, Exception? primary)
    {
        Exception? failure = primary;
        try { if (asynchronous) await input.DisposeAsync().ConfigureAwait(false); else input.Dispose(); }
        catch (Exception error) { if (failure is null) failure = error; else failure.Data["PdfLibrary.SampleCleanupFailed"] = true; }
        try { await factory.Close().ConfigureAwait(false); }
        catch (Exception error) { if (failure is null) failure = error; else failure.Data["PdfLibrary.SampleCleanupFailed"] = true; }
        if (primary is null && failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
