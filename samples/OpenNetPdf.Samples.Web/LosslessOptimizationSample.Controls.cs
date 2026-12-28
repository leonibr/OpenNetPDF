namespace OpenNetPdf.Samples.Web;

internal static partial class LosslessOptimizationSample
{
    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var builder = Builder();
        // Source acquisition, authentication and import complete outside the expected Save refusal catch.
        bool recompress=control.StartsWith("recompress-",StringComparison.Ordinal);
        var setup = await Populate(builder,recompress?"recompress-asciihex":control.StartsWith("unused-",StringComparison.Ordinal)?control:
            control == "restricted-output" ? control : control == "consent-required" ? "encrypted-consent" : "jpeg-equal", asynchronous, token).ConfigureAwait(false);
        bool profile=control is "unused-inline" or "unused-opaque";
        object before = profile?ResourceProfileFacts(builder,setup.Pages,token):Snapshot(builder, setup.Pages, token);
        var destination = new Destination(asynchronous, control is "destination-open" or "destination-close");
        using var cancelled = new CancellationTokenSource();
        if (control == "pre-cancel") cancelled.Cancel();
        var saveToken = control == "pre-cancel" ? cancelled.Token : token;
        var options = control == "consent-required" ? new PdfSaveOptions { LeaveOpen = false, MaxOutputBytes = OutputLimit, Optimization = new() { DeduplicateResources = true } }
            : Options(true, control);
        object failure;
        try {
            try {
                await Save(builder, destination, options, asynchronous, saveToken).ConfigureAwait(false);
                throw new InvalidOperationException("The selected fixed refusal was not observed.");
            }
            catch (PdfException error) when (Expected(error, control, asynchronous)) {
                failure = new { error.Code, error.Operation, error.FeatureId, error.LimitName,
                    optimizationReason = error.Data["PdfLibrary.OptimizationReason"], securityReason = error.Data["PdfLibrary.SecurityReason"], permission = error.Data["PdfLibrary.Permission"] };
            }
            catch (OperationCanceledException error) when (control == "pre-cancel" && error.CancellationToken == saveToken) {
                failure = new { code = "OperationCanceledException", originalToken = true };
            }
            catch (IOException error) when (control is "destination-open" or "destination-close" && ReferenceEquals(error, destination.Failure)) {
                failure = new { code = "IOException", originalDestinationFailure = true };
            }
            var ownership = new { destination.Closed, destination.AsyncDisposed, destination.AsyncWrites, prefixBytes = destination.Count,
                leaveOpen = options.LeaveOpen };
            object after = profile?ResourceProfileFacts(builder,setup.Pages,token):Snapshot(builder, setup.Pages, token);
            // A normal retry demonstrates save-local rollback, using explicit consent for an eligible encrypted origin.
            object? retry = null;
            if (control != "restricted-output") {
                var next = new Destination(asynchronous);
                try { var report = await Save(builder, next, Options(true), asynchronous, token).ConfigureAwait(false); retry = new { report, bytes = next.Count }; }
                finally { await next.Close(asynchronous).ConfigureAwait(false); next.Clear(); }
            }
            return new { status = recompress?RecompressionStatus:Status, control, asynchronous, setup.Sources, failure, ownership, before, after, retry,
                limitation = "Optimization-specific refusal preflights before output. Parent output/work/cancel/deadline or destination failure may leave a prefix; no atomic stream guarantee." };
        }
        finally { await destination.Close(asynchronous).ConfigureAwait(false); destination.Clear(); }
    }
    private static bool Expected(PdfException error, string control, bool asynchronous)
    {
        if (error.Operation != (asynchronous ? "SaveAsync" : "Save")) return false;
        if (control is "consent-required" or "restricted-output") return error.FeatureId == "PDF-050" && (control == "consent-required"
            ? error.Code == "UnsupportedFeature" && Equals(error.Data["PdfLibrary.SecurityReason"], "CleartextOutputConsentRequired")
            : error.Code == "PermissionDenied" && Equals(error.Data["PdfLibrary.Permission"], "UnrestrictedClearOutput"));
        if (control is "unused-inline" or "unused-opaque") return error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-060"
            && Equals(error.Data["PdfLibrary.OptimizationReason"], "I52-resource-use-profile");
        string? limit = control switch { "objects-cap" => "MaxOptimizationObjects", "compared-cap" => "MaxOptimizationComparedBytes",
            "work-cap" => "MaxOptimizationWork", "storage-cap" => "MaxOptimizationAccountedStorageBytes", "output-cap" => "MaxOutputBytes",
            "unused-decoded-cap" or "recompress-decoded-cap"=>"MaxOptimizationDecodedBytes",
            "unused-stream-cap" or "recompress-stream-cap"=>"MaxOptimizationStreamBytes",
            "recompress-encoded-cap"=>"MaxOptimizationEncodedBytes","unused-edges-cap"=>"MaxOptimizationEdges",_ => null };
        return limit is not null && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == limit;
    }
}
