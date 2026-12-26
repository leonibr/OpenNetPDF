namespace OpenNetPdf.Samples.Web;

internal static partial class LossyOptimizationSample
{
    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        bool copied = control.StartsWith("copied-", StringComparison.Ordinal);
        string selectedControl = copied ? control[7..] : control;
        using var builder = Builder(selectedControl);
        string recipe = copied ? control == "copied-inline-unused" ? control : "copied-raw"
            : control == "row-cap" ? "jpeg-gray" : "combined-dedup";
        // Registration, authentication and import happen outside the expected Save catch.
        var setup = await Populate(builder, recipe, asynchronous, token).ConfigureAwait(false);
        object? security = null;
        if (control is "consent-required" or "restricted-output")
            security = await ImportSecurity(builder, control == "restricted-output", asynchronous, token).ConfigureAwait(false);
        var before = builder.GetImageInfo(setup.Image, token);
        var destination = new Destination(asynchronous, selectedControl is "destination-open" or "destination-close", selectedControl == "destination-dispose");
        using var cancelled = new CancellationTokenSource();
        if (selectedControl == "pre-cancel") cancelled.Cancel();
        var saveToken = selectedControl == "pre-cancel" ? cancelled.Token : token;
        var options = Options(true, recipe, selectedControl);
        object? observation = null;
        try {
            try {
                var report = await Save(builder, destination, options, asynchronous, saveToken).ConfigureAwait(false);
                if (control != "destination-dispose" || !report.CleanupFailed)
                    throw new InvalidOperationException("The selected fixed Save control was not observed.");
                observation = new { completedOutput = true, report };
            }
            catch (PdfException error) when (Expected(error, control, asynchronous)) {
                observation = new { error.Code, error.Operation, error.FeatureId, error.LimitName,
                    reason = error.Data["PdfLibrary.OptimizationReason"], securityReason = error.Data["PdfLibrary.SecurityReason"],
                    permission = error.Data["PdfLibrary.Permission"] };
            }
            catch (OperationCanceledException error) when (selectedControl == "pre-cancel" && error.CancellationToken == saveToken) {
                observation = new { code = "OperationCanceledException", originalToken = true };
            }
            catch (ArgumentOutOfRangeException) when (control == "invalid-bounds") {
                observation = new { code = "ArgumentOutOfRangeException", invalidPixelWidth = 0 };
            }
            catch (IOException error) when (selectedControl is "destination-open" or "destination-close" && ReferenceEquals(error, destination.Failure)) {
                observation = new { code = "IOException", originalDestinationFailure = true };
            }
            var ownership = new { destination.Closed, destination.AsyncDisposed, destination.AsyncWrites,
                prefixBytes = destination.Count, options.LeaveOpen };
            var after = builder.GetImageInfo(setup.Image, token);
            object? retry = null;
            if (control != "restricted-output") {
                var next = new Destination(asynchronous);
                try {
                    var report = await Save(builder, next, Options(false, recipe), asynchronous, token).ConfigureAwait(false);
                    retry = new { report, bytes = next.Count, reopened = await Reopen(next.Buffer, next.Count, asynchronous, token,
                        skipImageInventory: control == "copied-inline-unused").ConfigureAwait(false) };
                }
                finally { try { await next.Close().ConfigureAwait(false); } finally { next.Clear(); } }
            }
            return new { status = copied ? CopiedStatus : Status, control, asynchronous, setup.Sources, security, observation, ownership,
                before, after, retry,
                limitation = "Actual Save controls, not passing verification. Planning refusals precede output; parent deadline/output/cancel and destination failures may leave a prefix. CleanupFailed after complete output does not mean successful destination cleanup." };
        }
        finally { try { await destination.Close().ConfigureAwait(false); } finally { destination.Clear(); } }
    }
    private static bool Expected(PdfException error, string control, bool asynchronous)
    {
        if (error.Operation != (asynchronous ? "SaveAsync" : "Save")) return false;
        if (control == "copied-inline-unused") return error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-060"
            && Equals(error.Data["PdfLibrary.OptimizationReason"], "I52-resource-use-profile");
        if (control.StartsWith("copied-", StringComparison.Ordinal)) control = control[7..];
        if (control is "consent-required" or "restricted-output") return error.FeatureId == "PDF-050" && (control == "consent-required"
            ? error.Code == "UnsupportedFeature" && Equals(error.Data["PdfLibrary.SecurityReason"], "CleartextOutputConsentRequired")
            : error.Code == "PermissionDenied" && Equals(error.Data["PdfLibrary.Permission"], "UnrestrictedClearOutput"));
        string? limit = control switch {
            "objects-cap" => "MaxOptimizationObjects", "edges-cap" => "MaxOptimizationEdges",
            "decoded-cap" => "MaxOptimizationDecodedBytes", "encoded-cap" => "MaxOptimizationEncodedBytes",
            "stream-cap" => "MaxOptimizationStreamBytes", "storage-cap" => "MaxOptimizationAccountedStorageBytes",
            "work-cap" => "MaxOptimizationWork", "diagnostics-cap" => "MaxOptimizationDiagnostics",
            "output-cap" => "MaxOutputBytes", "row-cap" => "MaxImageRowBytes", "deadline-cap" => "Deadline", _ => null
        };
        return limit is not null && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == limit;
    }
}
