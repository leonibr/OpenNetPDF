namespace OpenNetPdf.Samples.Web;

internal static partial class ColorSample
{
    private static async Task<Result> JourneyIntentConflict(bool asynchronous, CancellationToken token)
    {
        using var authored = JourneyBuilder();
        var sourceFont = await JourneyFont(authored, asynchronous, token).ConfigureAwait(false);
        var sourceColor = await OutputIntentSpace(authored, "pdfx", asynchronous, token).ConfigureAwait(false);
        var page = authored.AddPage(new PdfPageSize(612, 792));
        page.SetFillColor(sourceColor.Space, sourceColor.Components, token);
        page.DrawText(sourceFont, "Source declares synthetic PDF/X intent", 28, 740, 14, token);
        using var generated = Slab(); await Save(authored, generated, asynchronous, token).ConfigureAwait(false);
        using var compatible = JourneyBuilder(); using var conflicting = JourneyBuilder();
        await OutputIntentSpace(conflicting, "pdfe1", asynchronous, token).ConfigureAwait(false);
        var destinationFont = await JourneyFont(conflicting, asynchronous, token).ConfigureAwait(false);
        conflicting.AddPage(new PdfPageSize(612, 792))
            .DrawText(destinationFont, "Existing synthetic PDF/E intent", 28, 740, 14, token);
        using var before = Slab(); await Save(conflicting, before, asynchronous, token).ConfigureAwait(false);
        var beforeImport = await JourneyDescribe(before, asynchronous, token).ConfigureAwait(false);
        var source = await JourneyOpen(generated, asynchronous, token).ConfigureAwait(false);
        object refusal;
        try
        {
            // Empty destination adopts; a second transaction must compare the same ordered semantics.
            await JourneyImport(compatible, source, [0], PdfOutputIntentImportMode.PreserveCompatible, asynchronous, token).ConfigureAwait(false);
            await JourneyImport(compatible, source, [0], PdfOutputIntentImportMode.PreserveCompatible, asynchronous, token).ConfigureAwait(false);
            try
            {
                await JourneyImport(conflicting, source, [0], PdfOutputIntentImportMode.PreserveCompatible, asynchronous, token).ConfigureAwait(false);
                throw new InvalidOperationException("The fixed incompatible output-intent import unexpectedly succeeded.");
            }
            catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-016"
                && error.Operation == (asynchronous ? "ImportPagesAsync" : "ImportPages") && error.LimitName is null)
            { refusal = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
            using var after = Slab(); await Save(conflicting, after, asynchronous, token).ConfigureAwait(false);
            var afterRefusal = await JourneyDescribe(after, asynchronous, token).ConfigureAwait(false);
            // Explicit metadata loss applies only to this transaction; content ICC resources remain required.
            await JourneyImport(conflicting, source, [0], PdfOutputIntentImportMode.Ignore, asynchronous, token).ConfigureAwait(false);
            await Close(source, asynchronous).ConfigureAwait(false); source = null!;
            generated.Dispose();
            using var adopted = Slab(); using var ignored = Slab();
            await Save(compatible, adopted, asynchronous, token).ConfigureAwait(false);
            await Save(conflicting, ignored, asynchronous, token).ConfigureAwait(false);
            var compatiblePages = await JourneyDescribe(adopted, asynchronous, token).ConfigureAwait(false);
            var ignoredPages = await JourneyDescribe(ignored, asynchronous, token).ConfigureAwait(false);
            return new(ignored.ToArray(), new { status = StatusFor("journey"), recipe = "journey", preset = "intent-conflict",
                asynchronous, refusal, beforeImport, afterRefusal, compatiblePages, ignoredPages,
                sourceClosedBeforeSave = true,
                declaredExpectations = "The incompatible default import refuses before changing pages, resources or catalog intents. Explicit Ignore drops the incoming PDF/X catalog declaration only; the existing destination PDF/E declaration and required content ICC spaces remain. Empty-owner adoption and repeated compatible import preserve ordered intent semantics.",
                limitation = "Reported text/count/bytes do not establish atomic native graph equality or inspect catalog intents. Synthetic declarations establish no PDF/X, PDF/E, calibrated-device or print-conformance claim. Verification deferred." });
        }
        finally { if (source is not null) await Close(source, asynchronous).ConfigureAwait(false); }
    }
}
