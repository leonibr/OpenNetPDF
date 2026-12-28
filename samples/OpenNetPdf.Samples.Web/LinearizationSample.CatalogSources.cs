using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class LinearizationSample
{
    private static async Task<Setup> PopulateCatalog(PdfDocumentBuilder builder, string recipe, bool asynchronous, CancellationToken token)
    {
        if (recipe.StartsWith("catalog-native-", StringComparison.Ordinal) || recipe is "catalog-form-domains" or "catalog-ap-domains"
            or "catalog-ap-states" or "catalog-reordered" or "catalog-repeated") {
            byte[] bytes = recipe switch {
                "catalog-native-ap" => await AppearanceRenderSample.Source("native-state-on", asynchronous, token).ConfigureAwait(false),
                "catalog-native-hidden-ap" => await AppearanceRenderSample.Source("native-hidden", asynchronous, token).ConfigureAwait(false),
                "catalog-native-form" => (await FormChoiceFillSample.Run("combo", asynchronous, token).ConfigureAwait(false)).Pdf,
                "catalog-native-attributes" => (await StructureAttributesSample.Run("all-values", asynchronous, token).ConfigureAwait(false)).Pdf,
                "catalog-native-objr" => (await StructureObjectsSample.Run("native-mixed", asynchronous, token).ConfigureAwait(false)).Pdf,
                "catalog-form-domains" => (await StructureStreamsSample.Run("sparse-domains", asynchronous, token).ConfigureAwait(false)).Pdf,
                "catalog-ap-domains" => StructureAppearanceFixtures.Create("all-slots"),
                "catalog-ap-states" => StructureAppearanceFixtures.Create("inactive-states"),
                "catalog-reordered" => (await StructureAssemblySample.Run("reversed", asynchronous, token).ConfigureAwait(false)).Pdf,
                "catalog-repeated" => (await StructureAppearanceSample.Run("repeated-import", asynchronous, token).ConfigureAwait(false)).Pdf,
                "catalog-native-pattern" => TilingRenderSample.Source("nested-image", token),
                "catalog-native-color" => (await ColorSample.Run("output-intents", "ordered-list", asynchronous, token).ConfigureAwait(false)).Pdf,
                "catalog-native-metadata" => (await NavigationSample.Run("xmp", asynchronous, token).ConfigureAwait(false)).Pdf,
                _ => throw new ArgumentOutOfRangeException(nameof(recipe))
            };
            var imported = await ImportCatalog(builder, bytes, asynchronous, token).ConfigureAwait(false);
            return new(imported.Pages, [imported.Facts], null);
        }
        if (recipe == "catalog-authored-resources") return AdvancedResources(builder, token);
        if (recipe == "catalog-icc-metadata") return await IccMetadata(builder, asynchronous, token).ConfigureAwait(false);
        var page = builder.AddPage(new(320, 240));
        page.MoveTo(10, 10, token); page.LineTo(150, 80, token); page.Stroke(token);
        if (recipe is "catalog-attachments" or "catalog-portfolio") {
            foreach (string name in new[] { "notes", "empty" }) {
                byte[] payload = name == "empty" ? [] : Encoding.UTF8.GetBytes("Original bounded linearization attachment.\n");
                var input = new Input(payload, asynchronous);
                try {
                    var options = new PdfAttachmentOptions { LeaveOpen = false, FileName = name + ".txt",
                        Description = "Original teaching bytes", MediaType = "text/plain", CreationDate = "D:20261019090000Z" };
                    if (asynchronous) await builder.AddAttachmentAsync(name, input, options, token).ConfigureAwait(false);
                    else builder.AddAttachment(name, input, options, token);
                }
                finally { try { await input.Close().ConfigureAwait(false); } finally { Array.Clear(payload); } }
            }
            if (recipe == "catalog-portfolio") builder.SetPortfolio(new(PdfPortfolioView.Details, "notes",
                [new("Title", "Member title", PdfPortfolioFieldKind.Text), new("Amount", "Amount", PdfPortfolioFieldKind.Number)],
                [new("Title")], [new("notes", [new("Title", new PdfPortfolioTextValue("Original member")),
                    new("Amount", new PdfPortfolioNumberValue(12.5m))])]), token);
            return new(1, [], null);
        }
        if (recipe == "catalog-navigation") {
            builder.AddPage(new(240, 320));
            builder.SetNamedDestinations([new("chapter", new(1, PdfDestinationKind.Fit))], token);
            builder.SetBookmarks([new("Original chapter", new PdfNamedDestinationTarget("chapter"), [])], token);
            builder.SetPageLinks(0, [new(new(20, 20, 180, 40), new PdfNamedDestinationTarget("chapter"), "Inert local target")], token);
            builder.SetPageLabels([new(0, PdfPageLabelStyle.LowerRoman, "part-", 1), new(1, PdfPageLabelStyle.Decimal, "section-", 4)], token);
            builder.ReorderPages([1, 0], token);
            return new(2, [new { actualReorder = new[] { 1, 0 }, intent = "All navigation targets remain retained; public navigation facts expose remapping." }], null);
        }
        if (recipe == "catalog-optional") {
            builder.SetOptionalContent(new([new("a", "Original layer A", ["View"]), new("b", "Original layer B", ["View"])], [], new("default"), []), token);
            page.BeginOptionalContent("a", token); page.MoveTo(20, 50, token); page.LineTo(140, 100, token); page.Stroke(token); page.EndOptionalContent(token);
            return new(1, [], null);
        }
        var font = await FormAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
        if (recipe == "catalog-authored-form") {
            page.DrawText(font, "Original field and appearances", 20, 210, 12, token);
            builder.SetForm(new([new PdfTextFieldDefinition("entry", new(font, 10)) {
                Value = "Original value", DefaultValue = "Reset value", Widgets = [new(0, new(20, 120, 240, 155))] }]), token);
            builder.RegenerateFormAppearances(new() { Styles = [new("entry") { TextStyle = new(font, 10) }] }, token);
            return new(1, [], () => page.DrawText(font, "Old font after four saves", 20, 185, 10, token));
        }
        if (recipe == "catalog-structure") {
            var root = builder.AddStructureElement(new("Document") { Language = "en", Title = "Original tagged content" }, null, token);
            var paragraph = builder.AddStructureElement(new("P") { ActualText = "Caller supplied paragraph" }, root, token);
            page.BeginStructure(paragraph, token); page.DrawText(font, "Original marked content", 20, 210, 12, token); page.EndStructure(token);
            builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(260, 160, 284, 184)) { Name = "owned-note", Contents = "Independent whole-object note" }, token);
            int annotation = builder.GetAnnotations(0, token).Items.Single().Index;
            var item = builder.AddStructureElement(new("Annot"), root, token); builder.AssociateStructureAnnotation(item, 0, annotation, token);
            return new(1, [], () => { page.BeginStructure(paragraph, token); page.DrawText(font, "Old marked-content handle", 20, 185, 10, token); page.EndStructure(token); });
        }
        throw new ArgumentOutOfRangeException(nameof(recipe));
    }
    private static Setup AdvancedResources(PdfDocumentBuilder builder, CancellationToken token)
    {
        var first = builder.AddPage(new(320, 240)); var second = builder.AddPage(new(320, 240));
        var color = builder.AddCalGray(new() { WhitePoint = new decimal[] { .9642m, 1m, .8249m }, Gamma = 2.2m }, token);
        var samples = new byte[16]; var alpha = new byte[16];
        PdfImage image;
        try {
            for (int i = 0; i < 16; i++) { samples[i] = (byte)(i * 17); alpha[i] = (byte)(255 - i * 8); }
            image = builder.AddSampledImage(samples, new() { Width = 4, Height = 4, ColorSpace = color, Alpha = alpha }, token);
        }
        finally { Array.Clear(samples); Array.Clear(alpha); }
        var function = builder.AddSampledFunction(new() { Size = new[] { 4 }, BitsPerSample = 4, Order = 1,
            Encode = new decimal[] { 0, 3 }, Decode = new decimal[] { 0, 1 } }, new byte[] { 0x05, 0xaf }, token);
        var exponential = builder.AddExponentialFunction(new() { C0 = new decimal[] { 0 }, C1 = new decimal[] { 1 }, Exponent = 2 }, token);
        var stitch = builder.AddStitchingFunction(new() { Functions = new[] { function, exponential }, Bounds = new decimal[] { .5m },
            Encode = new decimal[] { 0, 1, 0, 1 } }, token);
        var shading = builder.AddAxialShading(new() { ColorSpace = PdfPatternColorSpace.DeviceGray, Bounds = new(0, 0, 160, 70) },
            new decimal[] { 0, 0, 160, 0 }, stitch, new() { ExtendEnd = true }, token);
        var shadingPattern = builder.AddShadingPattern(shading, new decimal[] { 1, 0, 0, 1, 0, 0 }, new() { NonstrokingAlpha = .8m }, token);
        var recording = builder.BeginTransparencyGroup(new() { Bounds = new(0, 0, 24, 24), Isolated = true, BlendingColorSpace = PdfBlendingColorSpace.DeviceRgb }, token);
        recording.SetFillRgb(.1m, .5m, .8m, token); recording.MoveTo(0, 0, token); recording.LineTo(24, 0, token);
        recording.LineTo(12, 24, token); recording.ClosePath(token); recording.Fill(PdfFillRule.Nonzero, token);
        var group = recording.Complete(token);
        var cell = builder.BeginTilingPattern(new() { Bounds = new(0, 0, 28, 28), XStep = 32, YStep = 32 }, token);
        cell.DrawTransparencyGroup(group, 1, 0, 0, 1, 2, 2, token); var tile = cell.Complete(token);
        foreach (var page in new[] { first, second }) {
            page.DrawImage(image, 20, 130, 90, 80, token);
            page.SetFillColor(color, new decimal[] { .4m }, token); Box(page, 130, 140, 70, 50, token);
            page.SaveGraphicsState(token); page.SetFillPattern(shadingPattern, default, token); Box(page, 20, 40, 160, 70, token); page.RestoreGraphicsState(token);
            page.SaveGraphicsState(token); page.SetFillPattern(tile, default, token); Box(page, 210, 30, 80, 90, token); page.RestoreGraphicsState(token);
        }
        return new(2, [new { authoredNativeDefinitions = "CalGray sample/alpha, sampled/exponential/stitching functions, shading/pattern, tiling/group; no raster flattening." }],
            () => first.DrawImage(image, 220, 145, 50, 50, token));
    }
    private static void Box(PdfPageBuilder page, decimal x, decimal y, decimal width, decimal height, CancellationToken token)
    {
        page.MoveTo(x, y, token); page.LineTo(x + width, y, token); page.LineTo(x + width, y + height, token);
        page.LineTo(x, y + height, token); page.ClosePath(token); page.Fill(PdfFillRule.Nonzero, token);
    }
    private static async Task<Setup> IccMetadata(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        var source = typeof(LinearizationSample).Assembly.GetManifestResourceStream("sample-color/cmyk-lut16.icc")
            ?? throw new InvalidOperationException("The fixed original ICC profile is missing.");
        var bytes = new byte[8192]; int length = 0; Input? input = null;
        try {
            while (length < bytes.Length) { int n = asynchronous ? await source.ReadAsync(bytes.AsMemory(length), token).ConfigureAwait(false) : source.Read(bytes.AsSpan(length));
                if (n == 0) break; length += n; }
            if (length == bytes.Length) throw new InvalidOperationException("Fixed ICC resource exceeds8KiB.");
            input = new Input(bytes.AsMemory(0, length), asynchronous);
            var profile = asynchronous ? await builder.RegisterIccProfileAsync(input, new() { LeaveOpen = false }, token).ConfigureAwait(false)
                : builder.RegisterIccProfile(input, new() { LeaveOpen = false }, token);
            builder.AddOutputIntent(new() { Profile = profile, OutputConditionIdentifier = "AM original teaching condition",
                Info = "Synthetic ICC profile; no conformance or proofing claim" }, token);
            var color = builder.AddIccBased(profile, builder.GetDeviceColorSpace(PdfDeviceColorSpace.Cmyk, token), cancellationToken: token);
            var page = builder.AddPage(new(320, 240)); page.SetFillColor(color, new decimal[] { .1m, .6m, .2m, .1m }, token); Box(page, 20, 20, 200, 150, token);
            byte[] xmp = Encoding.UTF8.GetBytes("<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"><rdf:Description rdf:about=\"\" xmlns:am=\"urn:am:linearization\" am:label=\"Original metadata\"/></rdf:RDF></x:xmpmeta>");
            try { builder.SetXmpMetadata(xmp, token); } finally { Array.Clear(xmp); }
            builder.SetDocumentInfo(new() { Title = "Owned ICC and XMP sample", Author = "Ashley Marques" }, token);
            return new(1, [new { resource = "sample-color/cmyk-lut16.icc", sourceBytes = length, input.Closed, input.AsyncReads, input.AsyncDisposed }], null);
        }
        finally {
            try { if (input is not null) await input.Close().ConfigureAwait(false); }
            finally { Array.Clear(bytes); if (asynchronous) await source.DisposeAsync().ConfigureAwait(false); else source.Dispose(); }
        }
    }
    private static async Task<(int Pages, object Facts)> ImportCatalog(PdfDocumentBuilder builder, byte[] bytes, bool asynchronous, CancellationToken token)
    {
        if (bytes.Length > CatalogSourceLimit) { Array.Clear(bytes); throw new InvalidOperationException("Fixed catalog source exceeds1MiB."); }
        var input = new Input(bytes, asynchronous); PdfDocument? document = null; Exception? primary = null;
        try {
            document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false) : PdfDocument.Open(input, OpenOptions(), token);
            int pages = document.PageCount; var selected = Enumerable.Range(0, pages).ToArray();
            var options = new PdfImportOptions { MaxPagesPerImport = 6, MaxClosureObjects = 4096, MaxCopiedBytes = CatalogSourceLimit,
                MaxReferenceDepth = 64, Deadline = TimeSpan.FromSeconds(60) };
            var navigation = new PdfNavigationImportOptions { DestinationNamePrefix = "catalog/" };
            if (asynchronous) await builder.ImportPagesWithNavigationAsync(document, selected, navigation, options, token).ConfigureAwait(false);
            else builder.ImportPagesWithNavigation(document, selected, navigation, options, token);
            var transferred = await TransferDocumentCatalog(builder, document, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); document = null;
            return (pages, new { pages, selectedPages = selected, sourceBytes = bytes.Length, transferred, input.Closed, input.AsyncReads, input.AsyncDisposed });
        }
        catch (Exception error) { primary = error; throw; }
        finally {
            try { if (document is not null) {
                try { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
                catch (Exception) when (primary is not null) { primary.Data["PdfLibrary.SampleCleanupFailed"] = true; }
            } }
            finally { try { await input.Close().ConfigureAwait(false); } finally { Array.Clear(bytes); } }
        }
    }
}
