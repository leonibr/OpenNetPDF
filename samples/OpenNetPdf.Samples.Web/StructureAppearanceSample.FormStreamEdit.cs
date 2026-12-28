namespace OpenNetPdf.Samples.Web;

internal static partial class StructureAppearanceSample
{
    private static async Task<Result> RunGeneratedLinkFormStreamEdit(bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        using var importedOutput = ContentInventorySample.Slab();
        object before, afterSameCount, afterGrowth, afterTrailingShrink, imported;
        string associatedRemovalRefusal = "not observed";
        using (var builder = Builder())
        {
            var page = builder.AddPage(PdfPageSize.Letter);
            var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
            var formContent = builder.AddStructureElement(new("P") { Title = "Tagged ordinary Form content" }, document, token);
            var recording = builder.BeginTransparencyGroup(new() { Bounds = new(0, 0, 80, 50) }, token);
            recording.BeginStructure(formContent, 0, token);
            recording.MoveTo(0, 0, token); recording.LineTo(80, 0, token); recording.LineTo(80, 50, token);
            recording.Stroke(token); recording.EndStructure(token);
            var form = recording.Complete(token);
            page.DrawTransparencyGroup(form, 1, 0, 0, 1, 24, 320, token);

            int firstIndex = builder.AddAnnotation(0, new PdfLinkAnnotationDefinition(
                new PdfLinkAnnotation(new(60, 540, 360, 590), new PdfUriTarget("https://example.org/first"), "First retained Link")), token);
            int secondIndex = builder.AddAnnotation(0, new PdfLinkAnnotationDefinition(
                new PdfLinkAnnotation(new(60, 470, 360, 520), new PdfUriTarget("https://example.org/second"), "Second retained Link")), token);
            var firstElement = builder.AddStructureElement(new("Link"), document, token);
            var secondElement = builder.AddStructureElement(new("Link"), document, token);
            builder.AssociateStructureAnnotation(firstElement, 0, firstIndex, token);
            builder.AssociateStructureLinkNormalAppearance(firstElement, 0, firstIndex, token);
            builder.AssociateStructureAnnotation(secondElement, 0, secondIndex, token);
            builder.AssociateStructureLinkNormalAppearance(secondElement, 0, secondIndex, token);
            before = Snapshot(builder, 1, token);

            builder.SetPageLinks(0,
            [
                new PdfLinkAnnotation(new(60, 540, 360, 590), new PdfUriTarget("https://example.org/replaced-first"), "First Link replacement"),
                new PdfLinkAnnotation(new(60, 470, 360, 520), new PdfUriTarget("https://example.org/replaced-second"), "Second Link replacement")
            ], token);
            afterSameCount = Snapshot(builder, 1, token);

            builder.SetPageLinks(0,
            [
                new PdfLinkAnnotation(new(60, 540, 360, 590), new PdfUriTarget("https://example.org/grown-first"), "First Link retained"),
                new PdfLinkAnnotation(new(60, 470, 360, 520), new PdfUriTarget("https://example.org/grown-second"), "Second Link retained"),
                new PdfLinkAnnotation(new(380, 540, 560, 590), new PdfUriTarget("https://example.org/unassociated"), "Unassociated trailing Link")
            ], token);
            afterGrowth = Snapshot(builder, 1, token);

            builder.SetPageLinks(0,
            [
                new PdfLinkAnnotation(new(60, 540, 360, 590), new PdfUriTarget("https://example.org/shrunk-first"), "First Link retained"),
                new PdfLinkAnnotation(new(60, 470, 360, 520), new PdfUriTarget("https://example.org/shrunk-second"), "Second Link retained")
            ], token);
            afterTrailingShrink = Snapshot(builder, 1, token);

            try
            {
                builder.SetPageLinks(0,
                    [new PdfLinkAnnotation(new(60, 540, 360, 590), new PdfUriTarget("https://example.org/held"), "Would drop an associated Link")], token);
            }
            catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-043")
            { associatedRemovalRefusal = error.Code; }
            if (associatedRemovalRefusal == "not observed")
                throw new InvalidOperationException("SetPageLinks unexpectedly removed a retained tagged Link.");

            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }

        var reopened = await Reopen(output, asynchronous, token).ConfigureAwait(false);
        var repeatedReopened = await Reopen(repeated, asynchronous, token).ConfigureAwait(false);
        using (var destination = Builder())
        {
            var source = await Open(output, asynchronous, token).ConfigureAwait(false);
            try { await Import(destination, source, [0], asynchronous, token).ConfigureAwait(false); }
            finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
            imported = Snapshot(destination, 1, token);
            await ContentInventorySample.Save(destination, importedOutput, asynchronous, token).ConfigureAwait(false);
        }
        var reopenedImport = await Reopen(importedOutput, asynchronous, token).ConfigureAwait(false);
        return new(importedOutput.ToArray(), new
        {
            status = "Implemented — verification deferred", recipe = "generated-link-form-stream-edit", asynchronous,
            before, afterSameCount, afterGrowth, afterTrailingShrink, reopened, repeatedReopened, imported, reopenedImport,
            repeatedSaveBytes = repeated.Length, importedSaveBytes = importedOutput.Length,
            refusals = new { droppingAssociatedLink = associatedRemovalRefusal },
            note = "SetPageLinks retains generated Link OBJRs and appearance MCRs while leaving an unrelated tagged ordinary Form XObject MCR and inverse unchanged. The supported retained-prefix rules still forbid shifting or removing an associated Link. Sync/async save, repeated save, source-closed import and reopen snapshots report the relationships; observations do not validate rendering, accessibility or PDF/UA conformance."
        });
    }
}
