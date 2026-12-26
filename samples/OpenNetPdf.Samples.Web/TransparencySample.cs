namespace OpenNetPdf.Samples.Web;

// I31-01..07 are integrated; verification remains deferred.
internal static partial class TransparencySample
{
    internal const int OutputLimit = 1_048_576;
    internal const string Status = "Implemented; verification deferred";
    internal static string DeliveryStatus(string preset) => Status;
    internal static readonly string[] Presets = ["alpha", "blends", "groups", "alpha-mask", "luminosity-mask", "journey"];
    internal static bool IsPreset(string preset) => Array.IndexOf(Presets, preset) >= 0;
    internal sealed record Result(byte[] Pdf, object Description);
    private static MemoryStream Slab()
    {
        var stream = new MemoryStream(new byte[OutputLimit], writable: true);
        stream.SetLength(0); return stream;
    }
    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 8, MaxFonts = 4, MaxImages = 1, MaxStampsPerPage = 4, MaxIndirectObjects = 512,
        MaxTransparencyStates = 128, MaxTransparencyGroups = 32, MaxSoftMasks = 16,
        MaxTransparencyDepth = 12, MaxTransparencyInvocations = 512,
        MaxContentCommandsPerPage = 4096, MaxGraphicsStateDepth = 24,
        MaxTextCodeUnitsPerRun = 256, MaxLifetimeTextCodeUnits = 8192,
        MaxLifetimeImageDecodedBytes = 65_536, MaxContentBytesPerStream = OutputLimit,
        MaxLifetimeContentBytes = 8_388_608, MaxAccountedStorageBytes = 67_108_864,
        MaxWorkPerOperation = 10_000_000, MaxLifetimeWork = 100_000_000, Deadline = TimeSpan.FromSeconds(30)
    });
    private static PdfOpenOptions OpenOptions(int maxStates = 128) => new()
    {
        LeaveOpen = true, MaxInputBytes = OutputLimit, MaxPages = 8, MaxIndirectObjects = 512,
        MaxTransparencyStates = maxStates, MaxTransparencyGroups = 32, MaxSoftMasks = 16,
        MaxTransparencyDepth = 12, MaxTransparencyInvocations = 512,
        MaxTokenBytes = 8192, MaxCollectionEntries = 8192, MaxDirectNesting = 32,
        MaxReferenceTraversalDepth = 32, MaxContentOperatorsPerPage = 8192, MaxGraphicsStateDepth = 24,
        MaxContentBytesPerStream = OutputLimit, MaxLifetimeContentBytes = 8_388_608,
        MaxImageResources = 1, MaxImageMaskResources = 1, MaxImageDimension = 64,
        MaxImagePixels = 4096, MaxImageEncodedBytes = 65_536, MaxImageDecodedBytes = 16_384,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 10_000_000,
        MaxLifetimeWork = 100_000_000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfSaveOptions SaveOptions() => new()
    { LeaveOpen = true, MaxOutputBytes = OutputLimit, Deadline = TimeSpan.FromSeconds(30) };
    private static async Task Save(PdfDocumentBuilder builder, Stream output, bool asynchronous, CancellationToken token)
    {
        if (asynchronous) await builder.SaveAsync(output, SaveOptions(), token).ConfigureAwait(false);
        else builder.Save(output, SaveOptions(), token);
    }
    private static async Task<PdfDocument> Open(Stream source, bool asynchronous, CancellationToken token) => asynchronous
        ? await PdfDocument.OpenAsync(source, OpenOptions(), token).ConfigureAwait(false)
        : PdfDocument.Open(source, OpenOptions(), token);
    private static async Task Close(PdfDocument document, bool asynchronous)
    { if (asynchronous) await document.DisposeAsync().ConfigureAwait(false); else document.Dispose(); }
    private static async Task<PdfFont> Font(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        using var source = typeof(TransparencySample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
            ?? throw new InvalidOperationException("The fixed licensed sample font is missing.");
        var options = new PdfFontOptions { LeaveOpen = true, MaxInputBytes = 65_536, MaxTables = 32,
            MaxGlyphs = 512, MaxSubsetBytes = 65_536, MaxSubsetDepth = 32, MaxSubsetEdges = 4096 };
        return asynchronous ? await builder.EmbedTrueTypeFontAsync(source, options, token).ConfigureAwait(false)
            : builder.EmbedTrueTypeFont(source, options, token);
    }
    private static async Task<PdfImage> Image(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        using var source = typeof(TransparencySample).Assembly.GetManifestResourceStream("sample-png/rgba.png")
            ?? throw new InvalidOperationException("The fixed original PNG is missing.");
        var options = new PdfPngOptions { LeaveOpen = true, MaxInputBytes = 65_536, MaxDimension = 64,
            MaxPixels = 4096, MaxChunks = 64, MaxDecodedBytes = 16_384, MaxInflatedBytes = 32_768 };
        return asynchronous ? await builder.AddPngAsync(source, options, token).ConfigureAwait(false)
            : builder.AddPng(source, options, token);
    }
    private static async Task<object[]> Describe(PdfDocument reader, bool asynchronous, CancellationToken token)
    {
        var pages = new object[reader.PageCount];
        for (var index = 0; index < pages.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var options = new PdfTextExtractionOptions { MaxGlyphs = 4096, MaxTextCodeUnits = 4096 };
            var text = asynchronous ? await reader.GetPageTextAsync(index, options, token).ConfigureAwait(false)
                : reader.GetPageText(index, options, token);
            pages[index] = new { index, geometry = reader.GetPageInfo(index, token), text = text.Text };
        }
        return pages;
    }
    internal static async Task<Result> Run(string preset, bool asynchronous, CancellationToken token)
    {
        if (!IsPreset(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        using var builder = Builder();
        var font = await Font(builder, asynchronous, token).ConfigureAwait(false);
        switch (preset)
        {
            case "alpha": Alpha(builder, font, token); break;
            case "blends": Blends(builder, font, token); break;
            case "groups": Groups(builder, font, token); break;
            case "alpha-mask":
            case "luminosity-mask":
                Masks(builder, font, await Image(builder, asynchronous, token).ConfigureAwait(false),
                    preset == "luminosity-mask", token); break;
            case "journey":
                JourneySource(builder, font, await Image(builder, asynchronous, token).ConfigureAwait(false), token); break;
        }
        using var generated = Slab();
        await Save(builder, generated, asynchronous, token).ConfigureAwait(false);
        generated.Position = 0;
        var reader = await Open(generated, asynchronous, token).ConfigureAwait(false);
        object[] original;
        try { original = await Describe(reader, asynchronous, token).ConfigureAwait(false); }
        finally { await Close(reader, asynchronous).ConfigureAwait(false); }
        if (preset == "journey") return await Journey(generated, original, asynchronous, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var bytes = generated.ToArray();
        return new(bytes, new { status = DeliveryStatus(preset), preset, asynchronous, pages = original, outputBytes = bytes.Length,
            importStatus = "Transparent graph import/stamps are implemented; the journey row exercises those consumers. Verification deferred.",
            limits = Limits(), note = "Runtime structural extraction, not independent validation, visible-text detection or pixel evidence." });
    }
    private static object Limits() => new { maxPages = 8, maxOutputBytes = OutputLimit,
        maxTransparencyStates = 128, maxTransparencyGroups = 32, maxSoftMasks = 16,
        maxTransparencyDepth = 12, maxTransparencyInvocations = 512, maxGraphicsStateDepth = 24,
        maxAccountedStorageBytesPerOwner = 67_108_864, operationWork = 10_000_000,
        lifetimeWork = 100_000_000, operationDeadlineSeconds = 30, recipeDeadlineSeconds = 120,
        bufferPolicy = "Fixed 1 MiB nonexpanding MemoryStream slabs; final detached array at most 1 MiB." };
    private static PdfPageBuilder Page(PdfDocumentBuilder builder, PdfFont font, string title,
        PdfBlendingColorSpace space, CancellationToken token)
    {
        var page = builder.AddPage(new PdfPageSize(612, 792));
        page.SetBlendingColorSpace(space, token);
        page.DrawText(font, title, 28, 752, 15, token); return page;
    }
    private static void Box(PdfPageBuilder page, decimal x, decimal y, decimal width, decimal height, CancellationToken token)
    {
        page.MoveTo(x, y, token); page.LineTo(x + width, y, token);
        page.LineTo(x + width, y + height, token); page.LineTo(x, y + height, token);
        page.ClosePath(token); page.Fill(PdfFillRule.Nonzero, token);
    }
    private static void Box(PdfTransparencyGroupBuilder group, decimal x, decimal y, decimal width, decimal height, CancellationToken token)
    {
        group.MoveTo(x, y, token); group.LineTo(x + width, y, token);
        group.LineTo(x + width, y + height, token); group.LineTo(x, y + height, token);
        group.ClosePath(token); group.Fill(PdfFillRule.Nonzero, token);
    }
}
