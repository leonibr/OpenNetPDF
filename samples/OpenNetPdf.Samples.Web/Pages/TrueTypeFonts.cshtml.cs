using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class TrueTypeFontsModel : PageModel
{
    public Task<IActionResult> OnGetFontFullDownload(bool ascii95 = false)
        => SubsetDownload(PdfFontEmbeddingMode.Full, false, ascii95);
    public Task<IActionResult> OnGetFontSubsetDownload(bool ascii95 = false)
        => SubsetDownload(PdfFontEmbeddingMode.Subset, false, ascii95);
    public Task<IActionResult> OnGetFontFullAsyncDownload(bool ascii95 = false)
        => SubsetDownload(PdfFontEmbeddingMode.Full, true, ascii95);
    public Task<IActionResult> OnGetFontSubsetAsyncDownload(bool ascii95 = false)
        => SubsetDownload(PdfFontEmbeddingMode.Subset, true, ascii95);

    public IActionResult OnGetSubsettingDescribe()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); SubsetHeaders();
        return new JsonResult(new { status = "implemented — verification deferred", recipe = "H i:j;",
            alternative = "ASCII95", defaultEmbeddingMode = "Full", inputLimit = 65536,
            subsetLimit = 65536, depthLimit = 64, edgeLimit = 4096, outputLimit = FontSubsetSample.OutputLimit,
            limitations = "Static TrueType printable ASCII; stable GIDs, complete metrics, no shaping/fallback. Output correctness, compatibility and size benefits are unverified." });
    }
    public async Task<IActionResult> OnGetSubsettingBudgetLimit()
    {
        try { await FontSubsetSample.Download(PdfFontEmbeddingMode.Subset, false, false, HttpContext.RequestAborted, 1); }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" &&
            error.Operation == "Save" && error.LimitName == "MaxSubsetBytes")
        {
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); SubsetHeaders();
            return new ContentResult { StatusCode = 422, ContentType = "text/plain",
                Content = "The subset exceeds the fixed sample subset-byte limit." };
        }
        throw new InvalidOperationException("The fixed subset-byte limit unexpectedly allowed the font.");
    }
    private async Task<IActionResult> SubsetDownload(PdfFontEmbeddingMode mode, bool asynchronous, bool ascii95)
    {
        var bytes = await FontSubsetSample.Download(mode, asynchronous, ascii95, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); SubsetHeaders();
        return File(bytes, "application/pdf", mode == PdfFontEmbeddingMode.Subset ? "font-subset.pdf" : "font-full.pdf");
    }
    private void SubsetHeaders()
    { Response.Headers.XContentTypeOptions = "nosniff"; Response.Headers.CacheControl = "no-store"; }

    public IActionResult OnGetByteLimit()
    {
        try { TextSample.ByteLimit(HttpContext.RequestAborted); }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" &&
            error.FeatureId == "PDF-080" && error.Operation == "EmbedTrueTypeFont" && error.LimitName == "MaxInputBytes")
        {
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            Response.Headers.XContentTypeOptions = "nosniff";
            Response.Headers.CacheControl = "no-store";
            return new ContentResult { StatusCode = StatusCodes.Status422UnprocessableEntity,
                ContentType = "text/plain", Content = "The font exceeds the sample input-byte limit." };
        }
        throw new InvalidOperationException("The fixed font byte limit unexpectedly allowed the font.");
    }

    public IActionResult OnGetRepertoireRefusal()
    {
        try { TextSample.RepertoireRefusal(HttpContext.RequestAborted); }
        catch (PdfException error) when (error.Code == "UnsupportedFeature" &&
            error.FeatureId == "PDF-012" && error.Operation == "DrawText")
        {
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            Response.Headers.XContentTypeOptions = "nosniff";
            Response.Headers.CacheControl = "no-store";
            return new ContentResult { StatusCode = StatusCodes.Status422UnprocessableEntity,
                ContentType = "text/plain", Content = "The text is outside the sample character repertoire." };
        }
        throw new InvalidOperationException("The fixed repertoire refusal unexpectedly allowed the text.");
    }

    public IActionResult OnGetDescribe()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return new JsonResult(new { label = "Printable Latin", pageCount = 1,
            mediaBox = new { left = 0, bottom = 0, right = 612, top = 792 },
            position = new { x = 40, y = 700 }, fontSize = 8, codeUnitCount = 95,
            fontName = "ABeeZee-Regular", fontSha256 = "2901C8DF256648CC2BB2E3AFB381CB8D28E65ED3DBE11DE20695AE4D5FFDEDA9",
            fullProgramBytes = 46016,
            limitations = "Original Full-only baseline recipe; printable Basic Latin only. See SubsettingDescribe for the unverified explicit Full/Subset recipes. No shaping, fallback, or text reading API." });
    }

    public IActionResult OnGetDownload()
        => Download(PdfContentCompression.None);

    public IActionResult OnGetFlateDownload()
        => Download(PdfContentCompression.Flate);

    private IActionResult Download(PdfContentCompression compression)
    {
        var token = HttpContext.RequestAborted;
        var bytes = TextSample.Download(compression, token);
        token.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return File(bytes, "application/pdf", "printable-latin.pdf");
    }
}
