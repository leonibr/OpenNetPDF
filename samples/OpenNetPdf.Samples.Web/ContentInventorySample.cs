namespace OpenNetPdf.Samples.Web;

internal static class ContentInventorySample
{
    internal const string Status = "Implemented — verification deferred";
    internal const int OutputLimit = 1_048_576;
    internal static readonly string[] Recipes = ["authored", "copied", "copied-hidden"];
    private const string SourceResource = "sample-content/inventory-ordinary.pdf";
    private const string HiddenSourceResource = "sample-content/inventory-hidden.pdf";
    internal sealed record Result(byte[] Pdf, object Description);

    internal static PdfDocumentBuilder Builder(long maxReplacementBytes = 16_777_216) => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 2, MaxFonts = 2, MaxImages = 4, MaxIndirectObjects = 256,
        MaxContentEditElements = 100_000, MaxContentEditFormDepth = 64,
        MaxContentEditInvocations = 10_000, MaxContentEditPathSegments = 100_000,
        MaxContentEditReplacementBytes = maxReplacementBytes,
        MaxOptionalContentGroups = 8, MaxOptionalContentMemberships = 8,
        MaxOptionalContentConfigurations = 4, MaxOptionalContentNodes = 2048,
        MaxOptionalContentDepth = 16, MaxOptionalContentTextBytes = 8192,
        MaxPatterns = 4, MaxPatternDepth = 8, MaxPatternInvocations = 64, MaxPatternDataBytes = 65_536,
        MaxTransparencyGroups = 4, MaxSoftMasks = 4, MaxTransparencyDepth = 8, MaxTransparencyInvocations = 64,
        MaxContentCommandsPerPage = 2048, MaxGraphicsStateDepth = 16,
        MaxTextCodeUnitsPerRun = 256, MaxLifetimeTextCodeUnits = 16_384,
        MaxImageDimension = 64, MaxImagePixels = 4096, MaxImageEncodedBytes = 65_536,
        MaxImageDecodedBytes = 16_384, MaxLifetimeImageDecodedBytes = 65_536,
        MaxContentBytesPerStream = 131_072, MaxLifetimeContentBytes = 4_194_304,
        MaxAccountedStorageBytes = 33_554_432, MaxWorkPerOperation = 32_000_000,
        MaxLifetimeWork = 180_000_000, Deadline = TimeSpan.FromSeconds(30)
    });

    internal static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = OutputLimit, MaxPages = 2, MaxIndirectObjects = 256,
        MaxOptionalContentGroups = 8, MaxOptionalContentMemberships = 8,
        MaxOptionalContentConfigurations = 4, MaxOptionalContentNodes = 2048,
        MaxOptionalContentDepth = 16, MaxOptionalContentTextBytes = 8192,
        MaxTokenBytes = 8192, MaxCollectionEntries = 2048, MaxDirectNesting = 32,
        MaxReferenceTraversalDepth = 32, MaxContentOperatorsPerPage = 4096, MaxGraphicsStateDepth = 16,
        MaxContentBytesPerStream = 131_072, MaxLifetimeContentBytes = 4_194_304,
        MaxPatterns = 4, MaxPatternDepth = 8, MaxPatternInvocations = 64, MaxPatternDataBytes = 65_536,
        MaxTransparencyGroups = 4, MaxSoftMasks = 4, MaxTransparencyDepth = 8, MaxTransparencyInvocations = 64,
        MaxImageResources = 4, MaxImageMaskResources = 4, MaxImageEncodedBytes = 65_536,
        MaxImageDimension = 64, MaxImagePixels = 4096, MaxImageDecodedBytes = 16_384,
        MaxAccountedStorageBytes = 33_554_432, MaxWorkPerOperation = 32_000_000,
        MaxLifetimeWork = 180_000_000, Deadline = TimeSpan.FromSeconds(30)
    };

    private static PdfImportOptions ImportOptions() => new()
    { MaxPagesPerImport = 1, MaxCopiedBytes = 262_144, MaxClosureObjects = 128,
        MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30) };

    internal static MemoryStream Slab()
    { var output = new MemoryStream(new byte[OutputLimit], true); output.SetLength(0); return output; }

    internal static async Task Save(PdfDocumentBuilder builder, Stream output, bool asynchronous, CancellationToken token)
    {
        var options = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit, Deadline = TimeSpan.FromSeconds(30) };
        if (asynchronous) await builder.SaveAsync(output, options, token).ConfigureAwait(false);
        else builder.Save(output, options, token);
    }

    internal static async Task Close(PdfDocument document, bool asynchronous)
    { if (asynchronous) await document.DisposeAsync().ConfigureAwait(false); else document.Dispose(); }

    internal static async Task Import(PdfDocumentBuilder builder, PdfDocument source, bool asynchronous, CancellationToken token)
    {
        if (asynchronous) await builder.ImportPagesAsync(source, [0], ImportOptions(), token).ConfigureAwait(false);
        else builder.ImportPages(source, [0], ImportOptions(), token);
    }

    internal static async Task Author(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        PdfFont font;
        using (var input = typeof(ContentInventorySample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
            ?? throw new InvalidOperationException("The fixed licensed font is missing."))
        {
            var options = new PdfFontOptions { LeaveOpen = true, EmbeddingMode = PdfFontEmbeddingMode.Subset,
                MaxInputBytes = 65_536, MaxTables = 32, MaxGlyphs = 512,
                MaxSubsetBytes = 65_536, MaxSubsetDepth = 32, MaxSubsetEdges = 4096 };
            font = asynchronous ? await builder.EmbedTrueTypeFontAsync(input, options, token).ConfigureAwait(false)
                : builder.EmbedTrueTypeFont(input, options, token);
        }
        PdfImage image;
        using (var input = typeof(ContentInventorySample).Assembly.GetManifestResourceStream("sample-png/rgba.png")
            ?? throw new InvalidOperationException("The fixed original PNG is missing."))
        {
            var options = new PdfPngOptions { LeaveOpen = true, MaxInputBytes = 65_536,
                MaxDimension = 64, MaxPixels = 4096, MaxChunks = 64,
                MaxDecodedBytes = 16_384, MaxInflatedBytes = 32_768 };
            image = asynchronous ? await builder.AddPngAsync(input, options, token).ConfigureAwait(false)
                : builder.AddPng(input, options, token);
        }
        builder.SetOptionalContent(new([new("hidden", "Initially hidden branch", ["View"])], [],
            new("default", OffGroupIds: ["hidden"]), []), token);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        page.DrawText(font, "Authored text, image and complete path occurrences", 28, 740, 14, token);
        page.DrawImage(image, 30, 640, 48, 48, token);
        page.SetFillRgb(.15m, .5m, .8m, token); Box(page, 100, 640, 150, 48, token);
        page.BeginOptionalContent("hidden", token);
        page.SetFillGray(0, token); page.DrawText(font, "Retained hidden text", 28, 570, 12, token);
        page.DrawImage(image, 30, 490, 48, 48, token); Box(page, 100, 490, 150, 48, token);
        page.EndOptionalContent(token);
        page.SaveGraphicsState(token);
        page.MoveTo(20, 20, token); page.LineTo(600, 20, token); page.LineTo(600, 780, token);
        page.ClosePath(token); page.Clip(PdfFillRule.Nonzero, token); page.EndPath(token);
        page.DrawText(font, "Clipping-only path is state, not a painting selection", 28, 420, 11, token);
        page.RestoreGraphicsState(token);
    }

    private static void Box(PdfPageBuilder page, decimal x, decimal y, decimal width, decimal height, CancellationToken token)
    {
        page.MoveTo(x, y, token); page.LineTo(x + width, y, token);
        page.LineTo(x + width, y + height, token); page.LineTo(x, y + height, token);
        page.ClosePath(token); page.Fill(PdfFillRule.Nonzero, token);
    }

    internal static object Describe(PdfPageContentSnapshot snapshot, CancellationToken token)
    {
        var elements = new object[snapshot.Elements.Count];
        for (var i = 0; i < elements.Length; i++)
        {
            token.ThrowIfCancellationRequested(); var element = snapshot.Elements[i];
            elements[i] = new { element.Index, kind = element.Kind.ToString(), element.Operator,
                element.InvocationPath, element.Text, element.PixelWidth, element.PixelHeight };
        }
        return new { snapshot.PageIndex, elements,
            qualification = "Expanded execution order and descriptive lexical operator paths; not reading order, visibility or reconstructible edit tokens. Metadata survives owner disposal; its selections cannot be edited through another builder." };
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var generated = Slab(); using var repeated = Slab();
        PdfPageContentSnapshot original;
        using (var builder = Builder())
        {
            if (recipe == "authored") await Author(builder, asynchronous, token).ConfigureAwait(false);
            else
            {
                using var input = typeof(ContentInventorySample).Assembly.GetManifestResourceStream(
                    recipe == "copied-hidden" ? HiddenSourceResource : SourceResource)
                    ?? throw new InvalidOperationException("The fixed original inventory source is missing.");
                var source = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
                    : PdfDocument.Open(input, OpenOptions(), token);
                try { await Import(builder, source, asynchronous, token).ConfigureAwait(false); }
                finally { await Close(source, asynchronous).ConfigureAwait(false); }
                input.Dispose();
            }
            // No async wrapper: inspection reads independently owned builder memory.
            original = builder.GetPageContent(0, token);
            await Save(builder, generated, asynchronous, token).ConfigureAwait(false);
            await Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        generated.Position = 0;
        var reopened = asynchronous ? await PdfDocument.OpenAsync(generated, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(generated, OpenOptions(), token);
        PdfPageContentSnapshot reopenedSnapshot;
        PdfOptionalContent graph;
        PdfPageText extracted;
        using (var owned = Builder())
        {
            try
            {
                graph = asynchronous ? await reopened.GetOptionalContentAsync(token).ConfigureAwait(false)
                    : reopened.GetOptionalContent(token);
                var options = new PdfTextExtractionOptions { MaxGlyphs = 4096, MaxTextCodeUnits = 8192,
                    MaxCMapEntries = 4096, MaxCMapCodeUnits = 8192, MaxFormDepth = 8,
                    MaxFormInvocations = 64, Deadline = TimeSpan.FromSeconds(30) };
                extracted = asynchronous ? await reopened.GetPageTextAsync(0, options, token).ConfigureAwait(false)
                    : reopened.GetPageText(0, options, token);
                await Import(owned, reopened, asynchronous, token).ConfigureAwait(false);
            }
            finally { await Close(reopened, asynchronous).ConfigureAwait(false); }
            reopenedSnapshot = owned.GetPageContent(0, token);
        }
        token.ThrowIfCancellationRequested();
        var bytes = generated.ToArray(); var repeatedBytes = repeated.Length;
        generated.Dispose(); repeated.Dispose();
        return new(bytes, new
        {
            status = Status, recipe, asynchronous, inventory = Describe(original, token),
            reopenedInventory = Describe(reopenedSnapshot, token),
            reopenedLogicalText = extracted.Text, reopenedGroups = graph.Groups.Select(group => new { group.Id, group.Name }).ToArray(),
            outputBytes = bytes.Length, repeatedOutputBytes = repeatedBytes, limits = Limits(),
            sourceClosure = "Source reader/stream close before copied inspection; all builders and reopened owners close before metadata projection.",
            assembly = new { activeSourceFixture = HiddenSourceResource,
                status = "Implemented — verification deferred.",
                controls = "Foreign/stale selection controls live in the text/image/path editing sections; this inventory page calls no replacement or removal operation." },
            note = "Observations without element/coordinate/string comparisons, byte-equality checks or independent oracles. Hidden/invisible ordinary content remains inspectable. No rendering, secure erasure, acceptance or measured performance claim."
        });
    }

    private static object Limits() => new
    {
        outputBytes = OutputLimit, pages = 2, objects = 256, storageBytesPerOwner = 33_554_432,
        operationWork = 32_000_000, lifetimeWork = 180_000_000, operationDeadlineSeconds = 30,
        requestDeadlineSeconds = 180, contentBytesPerStream = 131_072, lifetimeContentBytes = 4_194_304,
        contentEditElements = 100_000, contentEditFormDepth = 64, contentEditInvocations = 10_000,
        contentEditPathSegments = 100_000, contentEditReplacementBytes = 16_777_216,
        buffers = "Two fixed nonexpanding 1 MiB output slabs plus one detached response array at most 1 MiB. Fixed original inputs only."
    };
}
