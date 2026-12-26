namespace OpenNetPdf.Samples.Web;

// Consumer source is prepared against the approved I33 API; promotion awaits Core delivery.
internal static partial class CodecSample
{
    internal const string Status = "Consumer source prepared; Core integration pending; verification deferred";
    internal const string BaselineStatus = "Implemented; verification deferred";
    internal static string StatusFor(string recipe) => recipe is "jpeg-baseline" or "jpeg-progressive" or "fax-1d" or "fax-2d"
        or "tiff-basic" or "tiff-lzw" or "tiff-fax" or "jbig2-mmr"
        or "jbig2-arithmetic" or "jbig2-text" or "jbig2-halftone"
        or "jp2-lossless" or "jp2-lossy" or "jp2-alpha" ? BaselineStatus : Status;
    internal const int OutputLimit = 1_048_576;
    internal sealed record Result(byte[] Pdf, byte[] Samples, object Description);
    internal static bool IsPreset(string preset) => preset is "gray" or "rgb";

    private static MemoryStream Slab(int capacity = OutputLimit)
    { var stream = new MemoryStream(new byte[capacity], true); stream.SetLength(0); return stream; }

    internal static Task<Result> Baseline(string preset, bool asynchronous, CancellationToken token)
        => Run("jpeg-baseline", preset, asynchronous, token);

    internal static async Task<Result> Run(string recipe, string preset, bool asynchronous, CancellationToken token)
    {
        if (!IsPreset(recipe, preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions
        {
            MaxPages = 4, MaxImages = 2, MaxIndirectObjects = 64,
            MaxImageDimension = 64, MaxImagePixels = 4096, MaxImageEncodedBytes = 65_536,
            MaxImageDecodedBytes = 65_536, MaxImageRowBytes = 1024,
            MaxImageCodecRecords = 4096, MaxImageCodecScratchBytes = 4_194_304,
            MaxAccountedStorageBytes = 16_777_216, MaxWorkPerOperation = 20_000_000,
            MaxLifetimeWork = 100_000_000, MaxLifetimeImageDecodedBytes = 1_048_576,
            Deadline = TimeSpan.FromSeconds(30)
        });
        var image = await Register(builder, recipe, preset, asynchronous, token).ConfigureAwait(false);
        using var raw = Slab(65_536);
        var decodeOptions = new PdfImageDecodeOptions { LeaveOpen = true, MaxOutputBytes = 65_536 };
        var info = asynchronous
            ? await builder.DecodeImageAsync(image, raw, decodeOptions, token).ConfigureAwait(false)
            : builder.DecodeImage(image, raw, decodeOptions, token);
        for (var index = 0; index < 2; index++)
        {
            token.ThrowIfCancellationRequested();
            var page = builder.AddPage(new PdfPageSize(612, 792));
            page.DrawImage(image, 40, 400, 256, 256, token);
        }
        using var first = Slab(); using var second = Slab();
        var saveOptions = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit,
            ImageCompression = PdfContentCompression.Flate, Deadline = TimeSpan.FromSeconds(30) };
        if (asynchronous)
        {
            await builder.SaveAsync(first, saveOptions, token).ConfigureAwait(false);
            await builder.SaveAsync(second, saveOptions, token).ConfigureAwait(false);
        }
        else { builder.Save(first, saveOptions, token); builder.Save(second, saveOptions, token); }
        first.Position = 0;
        var openOptions = new PdfOpenOptions { LeaveOpen = true, MaxInputBytes = OutputLimit,
            MaxPages = 4, MaxIndirectObjects = 64, MaxImageDimension = 64, MaxImagePixels = 4096,
            MaxImageEncodedBytes = 65_536, MaxImageDecodedBytes = 65_536,
            MaxAccountedStorageBytes = 16_777_216, MaxWorkPerOperation = 20_000_000,
            MaxLifetimeWork = 100_000_000, Deadline = TimeSpan.FromSeconds(30) };
        var source = asynchronous
            ? await PdfDocument.OpenAsync(first, openOptions, token).ConfigureAwait(false)
            : PdfDocument.Open(first, openOptions, token);
        using var destination = PdfDocumentBuilder.Create(new PdfBuildOptions
        {
            MaxPages = 4, MaxImages = 2, MaxIndirectObjects = 64,
            MaxAccountedStorageBytes = 16_777_216, MaxWorkPerOperation = 20_000_000,
            MaxLifetimeWork = 100_000_000, Deadline = TimeSpan.FromSeconds(30)
        });
        int importedPages;
        try
        {
            importedPages = source.PageCount;
            if (asynchronous) await destination.ImportPagesAsync(source, [1, 0], cancellationToken: token).ConfigureAwait(false);
            else destination.ImportPages(source, [1, 0], cancellationToken: token);
        }
        finally
        {
            if (asynchronous) await source.DisposeAsync().ConfigureAwait(false); else source.Dispose();
        }
        first.Dispose(); // Source ownership ends before the copied graph is saved.
        using var rewritten = Slab();
        if (asynchronous) await destination.SaveAsync(rewritten, saveOptions, token).ConfigureAwait(false);
        else destination.Save(rewritten, saveOptions, token);
        rewritten.Position = 0;
        var reopened = asynchronous
            ? await PdfDocument.OpenAsync(rewritten, openOptions, token).ConfigureAwait(false)
            : PdfDocument.Open(rewritten, openOptions, token);
        var pageText = new string[reopened.PageCount];
        try
        {
            for (var index = 0; index < pageText.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                var extraction = new PdfTextExtractionOptions { MaxGlyphs = 64, MaxTextCodeUnits = 64,
                    Deadline = TimeSpan.FromSeconds(30) };
                var text = asynchronous
                    ? await reopened.GetPageTextAsync(index, extraction, token).ConfigureAwait(false)
                    : reopened.GetPageText(index, extraction, token);
                pageText[index] = text.Text;
            }
        }
        finally { if (asynchronous) await reopened.DisposeAsync().ConfigureAwait(false); else reopened.Dispose(); }
        token.ThrowIfCancellationRequested();
        var samples = raw.ToArray();
        return new(rewritten.ToArray(), samples, new
        {
            status = StatusFor(recipe), recipe, preset, asynchronous, decoded = info,
            importedPages, pageText, repeatedSaveBytes = second.Length, rewriteBytes = rewritten.Length,
            preview = Convert.ToHexString(samples.AsSpan(0, Math.Min(96, samples.Length))),
            sampleFormat = "Raw unsigned interleaved samples, no header; this is not a PNG or page rendering.",
            limitation = "Baseline JPEG registration is structural; its DecodeImage performs the stronger entropy/sample decode. New profiles require full admission. No independent sample oracle or performance measurement ran."
        });
    }
}
