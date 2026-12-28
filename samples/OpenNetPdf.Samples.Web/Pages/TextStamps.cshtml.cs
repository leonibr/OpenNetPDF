using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class TextStampsModel : PageModel
{
    public void OnGet() => Headers();
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    private static bool Select(string preset, string embedding, out PdfFontEmbeddingMode mode)
    {
        mode = embedding == "subset" ? PdfFontEmbeddingMode.Subset : PdfFontEmbeddingMode.Full;
        return TextStampSample.IsPreset(preset) && embedding is "full" or "subset";
    }
    public Task<IActionResult> OnGetDownloadAsync(string preset = "overlay", string embedding = "subset", bool compressed = false)
        => Download(preset, embedding, false, compressed);
    public Task<IActionResult> OnGetSaveAsync(string preset = "overlay", string embedding = "subset", bool compressed = false)
        => Download(preset, embedding, true, compressed);
    private async Task<IActionResult> Download(string preset, string embedding, bool asynchronous, bool compressed)
    {
        Headers(); if (!Select(preset, embedding, out var mode)) return BadRequest("Choose a fixed preset and full or subset.");
        var bytes = await TextStampSample.Download(preset, mode, asynchronous, HttpContext.RequestAborted, compressed);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return File(bytes, "application/pdf", "fixed-text-stamps.pdf");
    }
    public async Task<IActionResult> OnGetDescribeAsync(string preset = "overlay", string embedding = "subset", bool asynchronous = false, bool compressed = false)
    {
        Headers(); if (!Select(preset, embedding, out var mode)) return BadRequest("Choose a fixed preset and full or subset.");
        var description = await TextStampSample.Describe(preset, mode, asynchronous, HttpContext.RequestAborted, compressed);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(description);
    }
    public async Task<IActionResult> OnGetStampLimitAsync(bool underlay = false)
    {
        Headers();
        try { await TextStampSample.QuotaRefusal(underlay, HttpContext.RequestAborted); }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
            && error.Operation == "AddTextStamp" && error.LimitName == "MaxStampsPerPage")
        {
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            return new JsonResult(new { error.Code, error.FeatureId, error.Operation, error.LimitName,
                verification = "deferred", message = "The fixed one-stamp cap refused the second stamp; no PDF was published." }) { StatusCode = 422 };
        }
        throw new InvalidOperationException("The fixed stamp-quota recipe unexpectedly admitted a second stamp.");
    }
}
