namespace OpenNetPdf.Samples.Web;

internal static partial class TypographySample
{
    internal static async Task<Result> RunParagraphStamps(bool asynchronous, CancellationToken token)
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token);
        request.CancelAfter(TimeSpan.FromSeconds(180)); token = request.Token;
        var recipe = Mixed("mixed-bidi");
        byte[] sourceBytes;
        // Original pages use explicit mixed profiles; all source streams/results/builders
        // close before the imported destination is serialized.
        using (var original = Builder(false))
        {
            var originalFonts = new Dictionary<string, PdfFont>(StringComparer.Ordinal)
            {
                ["latin"] = await Register(original, "latin", asynchronous, token).ConfigureAwait(false),
                ["arabic"] = await Register(original, "arabic", asynchronous, token).ConfigureAwait(false)
            };
            var originalSpans = recipe.Spans.Select(s => new PdfParagraphFontSpan
            { Utf16Start = s.Start, Utf16Length = s.Length, Font = originalFonts[s.Font], Profile = s.Profile }).ToArray();
            using (var paragraph = original.ShapeParagraph(recipe.Text, originalSpans,
                RemainingParagraphOptions(recipe.Ends), token))
            {
                for (var index = 0; index < 2; index++)
                    original.AddPage(new PdfPageSize(612, 792)).DrawShapedParagraph(paragraph, 40, 700, 16, 30, token);
            }
            using var output = Slab(); await Save(original, output, asynchronous, token).ConfigureAwait(false);
            sourceBytes = output.ToArray();
        }

        using var destination = Builder(false);
        object originalRead;
        using (var sourceStream = new MemoryStream(sourceBytes, false))
        {
            var source = await Open(sourceStream, asynchronous, token).ConfigureAwait(false);
            try
            {
                originalRead = await Read(source, recipe.Text, asynchronous, token).ConfigureAwait(false);
                var options = new PdfImportOptions { MaxPagesPerImport = 2, MaxCopiedBytes = 4_194_304,
                    MaxClosureObjects = 512, MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30) };
                if (asynchronous) await destination.ImportPagesAsync(source, [0, 1], options, token).ConfigureAwait(false);
                else destination.ImportPages(source, [0, 1], options, token);
            }
            finally { await Close(source, asynchronous).ConfigureAwait(false); }
        }
        destination.ResizePage(0, new PdfPageSize(306, 396), PdfPageResizeMode.ScaleContent, token);
        destination.SetPageCropBox(0, new PdfPageBox(12, 12, 294, 384), token);
        destination.SetPageRotation(1, 270, token);
        var fonts = new Dictionary<string, PdfFont>(StringComparer.Ordinal)
        {
            ["latin"] = await Register(destination, "latin", asynchronous, token).ConfigureAwait(false),
            ["arabic"] = await Register(destination, "arabic", asynchronous, token).ConfigureAwait(false)
        };
        var spans = recipe.Spans.Select(s => new PdfParagraphFontSpan
        {
            Utf16Start = s.Start, Utf16Length = s.Length,
            Font = fonts["latin"], Profile = s.Profile,
            FallbackFonts = s.Profile == PdfParagraphTextProfile.Arabic ? [fonts["arabic"]] : []
        }).ToArray();
        object snapshot;
        using (var paragraph = destination.ShapeParagraph(recipe.Text, spans,
            RemainingParagraphOptions(recipe.Ends), token))
        {
            snapshot = ParagraphSnapshot(destination, paragraph, fonts, 12, 28, token);
            destination.AddPage(new PdfPageSize(612, 792));
            destination.AddShapedParagraphStamp(2, paragraph, 28, new PdfTextStampOptions
            { X = 40, Y = 700, FontSize = 12 }, token);
            destination.RemovePage(2, token);
            // Reuse the same still-live result after removing its temporary painted page.
            destination.AddShapedParagraphStamp(0, paragraph, 28, new PdfTextStampOptions
            { X = 20, Y = 300, FontSize = 12, Layer = PdfStampLayer.Overlay, Blue = .7m }, token);
            destination.AddShapedParagraphStamp(0, paragraph, 28, new PdfTextStampOptions
            { X = 20, Y = 200, FontSize = 12, Layer = PdfStampLayer.Underlay, Red = .7m, Rotation = 33 }, token);
            destination.AddShapedParagraphStamp(1, paragraph, 28, new PdfTextStampOptions
            { X = 40, Y = 400, FontSize = 12, Layer = PdfStampLayer.Overlay, Rotation = 90 }, token);
        }
        // Committed stamps retain selected-font/glyph/logical snapshots after result disposal.
        using var first = Slab(); await Save(destination, first, asynchronous, token).ConfigureAwait(false);
        using var repeated = Slab(); await Save(destination, repeated, asynchronous, token).ConfigureAwait(false);
        var saved = await Open(first, asynchronous, token).ConfigureAwait(false);
        object stampedRead;
        try { stampedRead = await Read(saved, recipe.Text, asynchronous, token).ConfigureAwait(false); }
        finally { await Close(saved, asynchronous).ConfigureAwait(false); }

        first.Position = 0;
        using var appended = Slab();
        var changes = new PdfRevisionChanges { PageRotations = [new(0, 90)],
            ReplaceDocumentInfo = true, DocumentInfo = new() { Title = "Mixed paragraph stamp revision" } };
        var revisionOptions = new PdfRevisionSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit,
            MaxChangedObjects = 32, MaxRevisions = 4, MaxAccountedStorageBytes = 67_108_864,
            MaxWorkPerOperation = 100_000_000, Deadline = TimeSpan.FromSeconds(30) };
        var revisionReport = asynchronous
            ? await PdfRevisionWriter.SaveAsync(first, appended, changes, OpenOptions(), revisionOptions, token).ConfigureAwait(false)
            : PdfRevisionWriter.Save(first, appended, changes, OpenOptions(), revisionOptions, token);
        var revised = await Open(appended, asynchronous, token).ConfigureAwait(false);
        object recovered;
        PdfVersionInfo version;
        try
        {
            recovered = await Read(revised, recipe.Text, asynchronous, token).ConfigureAwait(false);
            version = revised.GetVersionInfo(token);
        }
        finally { await Close(revised, asynchronous).ConfigureAwait(false); }
        token.ThrowIfCancellationRequested();
        var pdf = appended.ToArray();
        return new(pdf, new { status = Status, preset = "paragraph-stamps", asynchronous,
            embedding = "Explicit Subset", snapshot, originalRead, stampedRead, recovered, revisionReport, version,
            sourceBytes = sourceBytes.Length, firstSaveBytes = first.Length, repeatedSaveBytes = repeated.Length,
            outputBytes = pdf.Length, pageCount = 2,
            limits = new { common = Limits(), additionalSourceBufferBytes = OutputLimit },
            stampGeometry = "Current original-page coordinates; page0 resized/cropped, page1 viewer rotation270; overlay/underlay33/overlay90; opaque Normal graphics reset.",
            reuse = "One destination-owned paragraph used for all three stamps; no reshaping or fallback during stamp/save. Caller result and imported source are closed before saving.",
            revision = "Typed rotation and Info append; existing paragraph painting is preserved, no incremental paragraph painting API.",
            limitation = "Consumer-authored observations only; glyph, extraction, prefix preservation, rendering, cancellation and allocation verification remain deferred." }, false);
    }
}
