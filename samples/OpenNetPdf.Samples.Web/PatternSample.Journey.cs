namespace OpenNetPdf.Samples.Web;

internal static partial class PatternSample
{
    private static void JourneySource(PdfDocumentBuilder builder, PdfFont font, PdfImage image, CancellationToken token)
    {
        var first = Page(builder, font, "Pattern copy journey: lexical initial-space resources", token);
        var cell = ColoredCell(builder, font, image, PdfTilingType.ConstantSpacing, token);
        first.SetFillPattern(cell, default, token); Box(first, 30, 490, 250, 200, token);
        var uncolored = UncoloredCell(builder, font, token);
        first.SetFillPattern(uncolored, new decimal[] { .2m, .6m, .8m }, token); Box(first, 320, 490, 250, 200, token);
        first.SetFillGray(0, token); first.DrawText(font, "Cell fonts/images/groups/masks are copied as resource closure", 28, 450, 11, token);
        var function = Ramp(builder, token);
        var axial = builder.AddAxialShading(RgbBounds(), new decimal[] { 20, 0, 220, 160 }, function,
            new() { ExtendStart = true, ExtendEnd = true }, token);
        GradientPair(builder, first, font, axial, 210, "Direct sh and pattern bind to different coordinate spaces", token);
        // End with a pattern fill and zero alpha. Opaque stamps must reset both color and transparency.
        first.SetFillPattern(cell, default, token);
        first.SetTransparency(new() { NonstrokingAlpha = 0, BlendMode = PdfBlendMode.Multiply }, token);

        var second = Page(builder, font, "Native mesh and sampled-function closure", token);
        var sampled = builder.AddSampledFunction(new() { Domain = new decimal[] { 0, 1, 0, 1 },
            Range = new decimal[] { 0, 1, 0, 1, 0, 1 }, Size = new[] { 2, 2 }, Order = 3 },
            new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255 }, token);
        var field = builder.AddFunctionShading(RgbBounds(180, 140), sampled,
            new decimal[] { 0, 1, 0, 1 }, new decimal[] { 180, 0, 0, 140, 0, 0 }, token);
        var fieldPattern = builder.AddShadingPattern(field, new decimal[] { 1, .1m, 0, 1, 32, 520 }, null, token);
        second.SetFillPattern(fieldPattern, default, token); Box(second, 32, 520, 240, 160, token);
        var stitch = builder.AddStitchingFunction(new() { Functions = new[] { function, function },
            Bounds = new decimal[] { .5m }, Encode = new decimal[] { 0, 1, 1, 0 } }, token);
        var radial = builder.AddRadialShading(RgbBounds(), new decimal[] { 120, 80, 0, 120, 80, 110 }, stitch,
            new() { ExtendEnd = true }, token);
        second.SaveGraphicsState(token); second.Transform(1, 0, 0, 1, 320, 520, token);
        second.PaintShading(radial, token); second.RestoreGraphicsState(token);
        // Four small meshes are separate native resource definitions, not page copies or flattened colors.
        byte[] free = [0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 255, 0, 0, 128, 255, 0, 0, 255];
        byte[] lattice = [0, 0, 255, 0, 0, 128, 0, 0, 255, 0, 255, 0, 0, 0, 255,
            0, 255, 255, 255, 0, 128, 255, 0, 255, 255, 255, 255, 255, 0, 255];
        byte[] coons = [0, 0, 0, 0, 85, 0, 170, 0, 255, 85, 255, 170, 255, 255, 255,
            255, 170, 255, 85, 255, 0, 170, 0, 85, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 0];
        byte[] tensor = [0, 0, 0, 0, 85, 0, 170, 0, 255, 85, 255, 170, 255, 255, 255,
            255, 170, 255, 85, 255, 0, 170, 0, 85, 0, 85, 85, 85, 170, 170, 170, 170, 85,
            255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 0];
        var definitions = new[] {
            Mesh(builder, PdfMeshShadingType.FreeFormGouraud, free, null, token),
            Mesh(builder, PdfMeshShadingType.LatticeGouraud, lattice, null, token),
            Mesh(builder, PdfMeshShadingType.CoonsPatch, coons, null, token),
            Mesh(builder, PdfMeshShadingType.TensorProductPatch, tensor, null, token) };
        for (var i = 0; i < definitions.Length; i++)
        {
            second.SaveGraphicsState(token);
            second.Transform(.9m, 0, 0, .9m, i % 2 == 0 ? 32 : 320, i < 2 ? 305 : 95, token);
            second.PaintShading(definitions[i], token); second.RestoreGraphicsState(token);
        }
    }
    private static async Task<Result> Journey(MemoryStream generated, object[] original, bool asynchronous, CancellationToken token)
    {
        using var target = Builder();
        var font = await Font(target, asynchronous, token).ConfigureAwait(false);
        var image = await Image(target, asynchronous, token).ConfigureAwait(false);
        // Existing destination resources make this a resource-name merge, not an empty-owner copy.
        var front = Page(target, font, "Destination owns independently named pattern resources", token);
        var destinationPattern = ColoredCell(target, font, image, PdfTilingType.ConstantSpacingFaster, token);
        front.SetFillPattern(destinationPattern, default, token); Box(front, 32, 350, 530, 300, token);
        var source = await Open(generated, asynchronous, token).ConfigureAwait(false);
        try
        {
            var options = new PdfImportOptions { MaxPagesPerImport = 2, MaxCopiedBytes = 4_194_304,
                MaxClosureObjects = 1024, MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30) };
            for (var pass = 0; pass < 2; pass++)
            {
                if (asynchronous) await target.ImportPagesAsync(source, [0, 1], options, token).ConfigureAwait(false);
                else target.ImportPages(source, [0, 1], options, token);
            }
        }
        finally { await Close(source, asynchronous).ConfigureAwait(false); }
        generated.Dispose(); // owned copied graph must outlive both reader and original stream
        target.AddTextStamp(1, font, "Opaque solid underlay", new()
        { X = 32, Y = 120, FontSize = 15, Layer = PdfStampLayer.Underlay }, token);
        target.AddTextStamp(1, font, "Opaque solid overlay after patterned alpha-zero source", new()
        { X = 32, Y = 80, FontSize = 13, Layer = PdfStampLayer.Overlay, Rotation = 5 }, token);
        target.ResizePage(1, new PdfPageSize(306, 396), PdfPageResizeMode.ScaleContent, token);
        target.SetPageRotation(2, 90, token);
        target.AddPage(new PdfPageSize(100, 100)); target.RemovePage(5, token);
        using var rewritten = Slab();
        await Save(target, rewritten, asynchronous, token).ConfigureAwait(false);
        var reopened = await Open(rewritten, asynchronous, token).ConfigureAwait(false);
        object[] rewrittenPages;
        try { rewrittenPages = await Describe(reopened, asynchronous, token).ConfigureAwait(false); }
        finally { await Close(reopened, asynchronous).ConfigureAwait(false); }
        rewritten.Position = 0; using var revised = Slab();
        var changes = new PdfRevisionChanges { PageRotations = [new(2, 180)], ReplaceDocumentInfo = true,
            DocumentInfo = new() { Title = "Native pattern graph after typed revision", Author = "Ashley Marques" } };
        var optionsRevision = new PdfRevisionSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit,
            MaxChangedObjects = 64, MaxRevisions = 4, MaxAccountedStorageBytes = 67_108_864,
            MaxWorkPerOperation = 20_000_000, Deadline = TimeSpan.FromSeconds(30) };
        var report = asynchronous
            ? await PdfRevisionWriter.SaveAsync(rewritten, revised, changes, OpenOptions(), optionsRevision, token).ConfigureAwait(false)
            : PdfRevisionWriter.Save(rewritten, revised, changes, OpenOptions(), optionsRevision, token);
        var latest = await Open(revised, asynchronous, token).ConfigureAwait(false);
        object[] revisedPages;
        try { revisedPages = await Describe(latest, asynchronous, token).ConfigureAwait(false); }
        finally { await Close(latest, asynchronous).ConfigureAwait(false); }
        token.ThrowIfCancellationRequested(); var bytes = revised.ToArray();
        return new(bytes, new { status = JourneyStatus, recipe = "journey", asynchronous, original, rewrittenPages, revisedPages,
            revision = report, outputBytes = bytes.Length, sourceClosedBeforeSave = true, limits = Limits(),
            note = "Five surviving pages. Source contains every selected native shading type, color models, cell mask/image/font closure and shared functions. Two import transactions merge into an owner with its own patterns. ScaleContent must preserve lexical initial-space binding; a missing scope-preserving implementation must refuse atomically rather than shift matrices. Typed revisions preserve painting resources, not replace content. No correctness, prefix equality or visual oracle is asserted." });
    }
}
