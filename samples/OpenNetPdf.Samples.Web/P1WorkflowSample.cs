namespace OpenNetPdf.Samples.Web;

// One fixed consumer integration recipe, not I22 release acceptance.
internal static class P1WorkflowSample
{
    internal const int ByteLimit = 1_048_576;
    internal sealed record Result(byte[] Pdf, object Description);
    private sealed record PageDescription(int Index, PdfPageBox MediaBox, PdfPageBox CropBox,
        int Rotation, string Text, int GlyphCount);

    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 8, MaxFonts = 4, MaxImages = 4, MaxStampsPerPage = 2, MaxIndirectObjects = 512,
        MaxContentCommandsPerPage = 4096, MaxGraphicsStateDepth = 32,
        MaxTextCodeUnitsPerRun = 4096, MaxLifetimeTextCodeUnits = 65_536,
        MaxContentBytesPerStream = ByteLimit, MaxLifetimeContentBytes = 8_388_608,
        MaxLifetimeImageDecodedBytes = 131_072, MaxDocumentInfoBytes = 1024,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 32_000_000,
        MaxLifetimeWork = 200_000_000, Deadline = TimeSpan.FromSeconds(30)
    });
    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = ByteLimit, MaxScratchBytes = ByteLimit,
        MaxPages = 32, MaxIndirectObjects = 512, MaxDirectNesting = 32,
        MaxReferenceTraversalDepth = 32, MaxTokenBytes = 4096, MaxCollectionEntries = 4096,
        MaxContentOperatorsPerPage = 4096, MaxGraphicsStateDepth = 32,
        MaxContentBytesPerStream = ByteLimit, MaxLifetimeContentBytes = 8_388_608,
        MaxDocumentInfoBytes = 1024, MaxImageResources = 4, MaxImageMaskResources = 4,
        MaxImageEncodedBytes = 65_536, MaxImageDimension = 64, MaxImagePixels = 4096,
        MaxImageMarkers = 1024, MaxImageDecodedBytes = 16_384,
        MaxFilterChainLength = 4, MaxPredictorRowBytes = 65_536,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 32_000_000,
        MaxLifetimeWork = 200_000_000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfImportOptions ImportOptions() => new()
    {
        MaxPagesPerImport = 2, MaxCopiedBytes = ByteLimit, MaxClosureObjects = 512,
        MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfSaveOptions SaveOptions() => new()
    {
        LeaveOpen = true, MaxOutputBytes = ByteLimit,
        ContentCompression = PdfContentCompression.Flate, ImageCompression = PdfContentCompression.Flate,
        Deadline = TimeSpan.FromSeconds(30)
    };
    private static MemoryStream Output()
    {
        var stream = new MemoryStream(new byte[ByteLimit], writable: true);
        stream.SetLength(0); return stream;
    }
    private static Stream Asset(string name) => typeof(P1WorkflowSample).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidOperationException("A fixed licensed workflow resource is missing.");
    private static async Task<PdfFont> Font(PdfDocumentBuilder builder, PdfFontEmbeddingMode mode, CancellationToken token)
    {
        await using var input = Asset("sample-abeezee.ttf");
        return await builder.EmbedTrueTypeFontAsync(input, new PdfFontOptions
        {
            LeaveOpen = true, MaxInputBytes = 65_536, MaxTables = 32, MaxGlyphs = 512,
            EmbeddingMode = mode, MaxSubsetBytes = 65_536, MaxSubsetDepth = 64, MaxSubsetEdges = 4096
        }, token).ConfigureAwait(false);
    }
    private static async Task Save(PdfDocumentBuilder builder, Stream output, bool asynchronous, CancellationToken token)
    {
        if (asynchronous) await builder.SaveAsync(output, SaveOptions(), token).ConfigureAwait(false);
        else builder.Save(output, SaveOptions(), token);
    }
    private static async Task<PageDescription[]> Snapshot(PdfDocument document, int[] indexes,
        bool asynchronous, CancellationToken token)
    {
        var result = new PageDescription[indexes.Length];
        for (var i = 0; i < indexes.Length; i++)
        {
            token.ThrowIfCancellationRequested(); var index = indexes[i];
            var page = document.GetPageInfo(index, token);
            var options = new PdfTextExtractionOptions
            {
                MaxTextCodeUnits = 8192, MaxGlyphs = 8192, MaxCMapEntries = 65_536,
                MaxCMapCodeUnits = 65_536, MaxFormInvocations = 1, MaxFormDepth = 1,
                Deadline = TimeSpan.FromSeconds(30)
            };
            var text = asynchronous ? await document.GetPageTextAsync(index, options, token).ConfigureAwait(false)
                : document.GetPageText(index, options, token);
            result[i] = new(index, page.MediaBox, page.CropBox, page.Rotation, text.Text, text.Glyphs.Count);
        }
        return result;
    }
    private static async Task Close(PdfDocument document, bool asynchronous)
    {
        if (asynchronous) await document.DisposeAsync().ConfigureAwait(false);
        else document.Dispose();
    }
    private static async Task<(int Count, PageDescription[] Pages)> ReadAndImport(PdfDocumentBuilder destination,
        byte[] bytes, int[] indexes, bool asynchronous, CancellationToken token)
    {
        if (bytes.Length > ByteLimit) throw new InvalidOperationException("The fixed source exceeds its byte cap.");
        using var input = new MemoryStream(bytes, writable: false);
        var source = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, OpenOptions(), token);
        try
        {
            var pages = await Snapshot(source, indexes, asynchronous, token).ConfigureAwait(false);
            if (asynchronous) await destination.ImportPagesAsync(source, indexes, ImportOptions(), token).ConfigureAwait(false);
            else destination.ImportPages(source, indexes, ImportOptions(), token);
            return (source.PageCount, pages);
        }
        finally { await Close(source, asynchronous).ConfigureAwait(false); }
    }
    private static async Task<(int Count, PageDescription[] Pages)> Invoice(PdfDocumentBuilder destination,
        PdfFontEmbeddingMode mode, bool split, bool asynchronous, CancellationToken token)
    {
        // The Layout helper emits the complete 48-row report with supplied totals.
        // Import deliberately selects first two pages, or page 1 for a split output.
        var bytes = await InvoiceSample.Download("multipage", mode, token).ConfigureAwait(false);
        return await ReadAndImport(destination, bytes, split ? [1] : [0, 1], asynchronous, token).ConfigureAwait(false);
    }
    private static async Task<PageDescription[]> IndependentPage(PdfDocumentBuilder destination,
        PdfFontEmbeddingMode mode, bool asynchronous, CancellationToken token)
    {
        byte[] bytes;
        using (var output = Output())
        {
            await using (var source = Builder())
            {
                var font = await Font(source, mode, token).ConfigureAwait(false);
                await using var imageInput = Asset("sample-png/rgb.png");
                var image = await source.AddPngAsync(imageInput, new PdfPngOptions
                {
                    LeaveOpen = true, MaxInputBytes = 65_536, MaxDimension = 64, MaxPixels = 4096,
                    MaxChunks = 64, MaxDecodedBytes = 16_384, MaxInflatedBytes = 32_768
                }, token).ConfigureAwait(false);
                var page = source.AddPage(new PdfPageSize(612, 792));
                page.DrawText(font, "Independent resource-bearing report attachment", 40, 700, 12, token);
                page.DrawImage(image, 40, 350, 256, 128, token);
                await Save(source, output, asynchronous, token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested(); bytes = output.ToArray();
        }
        // This independent owner starts its own font/image resource namespace.
        return (await ReadAndImport(destination, bytes, [0], asynchronous, token).ConfigureAwait(false)).Pages;
    }

    internal static async Task<Result> Run(PdfFontEmbeddingMode mode, bool split,
        bool asynchronous, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); var token = deadline.Token;
        token.ThrowIfCancellationRequested();
        byte[] response; object description;
        await using (var destination = Builder())
        {
            var invoice = await Invoice(destination, mode, split, asynchronous, token).ConfigureAwait(false);
            PageDescription[] attachment = [];
            if (!split)
            {
                attachment = await IndependentPage(destination, mode, asynchronous, token).ConfigureAwait(false);
                var font = await Font(destination, mode, token).ConfigureAwait(false);
                destination.AddTextStamp(2, font, "Workflow overlay", new PdfTextStampOptions
                { Layer = PdfStampLayer.Overlay, X = 40, Y = 650, FontSize = 18, Blue = .8m }, token);
                destination.AddTextStamp(2, font, "Under original opaque image", new PdfTextStampOptions
                { Layer = PdfStampLayer.Underlay, X = 60, Y = 400, FontSize = 12, Red = .8m }, token);
            }
            // Every generated source builder, reader and stream has ended before final Save.
            using var output = Output();
            await Save(destination, output, asynchronous, token).ConfigureAwait(false);
            output.Position = 0;
            PageDescription[] pages; int pageCount;
            var reader = asynchronous ? await PdfDocument.OpenAsync(output, OpenOptions(), token).ConfigureAwait(false)
                : PdfDocument.Open(output, OpenOptions(), token);
            try
            {
                pageCount = reader.PageCount;
                pages = await Snapshot(reader, split ? [0] : [0, 1, 2], asynchronous, token).ConfigureAwait(false);
            }
            finally { await Close(reader, asynchronous).ConfigureAwait(false); }
            token.ThrowIfCancellationRequested(); response = output.ToArray();
            description = new
            {
                verification = "deferred", embedding = mode.ToString(), asynchronous,
                recipe = split ? "split-invoice-page-1" : "invoice-merge-stamp",
                invoiceSourcePageCount = invoice.Count, invoiceSelection = split ? new[] { 1 } : new[] { 0, 1 },
                invoicePages = invoice.Pages, attachmentPages = attachment,
                outputBytes = response.Length, outputPageCount = pageCount, outputPages = pages,
                logicalSampleBufferAndDescriptionEnvelopeBytes = 16_777_216,
                logicalOwnerReservationEnvelopeBytes = 201_326_592,
                note = "Detached public reader observations. Extraction can include occluded underlay text. No equality, visible pixels, safety, render, allocation, performance or release result is asserted."
            };
        }
        token.ThrowIfCancellationRequested(); return new(response, description);
    }
}
