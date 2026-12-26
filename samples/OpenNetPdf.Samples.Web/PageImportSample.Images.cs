namespace OpenNetPdf.Samples.Web;

internal static partial class PageImportSample
{
    private const int ImageSourceLimit = 262_144, ImageOutputLimit = 1_048_576;
    internal static readonly string[] ImagePresets = ["jpeg-gray", "jpeg-rgb", "png-gray", "png-rgb", "png-indexed",
        "png-gray-alpha", "png-rgba", "png-gray-trns", "png-rgb-trns", "png-indexed-trns", "png-indexed-empty-trns",
        "png-mixed-filters", "png-split-idat", "png-gray-paeth", "reuse", "mixed"];
    internal static bool IsImagePreset(string preset) => Array.IndexOf(ImagePresets, preset) >= 0;
    private sealed record ImportImageResources(PdfFont Font, PdfImage Primary, PdfImage? Secondary);

    private static PdfDocumentBuilder ImageBuilder(int maxImages = 4, long decoded = 131_072) => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 4, MaxFonts = 4, MaxImages = maxImages, MaxIndirectObjects = 128,
        MaxContentCommandsPerPage = 256, MaxGraphicsStateDepth = 16,
        MaxContentBytesPerStream = 131_072, MaxLifetimeContentBytes = 4_194_304,
        MaxTextCodeUnitsPerRun = 1024, MaxLifetimeTextCodeUnits = 8192,
        MaxLifetimeImageDecodedBytes = decoded, MaxAccountedStorageBytes = 67_108_864,
        MaxWorkPerOperation = 32_000_000, MaxLifetimeWork = 128_000_000, Deadline = TimeSpan.FromSeconds(30)
    });
    private static PdfOpenOptions ImageOpenOptions(long inputLimit = ImageSourceLimit,
        IPdfAsyncScratchFactory? scratchFactory = null, long scratchLimit = 65_536) => new()
    {
        LeaveOpen = true, MaxInputBytes = inputLimit, MaxPages = 4, MaxIndirectObjects = 128,
        AsyncScratchFactory = scratchFactory, MaxScratchBytes = scratchLimit,
        MaxDirectNesting = 32, MaxReferenceTraversalDepth = 32, MaxCollectionEntries = 4096,
        MaxTokenBytes = 4096, MaxContentOperatorsPerPage = 1024, MaxGraphicsStateDepth = 16,
        MaxContentBytesPerStream = 131_072, MaxLifetimeContentBytes = 4_194_304,
        MaxImageResources = 4, MaxImageMaskResources = 4, MaxImageEncodedBytes = 65_536,
        MaxImageDimension = 64, MaxImagePixels = 4096, MaxImageDecodedBytes = 16_384,
        MaxFilterChainLength = 4, MaxPredictorRowBytes = 65_536,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 32_000_000,
        MaxLifetimeWork = 128_000_000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfSaveOptions ImageSaveOptions(bool compressed, int limit) => new()
    {
        LeaveOpen = true, MaxOutputBytes = limit,
        ContentCompression = compressed ? PdfContentCompression.Flate : PdfContentCompression.None,
        ImageCompression = compressed ? PdfContentCompression.Flate : PdfContentCompression.None,
        Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfImportOptions ImageImportOptions() => new()
    {
        MaxPagesPerImport = 3, MaxCopiedBytes = ImageOutputLimit, MaxClosureObjects = 128,
        MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30)
    };
    private static Stream ImageAsset(string name) => typeof(PageImportSample).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidOperationException("A fixed image-import sample resource is missing.");

    private static async Task<ImportImageResources> ImportImageResourcesFor(PdfDocumentBuilder builder,
        string preset, PdfFontEmbeddingMode mode, CancellationToken token)
    {
        await using var fontSource = ImageAsset("sample-abeezee.ttf");
        var font = await builder.EmbedTrueTypeFontAsync(fontSource, new PdfFontOptions
        {
            LeaveOpen = true, MaxInputBytes = 65_536, MaxTables = 32, MaxGlyphs = 512,
            EmbeddingMode = mode, MaxSubsetBytes = 65_536, MaxSubsetDepth = 64, MaxSubsetEdges = 4096
        }, token).ConfigureAwait(false);
        PdfImage primary;
        PdfImage? secondary = null;
        if (preset.StartsWith("jpeg-", StringComparison.Ordinal))
        {
            await using var input = ImageAsset(preset == "jpeg-gray" ? "sample-jpeg-gray.jpg" : "sample-jpeg-rgb.jpg");
            primary = await builder.AddJpegAsync(input, ImportJpegOptions(), token).ConfigureAwait(false);
        }
        else
        {
            var card = preset is "mixed" or "reuse" ? "rgba" : preset[4..];
            await using var input = ImageAsset("sample-png/" + card + ".png");
            primary = await builder.AddPngAsync(input, new PdfPngOptions
            {
                LeaveOpen = true, MaxInputBytes = 65_536, MaxDimension = 64, MaxPixels = 4096,
                MaxChunks = 64, MaxDecodedBytes = 16_384, MaxInflatedBytes = 32_768
            }, token).ConfigureAwait(false);
            if (preset == "mixed")
            {
                await using var jpeg = ImageAsset("sample-jpeg-rgb.jpg");
                secondary = await builder.AddJpegAsync(jpeg, ImportJpegOptions(), token).ConfigureAwait(false);
            }
        }
        return new(font, primary, secondary);
    }
    private static PdfJpegOptions ImportJpegOptions() => new()
    { LeaveOpen = true, MaxInputBytes = 65_536, MaxDimension = 64, MaxPixels = 4096, MaxMarkers = 1024 };

    private static async Task<MemoryStream> ImageSource(string preset, PdfFontEmbeddingMode mode,
        bool compressed, CancellationToken token)
    {
        if (!IsImagePreset(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        var stream = new MemoryStream(new byte[ImageSourceLimit], writable: true);
        try
        {
            stream.SetLength(0);
            await using (var builder = ImageBuilder())
            {
                var resources = await ImportImageResourcesFor(builder, preset, mode, token).ConfigureAwait(false);
                for (var i = 0; i < 3; i++)
                {
                    token.ThrowIfCancellationRequested();
                    var page = builder.AddPage(new PdfPageSize(612, 792));
                    page.DrawText(resources.Font, i == 0 ? "Image page A" : i == 1 ? "Image page B" : "Image page C", 40, 700, 12, token);
                    var image = i == 1 && resources.Secondary is not null ? resources.Secondary : resources.Primary;
                    page.DrawImage(image, 40, 350, image.PixelWidth == 64 ? 128 : 256, 128, token);
                    if (preset == "reuse") page.DrawImage(resources.Primary, 330, 350, 128, 64, token);
                    if (i == 2 && resources.Secondary is not null) page.DrawImage(resources.Secondary, 330, 350, 128, 128, token);
                    page.MoveTo(40, 100, token); page.LineTo(120, 100, token); page.LineTo(120, 180, token);
                    page.ClosePath(token); page.Stroke(token);
                }
                builder.Save(stream, ImageSaveOptions(compressed, ImageSourceLimit), token);
            }
            token.ThrowIfCancellationRequested(); stream.Position = 0; return stream;
        }
        catch { await stream.DisposeAsync().ConfigureAwait(false); throw; }
    }

    private static void CopyImageSelection(PdfDocumentBuilder destination, Stream source, int[] selection, CancellationToken token)
    {
        using var document = PdfDocument.Open(source, ImageOpenOptions(), token);
        destination.ImportPages(document, selection, ImageImportOptions(), token);
    }

    internal static async Task<byte[]> ImageDownload(string preset, PdfFontEmbeddingMode mode,
        bool split, bool duplicate, bool combine, bool asyncSave, bool compressed, CancellationToken token)
    {
        if (!IsImagePreset(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        byte[] response;
        await using (var destination = ImageBuilder())
        {
            await using (var source = await ImageSource(combine ? "mixed" : preset, mode, compressed, token).ConfigureAwait(false))
                CopyImageSelection(destination, source, combine ? [2] : split ? [1] : duplicate ? [1, 1, 0] : [2, 0, 1], token);
            if (combine)
            {
                await using (var source = await ImageSource("png-rgba", mode, compressed, token).ConfigureAwait(false))
                    CopyImageSelection(destination, source, [1], token);
                var own = await ImportImageResourcesFor(destination, "png-rgba", mode, token).ConfigureAwait(false);
                var page = destination.AddPage(new PdfPageSize(612, 792));
                page.DrawText(own.Font, "Authored page after independent image imports", 40, 700, 12, token);
                page.DrawImage(own.Primary, 40, 350, 256, 128, token);
            }
            // All source readers/streams have ended before destination Save.
            await using var output = new MemoryStream(new byte[ImageOutputLimit], writable: true);
            output.SetLength(0);
            if (asyncSave) await destination.SaveAsync(output, ImageSaveOptions(compressed, ImageOutputLimit), token).ConfigureAwait(false);
            else destination.Save(output, ImageSaveOptions(compressed, ImageOutputLimit), token);
            token.ThrowIfCancellationRequested(); response = output.ToArray();
        }
        token.ThrowIfCancellationRequested(); return response;
    }

    private sealed record ImportImagePageDescription(int Index, PdfPageBox MediaBox, string Text, int GlyphCount);
    internal static async Task<object> ImageDescribe(string preset, PdfFontEmbeddingMode mode,
        bool asyncSave, bool compressed, CancellationToken token)
    {
        var bytes = await ImageDownload(preset, mode, false, false, false, asyncSave, compressed, token).ConfigureAwait(false);
        ImportImagePageDescription[] pages;
        using (var source = new MemoryStream(bytes, writable: false))
        using (var document = PdfDocument.Open(source, ImageOpenOptions(ImageOutputLimit), token))
        {
            pages = new ImportImagePageDescription[document.PageCount];
            for (var i = 0; i < pages.Length; i++)
            {
                token.ThrowIfCancellationRequested(); var info = document.GetPageInfo(i, token);
                var text = document.GetPageText(i, new PdfTextExtractionOptions { MaxTextCodeUnits = 1024, MaxGlyphs = 1024 }, token);
                pages[i] = new(i, info.MediaBox, text.Text, text.Glyphs.Count);
            }
        }
        token.ThrowIfCancellationRequested();
        return new { verification = "deferred", preset, embedding = mode.ToString(), outputBytes = bytes.Length, pages,
            note = "Managed reader geometry/text only; no pixel/render equality, serialized-resource count or JPEG pass-through observation is claimed." };
    }

    internal static async Task ImageRefusal(bool decoded, CancellationToken token)
    {
        await using var destination = ImageBuilder(maxImages: decoded ? 4 : 1, decoded: decoded ? 1 : 131_072);
        await using var source = await ImageSource(decoded ? "png-rgba" : "mixed", PdfFontEmbeddingMode.Full, false, token).ConfigureAwait(false);
        CopyImageSelection(destination, source, [2], token);
    }
}
