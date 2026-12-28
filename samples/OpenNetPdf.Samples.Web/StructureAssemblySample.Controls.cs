namespace OpenNetPdf.Samples.Web;

internal static partial class StructureAssemblySample
{
    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(240)); token = deadline.Token;
        using var builder = Builder(control); object? diagnostic = null;
        if (control == "retired-group") {
            var first = builder.AddPage(PdfPageSize.Letter); var remaining = builder.AddPage(PdfPageSize.Letter);
            var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
            var element = builder.AddStructureElement(new("P"), root, token);
            var recording = builder.BeginTransparencyGroup(new() { Bounds = new(0, 0, 100, 100) }, token);
            recording.BeginStructure(element, 0, token); recording.MoveTo(10, 10, token); recording.LineTo(90, 90, token);
            recording.Stroke(token); recording.EndStructure(token); var group = recording.Complete(token);
            first.DrawTransparencyGroup(group, 1, 0, 0, 1, 30, 500, token);
            builder.RemovePage(0, PdfStructurePageRemovalMode.ProjectRemainingPages, cancellationToken: token);
            var before = Snapshot(builder, 1, token);
            try { remaining.DrawTransparencyGroup(group, 1, 0, 0, 1, 30, 500, token); }
            catch (InvalidOperationException error) when (error.GetType() == typeof(InvalidOperationException)) {
                diagnostic = new { exception = error.GetType().Name, operation = "DrawTransparencyGroup" };
            }
            if (diagnostic is null) throw new InvalidOperationException("The retired group control unexpectedly succeeded.");
            return new { status = "Implemented — verification deferred", control, asynchronous, diagnostic, before, after = Snapshot(builder, 1, token) };
        }

        if (control is "navigation-refuse-target" or "navigation-drop-locked") {
            using var nativeInput = new MemoryStream(StructureAppearanceFixtures.Create("link", linkToOtherPage: true,
                linkLocked: control == "navigation-drop-locked"), false);
            var native = await Open(nativeInput, asynchronous, token).ConfigureAwait(false);
            try { await Import(builder, native, [0, 1], asynchronous, token).ConfigureAwait(false); }
            finally { await ContentInventorySample.Close(native, asynchronous).ConfigureAwait(false); }
            nativeInput.Dispose();
            var retained = builder.GetStructure(token); var before = Snapshot(builder, 2, token);
            try {
                if (control == "navigation-drop-locked") builder.RemovePage(1, PdfStructurePageRemovalMode.ProjectRemainingPages,
                    new PdfNavigationRemovalOptions { MissingTargets = PdfNavigationMissingTargetPolicy.DropReferences }, token);
                else builder.RemovePage(1, PdfStructurePageRemovalMode.ProjectRemainingPages, cancellationToken: token);
            }
            catch (InvalidOperationException error) when (control == "navigation-drop-locked" && error.GetType() == typeof(InvalidOperationException)) {
                diagnostic = new { exception = error.GetType().Name, operation = "RemovePage" };
            }
            catch (PdfException error) when (control == "navigation-refuse-target" && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-022"
                && error.Operation == "RemovePage" && error.LimitName is null) {
                diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName };
            }
            if (diagnostic is null) throw new InvalidOperationException("The default navigation-target control unexpectedly succeeded.");
            return new { status = "Implemented — verification deferred", control, asynchronous, diagnostic,
                before, after = Snapshot(builder, 2, token), oldSnapshotAfterFailure = Project(retained),
                qualification = "Projection does not bypass the selected navigation policy or surviving-Link locks. Valid source/import/closure precedes the narrow catch; no rollback assertion ran." };
        }

        bool seeded = control is "existing-id" or "language-conflict" or "mark-conflict" or "role-conflict" or "default-page-removal";
        int destinationPages = 0;
        if (seeded) {
            using var baselineInput = new MemoryStream(Native(control == "existing-id" ? "id" : "plain"), false);
            var baseline = await Open(baselineInput, asynchronous, token).ConfigureAwait(false);
            try {
                int[] selected = control == "default-page-removal" ? [0, 1, 2] : [0];
                await Import(builder, baseline, selected, asynchronous, token, prefix: "baseline").ConfigureAwait(false);
                destinationPages = selected.Length;
            }
            finally { await ContentInventorySample.Close(baseline, asynchronous).ConfigureAwait(false); }
        }
        var oldSnapshot = builder.GetStructure(token); var beforeMutation = Snapshot(builder, destinationPages, token);
        string variant = control switch {
            "existing-id" or "repeated-id" => "id", "language-conflict" => "language",
            "mark-conflict" => "mark", "role-conflict" => "role", _ => "plain"
        };
        using var input = new MemoryStream(Native(variant), false);
        var source = await Open(input, asynchronous, token).ConfigureAwait(false);
        string operation = control == "default-page-removal" ? "RemovePage" : asynchronous ? "ImportPagesAsync" : "ImportPages";
        string? limit = control switch { "elements-cap" => "MaxStructureElements", "inverse-cap" => "MaxStructureParentTreeEntries", _ => null };
        string? boundary = control switch {
            "default-component-cut" or "default-unequal-repeat" => "I46-structure-component-cut",
            "repeated-id" or "existing-id" => "I46-structure-id-collision",
            "language-conflict" => "I46-structure-language-merge", "mark-conflict" => "I46-structure-mark-info-merge",
            "role-conflict" => "I46-structure-role-map-merge", "default-page-removal" => "I46-structure-page-removal", _ => null
        };
        try {
            // Source acquisition and every valid destination baseline are outside the mutation catch.
            try {
                if (control == "default-page-removal") builder.RemovePage(0, token);
                else {
                    int[] selection = control switch { "default-unequal-repeat" => [1, 0, 1], "repeated-id" => [0, 0], _ => [0] };
                    await Import(builder, source, selection, asynchronous, token,
                        project: control is not ("default-component-cut" or "default-unequal-repeat")).ConfigureAwait(false);
                }
            }
            catch (PdfException error) when (error.Operation == operation
                && error.Code == (limit is null ? "UnsupportedFeature" : "ResourceLimitExceeded")
                && error.FeatureId == (limit is null ? "PDF-055" : "PDF-080") && error.LimitName == limit
                && (boundary is null || error.Data["PdfLibrary.UnsupportedBoundary"] as string == boundary)) {
                diagnostic = new { error.Code, error.Operation, error.FeatureId, error.LimitName, boundary };
            }
        }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
        if (diagnostic is null) throw new InvalidOperationException("The structure assembly control unexpectedly succeeded.");
        return new {
            status = "Implemented — verification deferred", control, asynchronous, diagnostic, before = beforeMutation,
            after = Snapshot(builder, destinationPages, token), oldSnapshotAfterFailure = Project(oldSnapshot),
            qualification = "Fixed setup lies outside the narrow catch. These are observations rather than rollback assertions; no checks or handlers have run."
        };
    }
}
