namespace OpenNetPdf.Samples.Web;

internal static partial class LinearizationSample
{
    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        if (control.StartsWith("composition-", StringComparison.Ordinal)) return await CompositionControl(control, asynchronous, token).ConfigureAwait(false);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token);
        bool catalogControl = control.StartsWith("catalog-", StringComparison.Ordinal) || control is "annotations-profile" or "optional-profile";
        bool compositionControl = control is "encryption-profile" or "optimization-profile" or "lossy-profile";
        string selectedControl = control.StartsWith("catalog-", StringComparison.Ordinal) ? control[8..] : control;
        bool scratchControl = selectedControl.Contains("scratch", StringComparison.Ordinal) && selectedControl != "scratch-cap"
            || selectedControl is "factory-failure" or "zero-grant" or "async-factory-required";
        var scratch = scratchControl ? new ScratchFactory(selectedControl == "external-scratch" ? "normal" : selectedControl, cancelled) : null;
        using var builder = Builder();
        // Valid font/image/native setup precedes the narrow expected Save catch.
        var setup = await Populate(builder, control.StartsWith("catalog-", StringComparison.Ordinal) ? "catalog-ap-domains" : "shared-resources", asynchronous, token).ConfigureAwait(false);
        if (control == "annotations-profile") builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(10, 10, 34, 34)) {
            Name = "retained-linearization-note", Contents = "Annotation catalog family is preserved by an ordinary retry." }, token);
        if (control == "optional-profile") builder.SetOptionalContent(new([new("retained", "Preserved catalog group", ["View"])], [], new("default"), []), token);
        object before = new { content = Snapshot(builder, setup.Pages, token), catalog = BuilderCatalog(builder, setup.Pages, token) };
        var destination = new Destination(asynchronous, control is "destination-open" or "destination-close", control == "destination-dispose",
            seekable: control == "destination-prefix", initialPrefix: control == "destination-prefix");
        if (selectedControl == "pre-cancel") cancelled.Cancel();
        var saveToken = selectedControl is "pre-cancel" or "scratch-cancel" ? cancelled.Token : token;
        var options = Options(true, asynchronous, scratch, selectedControl); object? observation = null;
        try {
            try {
                var report = await Save(builder, destination, options, asynchronous, saveToken).ConfigureAwait(false);
                if (control == "destination-dispose" && report.CleanupFailed)
                    observation = new { completed = true, report };
                else if (control == "async-factory-required" && !asynchronous)
                    observation = new { completed = true, report, explanation = "A sync-only factory is valid for Save; its SaveAsync counterpart refuses before callbacks." };
                else if (control is "annotations-profile" or "optional-profile" or "catalog-external-scratch")
                    observation = new { completed = true, report,
                        reopened = await Reopen(destination.Buffer, destination.Count, asynchronous, token).ConfigureAwait(false),
                        explanation = "Current catalog delivery makes this an actual successful Save/reopen consumer. The former catalog refusal is not retained as a fake result." };
                else if (compositionControl)
                    observation = new { completed = true, report,
                        reopened = await Reopen(destination.Buffer, destination.Count, asynchronous, token,
                            control == "encryption-profile" ? TeachingUser.AsMemory() : null).ConfigureAwait(false),
                        explanation = "The selected encryption, lossless or lossy option composes with linearization through the actual Save/reopen path. The teaching User credential is supplied only for the protected reopen; the source graph has no encrypted origin and its retry stays ordinary." };
                else throw new InvalidOperationException("The selected fixed linearization control was not observed.");
            }
            catch (PdfException error) when (Expected(error, control, asynchronous)) {
                observation = new { error.Code, error.FeatureId, error.Operation, error.LimitName,
                    reason = error.Data["PdfLibrary.LinearizationReason"], secondaryCleanupFailure = error.Data["PdfLibrary.CleanupFailed"] };
            }
            catch (ArgumentException error) when (ArgumentExpected(error, control, asynchronous)) {
                observation = new { code = error.GetType().Name, error.ParamName };
            }
            catch (OperationCanceledException error) when ((selectedControl is "pre-cancel" or "scratch-cancel") && error.CancellationToken == saveToken) {
                observation = new { code = "OperationCanceledException", originalToken = true };
            }
            catch (IOException error) when (ReferenceEquals(error, scratch?.Failure) || ReferenceEquals(error, destination.Failure)) {
                observation = new { code = "IOException", originalScratchFailure = ReferenceEquals(error, scratch?.Failure),
                    originalDestinationFailure = ReferenceEquals(error, destination.Failure), secondaryCleanupFailure = error.Data["PdfLibrary.CleanupFailed"] };
            }
            var ownership = new { destination.Closed, destination.AsyncWrites, destination.AsyncDisposed, destination.SeekCalls,
                prefixBytes = destination.Count, initialPrefixBytes = control == "destination-prefix" ? 1 : 0, options.LeaveOpen };
            var after = new { content = Snapshot(builder, setup.Pages, token), catalog = BuilderCatalog(builder, setup.Pages, token) };
            var retry = new Destination(asynchronous);
            object ordinary;
            try {
                var report = await Save(builder, retry, Options(false, asynchronous), asynchronous, token).ConfigureAwait(false);
                ordinary = new { report, bytes = retry.Count, reopened = await Reopen(retry.Buffer, retry.Count, asynchronous, token).ConfigureAwait(false) };
            }
            finally { try { await retry.Close().ConfigureAwait(false); } finally { retry.Clear(); } }
            return new { status = compositionControl ? CompositionStatus : catalogControl ? CatalogStatus : Status, control, asynchronous, setup.Sources, before, after, observation, ownership, scratch = scratch?.Facts(), ordinary,
                limitation = "Actual Save consumer observations, not passing verification. Profile/planning/staging and the bounded scratch seek/read probe precede destination output; later final-copy scratch I/O, destination I/O, aggregate work/deadline/cancel can leave a prefix. Ordinary retry retains the graph and its catalogs. No hint/range validation is inferred." };
        }
        finally {
            try { try { await destination.Close().ConfigureAwait(false); } finally { destination.Clear(); } }
            finally { if (scratch is not null) await scratch.Close(asynchronous).ConfigureAwait(false); }
        }
    }
    private static bool ArgumentExpected(ArgumentException error, string control, bool asynchronous) => control switch {
        "invalid-limit" or "null-limits" => error.ParamName == "options",
        "async-factory-required" => asynchronous && error.ParamName == "options",
        "nonempty-scratch" or "nonseekable-scratch" or "unreadable-scratch" or "unwritable-scratch" or "zero-grant" => error.ParamName == "ScratchFactory",
        "destination-prefix" => error.ParamName == "destination", _ => false
    };
    private static bool Expected(PdfException error, string control, bool asynchronous)
    {
        if (error.Operation != (asynchronous ? "SaveAsync" : "Save")) return false;
        if (control.StartsWith("catalog-", StringComparison.Ordinal)) control = control[8..];
        string? limit = control switch {
            "pages-cap" => "MaxLinearizationPages", "objects-cap" => "MaxLinearizationObjects",
            "references-cap" => "MaxLinearizationReferences", "depth-cap" => "MaxLinearizationDepth",
            "shared-cap" => "MaxLinearizationSharedReferences", "hints-cap" => "MaxLinearizationHintBytes",
            "scratch-cap" => "MaxLinearizationScratchBytes", "storage-cap" => "MaxLinearizationAccountedStorageBytes",
            "work-cap" => "MaxLinearizationWork", "output-cap" => "MaxOutputBytes", _ => null
        };
        return limit is not null && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == limit;
    }
}
