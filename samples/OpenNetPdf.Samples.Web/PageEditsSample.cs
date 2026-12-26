namespace OpenNetPdf.Samples.Web;

// Public API recipes; implementation is authored and verification remains deferred.
internal static class PageEditsSample
{
    internal const int OutputLimit = 1_048_576;
    internal static readonly string[] Presets = ["reorder", "remove", "insert", "rotate", "crop", "clear-crop",
        "box-resize", "scale-resize", "fractional-scale", "image-scale", "repeat-scale", "imported-geometry"];
    internal static bool IsPreset(string preset) => Array.IndexOf(Presets, preset) >= 0;
    private sealed record Resources(PdfFont Font, PdfImage Image, PdfPageBuilder A, PdfPageBuilder B, PdfPageBuilder C);
    private sealed record PageDescription(int Index, PdfPageBox MediaBox, PdfPageBox CropBox, int Rotation,
        PdfPageBox BleedBox, PdfPageBox TrimBox, PdfPageBox ArtBox, string Text);

    private static PdfDocumentBuilder Builder(int maxPages = 8) => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = maxPages, MaxFonts = 1, MaxImages = 1, MaxIndirectObjects = 128,
        MaxContentCommandsPerPage = 256, MaxGraphicsStateDepth = 16,
        MaxContentBytesPerStream = OutputLimit, MaxLifetimeContentBytes = 8_388_608,
        MaxTextCodeUnitsPerRun = 1024, MaxLifetimeTextCodeUnits = 8192,
        MaxLifetimeImageDecodedBytes = 65_536, MaxAccountedStorageBytes = 33_554_432,
        MaxWorkPerOperation = 4_000_000, MaxLifetimeWork = 100_000_000, Deadline = TimeSpan.FromSeconds(30)
    });
    private static PdfSaveOptions SaveOptions() => new()
    {
        LeaveOpen = true, MaxOutputBytes = OutputLimit, ImageCompression = PdfContentCompression.None,
        ContentCompression = PdfContentCompression.None, Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = OutputLimit, MaxPages = 8, MaxIndirectObjects = 128,
        MaxDirectNesting = 32, MaxReferenceTraversalDepth = 32, MaxCollectionEntries = 4096,
        MaxTokenBytes = 4096, MaxContentOperatorsPerPage = 1024, MaxGraphicsStateDepth = 32,
        MaxContentBytesPerStream = OutputLimit, MaxLifetimeContentBytes = 8_388_608,
        MaxImageResources = 1, MaxImageMaskResources = 1, MaxImageEncodedBytes = 65_536,
        MaxImageDimension = 64, MaxImagePixels = 4096, MaxImageDecodedBytes = 16_384,
        MaxAccountedStorageBytes = 33_554_432, MaxWorkPerOperation = 4_000_000,
        MaxLifetimeWork = 100_000_000, Deadline = TimeSpan.FromSeconds(30)
    };

    private static async Task<Resources> Populate(PdfDocumentBuilder builder, PdfFontEmbeddingMode mode, CancellationToken token)
    {
        await using var fontSource = typeof(PageEditsSample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
            ?? throw new InvalidOperationException("The fixed licensed sample font is missing.");
        var font = await builder.EmbedTrueTypeFontAsync(fontSource, new PdfFontOptions
        {
            LeaveOpen = true, MaxInputBytes = 65_536, MaxTables = 32, MaxGlyphs = 512,
            EmbeddingMode = mode, MaxSubsetBytes = 65_536, MaxSubsetDepth = 64, MaxSubsetEdges = 4096
        }, token).ConfigureAwait(false);
        await using var imageSource = typeof(PageEditsSample).Assembly.GetManifestResourceStream("sample-png/rgba.png")
            ?? throw new InvalidOperationException("The fixed original PNG card is missing.");
        var image = await builder.AddPngAsync(imageSource, new PdfPngOptions
        {
            LeaveOpen = true, MaxInputBytes = 65_536, MaxDimension = 64, MaxPixels = 4096,
            MaxChunks = 64, MaxDecodedBytes = 16_384, MaxInflatedBytes = 32_768
        }, token).ConfigureAwait(false);
        var a = builder.AddPage(new PdfPageSize(612, 792));
        var b = builder.AddPage(new PdfPageSize(420, 595));
        var c = builder.AddPage(new PdfPageSize(300, 300));
        a.DrawText(font, "Page A - this text remains after cropping.", 40, 700, 12, token);
        b.DrawText(font, "Page B", 40, 500, 12, token);
        c.DrawText(font, "Page C", 40, 240, 12, token);
        b.DrawImage(image, 40, 300, 128, 64, token);
        a.MoveTo(40, 40, token); a.LineTo(240, 40, token); a.LineTo(240, 200, token);
        a.ClosePath(token); a.Stroke(token);
        token.ThrowIfCancellationRequested(); return new(font, image, a, b, c);
    }

    private static void Edit(PdfDocumentBuilder builder, Resources resources, string preset, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        switch (preset)
        {
            case "reorder":
                builder.ReorderPages(new[] { 2, 0, 1 }, token);
                resources.A.DrawText(resources.Font, "Stable A after reorder", 40, 660, 12, token); break;
            case "remove":
                builder.RemovePage(1, token);
                resources.C.DrawText(resources.Font, "Stable C after removal", 40, 200, 12, token); break;
            case "insert":
                var inserted = builder.InsertPage(1, new PdfPageSize(240, 320), token);
                inserted.DrawText(resources.Font, "Inserted page", 24, 260, 12, token);
                inserted.DrawImage(resources.Image, 24, 120, 128, 64, token);
                resources.B.DrawText(resources.Font, "Stable B after insertion", 40, 460, 12, token); break;
            case "rotate": builder.SetPageRotation(0, -450, token); break;
            case "crop": builder.SetPageCropBox(0, new PdfPageBox(24, 24, 300, 400), token); break;
            case "clear-crop":
                builder.SetPageCropBox(0, new PdfPageBox(24, 24, 300, 400), token);
                builder.SetPageCropBox(0, null, token); break;
            case "box-resize": builder.ResizePage(0, new PdfPageSize(306, 396), PdfPageResizeMode.BoxOnly, token); break;
            case "scale-resize": builder.ResizePage(0, new PdfPageSize(306, 396), PdfPageResizeMode.ScaleContent, token); break;
            case "fractional-scale": builder.ResizePage(0, new PdfPageSize(200, 264), PdfPageResizeMode.ScaleContent, token); break;
            case "image-scale": builder.ResizePage(1, new PdfPageSize(210, 297.5), PdfPageResizeMode.ScaleContent, token); break;
            case "repeat-scale":
                builder.ResizePage(0, new PdfPageSize(306, 396), PdfPageResizeMode.ScaleContent, token);
                builder.ResizePage(0, new PdfPageSize(612, 792), PdfPageResizeMode.ScaleContent, token); break;
            case "imported-geometry":
                using (var source = PageImportSample.OpenGeometrySource())
                using (var document = PdfDocument.Open(source, OpenOptions(), token))
                    builder.ImportPages(document, new[] { 2 }, new PdfImportOptions
                    {
                        MaxPagesPerImport = 1, MaxCopiedBytes = 65_536, MaxClosureObjects = 32,
                        MaxReferenceDepth = 16, Deadline = TimeSpan.FromSeconds(30)
                    }, token);
                builder.ResizePage(3, new PdfPageSize(601, 150.3125), PdfPageResizeMode.ScaleContent, token); break;
            default: throw new ArgumentOutOfRangeException(nameof(preset));
        }
        token.ThrowIfCancellationRequested();
    }

    internal static async Task<byte[]> Download(string preset, PdfFontEmbeddingMode mode, bool asynchronous, CancellationToken token)
    {
        if (!IsPreset(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        byte[] response;
        await using (var output = new MemoryStream(new byte[OutputLimit], writable: true))
        {
            output.SetLength(0);
            await using (var builder = Builder())
            {
                var resources = await Populate(builder, mode, token).ConfigureAwait(false);
                Edit(builder, resources, preset, token);
                if (asynchronous) await builder.SaveAsync(output, SaveOptions(), token).ConfigureAwait(false);
                else builder.Save(output, SaveOptions(), token);
            }
            token.ThrowIfCancellationRequested(); response = output.ToArray();
        }
        token.ThrowIfCancellationRequested(); return response;
    }

    private static PageDescription[] Snapshot(PdfDocumentBuilder builder, CancellationToken token)
    {
        using var output = new MemoryStream(new byte[OutputLimit], writable: true);
        output.SetLength(0); builder.Save(output, SaveOptions(), token); output.Position = 0;
        using var document = PdfDocument.Open(output, OpenOptions(), token);
        var pages = new PageDescription[document.PageCount];
        for (var i = 0; i < pages.Length; i++)
        {
            token.ThrowIfCancellationRequested(); var info = document.GetPageInfo(i, token);
            var text = document.GetPageText(i, new PdfTextExtractionOptions { MaxTextCodeUnits = 1024, MaxGlyphs = 1024 }, token);
            pages[i] = new(i, info.MediaBox, info.CropBox, info.Rotation, info.BleedBox, info.TrimBox, info.ArtBox, text.Text);
        }
        token.ThrowIfCancellationRequested(); return pages;
    }

    internal static async Task<object> Describe(string preset, PdfFontEmbeddingMode mode, CancellationToken token)
    {
        if (!IsPreset(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        await using var builder = Builder();
        var resources = await Populate(builder, mode, token).ConfigureAwait(false);
        var before = Snapshot(builder, token);
        Edit(builder, resources, preset, token);
        var after = Snapshot(builder, token);
        token.ThrowIfCancellationRequested();
        return new { verification = "deferred", preset, embedding = mode.ToString(), before, after,
            declaredScaleMatrix = preset is "scale-resize" or "image-scale" ? new[] { .5, 0, 0, .5, 0, 0 }
                : preset == "imported-geometry" ? new[] { 2, 0, 0, .5, -.125, .125 } : null,
            note = "Runtime reader metadata/text only, not rendering, serialized-resource counting or redaction proof. Declared matrix is a worked recipe, not a parsed observation." };
    }

    internal static async Task RemovedHandle(CancellationToken token)
    {
        await using var builder = Builder();
        var resources = await Populate(builder, PdfFontEmbeddingMode.Full, token).ConfigureAwait(false);
        builder.RemovePage(1, token);
        var refused = false;
        // Only this known removed handle is exercised, outside any other owner operation.
        try { resources.B.DrawText(resources.Font, "Removed page", 40, 40, 12, token); }
        catch (InvalidOperationException) { refused = true; }
        token.ThrowIfCancellationRequested();
        if (!refused) throw new InvalidOperationException("The removed-handle recipe unexpectedly allowed drawing.");
        // The registration stays reusable after its former page's removal.
        resources.A.DrawImage(resources.Image, 40, 300, 128, 64, token);
    }

    internal static async Task LastPage(CancellationToken token)
    {
        await using var builder = Builder();
        _ = await Populate(builder, PdfFontEmbeddingMode.Full, token).ConfigureAwait(false);
        builder.RemovePage(2, token); builder.RemovePage(1, token); builder.RemovePage(0, token);
        await using var output = new MemoryStream(new byte[OutputLimit], writable: true);
        output.SetLength(0); await builder.SaveAsync(output, SaveOptions(), token).ConfigureAwait(false);
    }

    internal static async Task PageLimit(CancellationToken token)
    {
        await using var builder = Builder(maxPages: 3);
        _ = await Populate(builder, PdfFontEmbeddingMode.Full, token).ConfigureAwait(false);
        builder.InsertPage(1, new PdfPageSize(240, 320), token);
    }
}
