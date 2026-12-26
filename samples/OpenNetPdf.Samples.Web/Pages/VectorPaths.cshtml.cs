using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class VectorPathsModel : PageModel
{
    private const int Limit = 65536;
    public IActionResult OnGetGrayDownload() => JpegDownload(JpegSample.Preset.Gray, "fixed-gray-jpeg.pdf");
    public IActionResult OnGetRgbDownload() => JpegDownload(JpegSample.Preset.Rgb, "fixed-rgb-jpeg.pdf");
    public IActionResult OnGetReuseDownload() => JpegDownload(JpegSample.Preset.Reuse, "fixed-reused-jpeg.pdf");
    public IActionResult OnGetPixelLimit()
    {
        JpegReadinessHeaders();
        _ = JpegSample.PixelLimitRefused(HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(new { code = "ResourceLimitExceeded", featureId = "PDF-080",
            operation = "AddJpeg", limitName = "MaxPixels",
            message = "The fixed 64 by 64 RGB source exceeds the 4095 pixel registration limit; no partial result." })
            { StatusCode = StatusCodes.Status422UnprocessableEntity, ContentType = "application/json; charset=utf-8" };
    }

    private IActionResult JpegDownload(JpegSample.Preset preset, string filename)
    {
        JpegReadinessHeaders();
        var bytes = JpegSample.Download(preset, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return File(bytes, "application/pdf", filename);
    }

    public Task<IActionResult> OnGetSaveGrayAsync() => SaveImageAsync(JpegAsyncSample.Preset.Gray, PdfContentCompression.None);
    public Task<IActionResult> OnGetSaveGrayFlateAsync() => SaveImageAsync(JpegAsyncSample.Preset.Gray, PdfContentCompression.Flate);
    public Task<IActionResult> OnGetSaveRgbAsync() => SaveImageAsync(JpegAsyncSample.Preset.Rgb, PdfContentCompression.None);
    public Task<IActionResult> OnGetSaveRgbFlateAsync() => SaveImageAsync(JpegAsyncSample.Preset.Rgb, PdfContentCompression.Flate);
    public Task<IActionResult> OnGetSaveReuseAsync() => SaveImageAsync(JpegAsyncSample.Preset.Reuse, PdfContentCompression.None);
    public Task<IActionResult> OnGetSaveReuseFlateAsync() => SaveImageAsync(JpegAsyncSample.Preset.Reuse, PdfContentCompression.Flate);
    public Task<IActionResult> OnGetSaveMixedAsync() => SaveImageAsync(JpegAsyncSample.Preset.Mixed, PdfContentCompression.None);
    public Task<IActionResult> OnGetSaveMixedFlateAsync() => SaveImageAsync(JpegAsyncSample.Preset.Mixed, PdfContentCompression.Flate);
    public Task<IActionResult> OnGetJpegInputLimitAsync() => AsyncImageLimit("AddJpegAsync", "MaxInputBytes");
    public Task<IActionResult> OnGetJpegPixelLimitAsync() => AsyncImageLimit("AddJpegAsync", "MaxPixels");
    public Task<IActionResult> OnGetImageOutputLimitAsync() => AsyncImageLimit("SaveAsync", "MaxOutputBytes");
    public async Task<IActionResult> OnGetInspectImageSaveAsync()
    {
        JpegReadinessHeaders();
        var result = await JpegAsyncSample.InspectAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result);
    }
    private async Task<IActionResult> SaveImageAsync(JpegAsyncSample.Preset preset, PdfContentCompression compression)
    {
        JpegReadinessHeaders();
        var bytes = await JpegAsyncSample.GenerateAsync(preset, compression, HttpContext.RequestAborted).ConfigureAwait(false);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return File(bytes, "application/pdf", "fixed-async-images.pdf");
    }
    private async Task<IActionResult> AsyncImageLimit(string operation, string limit)
    {
        JpegReadinessHeaders(); var token = HttpContext.RequestAborted;
        const string feature = "PDF-080";
        try
        {
            if (operation == "SaveAsync")
                _ = await JpegAsyncSample.GenerateAsync(JpegAsyncSample.Preset.Gray, PdfContentCompression.None, token, outputLimit: 1).ConfigureAwait(false);
            else
            {
                await using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxImages = 1,
                    MaxAccountedStorageBytes = 1_048_576, MaxWorkPerOperation = 100_000 });
                _ = await JpegAsyncSample.RegisterAsync(builder, "sample-jpeg-gray.jpg", token,
                    pixels: limit == "MaxPixels" ? 4095 : 4096,
                    inputLimit: limit == "MaxInputBytes" ? 1572 : 4096).ConfigureAwait(false);
            }
            throw new InvalidOperationException("The fixed image unexpectedly passed the selected limit.");
        }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == feature
            && error.Operation == operation && error.LimitName == limit)
        {
            token.ThrowIfCancellationRequested();
            return new JsonResult(new { error.FeatureId, error.Operation, error.LimitName,
                message = "The fixed async image recipe exceeded its configured limit; no partial response is published." })
                { StatusCode = StatusCodes.Status422UnprocessableEntity };
        }
    }

    public Task<IActionResult> OnGetReadGrayAsync() => ReadImageAsync("gray");
    public Task<IActionResult> OnGetReadRgbAsync() => ReadImageAsync("rgb");
    public Task<IActionResult> OnGetReadRepeatedAsync() => ReadImageAsync("repeated");
    public Task<IActionResult> OnGetReadFormAsync() => ReadImageAsync("form");
    public Task<IActionResult> OnGetReadMixedAsync() => ReadImageAsync("mixed-filtered");
    public async Task<IActionResult> OnGetReaderPixelLimitAsync()
    {
        JpegReadinessHeaders();
        try
        {
            _ = await ReadFixedImageAsync("gray", HttpContext.RequestAborted, 4095).ConfigureAwait(false);
            throw new InvalidOperationException("The fixed image unexpectedly passed the pixel limit.");
        }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
            && error.Operation == "OpenAsync" && error.LimitName == "MaxImagePixels")
        {
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            return new JsonResult(new { error.FeatureId, error.Operation, error.LimitName,
                message = "The 64 by 64 fixed source exceeds the 4095 pixel structural limit; no partial result." })
                { StatusCode = StatusCodes.Status422UnprocessableEntity };
        }
    }
    private async Task<IActionResult> ReadImageAsync(string preset)
    {
        JpegReadinessHeaders();
        var text = await ReadFixedImageAsync(preset, HttpContext.RequestAborted).ConfigureAwait(false);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(new { preset, structuralOnly = true, text = text.Text, glyphs = text.Glyphs });
    }
    private static async Task<PdfPageText> ReadFixedImageAsync(string preset, CancellationToken token, long maxPixels = 4096)
    {
        token.ThrowIfCancellationRequested();
        PdfPageText text;
        await using (var source = typeof(VectorPathsModel).Assembly.GetManifestResourceStream("sample-image/" + preset + ".pdf")
            ?? throw new InvalidOperationException("The fixed image PDF fixture is missing."))
        {
            await using (var document = await PdfDocument.OpenAsync(source, new PdfOpenOptions {
                LeaveOpen = true, MaxInputBytes = 65_536, MaxPages = 1, MaxImageDimension = 64,
                MaxImagePixels = maxPixels, MaxImageEncodedBytes = 4096, MaxImageResources = 1,
                MaxImageMarkers = 1024, MaxAccountedStorageBytes = 16_777_216, MaxWorkPerOperation = 1_000_000 }, token).ConfigureAwait(false))
                text = await document.GetPageTextAsync(0, new PdfTextExtractionOptions {
                    MaxTextCodeUnits = 64, MaxGlyphs = 64 }, token).ConfigureAwait(false);
        }
        token.ThrowIfCancellationRequested();
        return text; // Detached data after awaited document/source disposal; no image pixels.
    }

    public IActionResult OnGetDescribe()
    {
        JpegReadinessHeaders();
        var token = HttpContext.RequestAborted;
        var gray = JpegSample.Describe(JpegSample.Preset.Gray, token);
        var rgb = JpegSample.Describe(JpegSample.Preset.Rgb, token);
        var reuse = JpegSample.Describe(JpegSample.Preset.Reuse, token);
        token.ThrowIfCancellationRequested();
        return new JsonResult(new {
            status = "implemented — verification deferred", structuralOnly = true,
            presets = new[] { gray, rgb, reuse },
            inputFixtures = new[] {
                new { name = "Derived RGB input", url = "/fixtures/i14/rgb-candidate-64x64-jfif102.jpg",
                    declaredComponents = 3 },
                new { name = "Derived gray input", url = "/fixtures/i14/gray-candidate-64x64-jfif102.jpg",
                    declaredComponents = 1 }
            },
            inputProvenanceUrl = "/fixtures/i14/PROVENANCE.md",
            unavailable = "No payload-preservation proof, decoded pixels, OCR or offline PDF preview."
        }) { ContentType = "application/json; charset=utf-8" };
    }

    private void JpegReadinessHeaders()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
    }


    public IActionResult OnGetTextDownload() => TextDownload(PdfContentCompression.None);
    public IActionResult OnGetTextFlateDownload() => TextDownload(PdfContentCompression.Flate);
    private IActionResult TextDownload(PdfContentCompression compression)
    {
        var bytes = TextSample.Download(compression, HttpContext.RequestAborted, stateRecipe: true);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return File(bytes, "application/pdf", "text-graphics-state.pdf");
    }

    public IActionResult OnGetCommandLimit()
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxContentCommandsPerPage = 1 });
        var page = builder.AddPage(new PdfPageSize(100, 100));
        page.MoveTo(0, 0, HttpContext.RequestAborted);
        try
        {
            page.LineTo(1, 1, HttpContext.RequestAborted);
        }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" &&
            error.Operation == "LineTo" && error.LimitName == "MaxContentCommandsPerPage")
        {
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            Response.Headers.XContentTypeOptions = "nosniff";
            Response.Headers.CacheControl = "no-store";
            return new ContentResult { StatusCode = StatusCodes.Status422UnprocessableEntity,
                ContentType = "text/plain", Content = "The drawing exceeds the sample command limit." };
        }
        throw new InvalidOperationException("The fixed command limit unexpectedly allowed the drawing.");
    }

    public IActionResult OnGetInspect()
    {
        using var source = new MemoryStream(Limit);
        WritePreset(source, HttpContext.RequestAborted);
        source.Position = 0;
        PdfPageInfo page;
        using (var reader = PdfDocument.Open(source,
            new PdfOpenOptions { MaxInputBytes = Limit, LeaveOpen = true }, HttpContext.RequestAborted))
        {
            page = reader.GetPageInfo(0, HttpContext.RequestAborted);
        }
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return new JsonResult(new { preset = "Vector paths", pageCount = 1,
            pages = new[] { new { pageIndex = 0, mediaBox = page.MediaBox } } });
    }

    public IActionResult OnGetDownload()
    {
        using var output = new MemoryStream(Limit);
        WritePreset(output, HttpContext.RequestAborted);
        var bytes = output.ToArray();
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return File(bytes, "application/pdf", "vector-paths.pdf");
    }

    private static void WritePreset(Stream output, CancellationToken cancellationToken)
    {
        using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new PdfPageSize(100, 100));
        void Square(decimal left, decimal bottom, decimal right, decimal top)
        {
            page.MoveTo(left, bottom, cancellationToken);
            page.LineTo(right, bottom, cancellationToken);
            page.LineTo(right, top, cancellationToken);
            page.LineTo(left, top, cancellationToken);
            page.ClosePath(cancellationToken);
        }
        Square(5, 5, 40, 40); Square(15, 15, 30, 30);
        page.Fill(PdfFillRule.Nonzero, cancellationToken);
        Square(55, 5, 90, 40); Square(65, 15, 80, 30);
        page.Fill(PdfFillRule.EvenOdd, cancellationToken);
        page.MoveTo(5, 55, cancellationToken);
        page.CurveTo(5, 85, 40, 85, 40, 55, cancellationToken);
        page.Stroke(cancellationToken);
        page.SaveGraphicsState(cancellationToken);
        page.Transform(1, 0, 0, 1, 50, 50, cancellationToken);
        Square(10, 10, 30, 30); page.Clip(PdfFillRule.Nonzero, cancellationToken);
        Square(0, 0, 40, 40); page.Fill(PdfFillRule.Nonzero, cancellationToken);
        page.RestoreGraphicsState(cancellationToken);
        page.MoveTo(85, 85, cancellationToken);
        page.LineTo(95, 85, cancellationToken);
        page.LineTo(95, 95, cancellationToken);
        page.ClosePath(cancellationToken); page.Fill(PdfFillRule.Nonzero, cancellationToken);
        page.EndPath(cancellationToken);
        builder.Save(output, new PdfSaveOptions { MaxOutputBytes = Limit, LeaveOpen = true }, cancellationToken);
    }
}
