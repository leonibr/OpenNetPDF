using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class PageEditsModel : PageModel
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
        return PageEditsSample.IsPreset(preset) && embedding is "full" or "subset";
    }
    public Task<IActionResult> OnGetDownloadAsync(string preset = "reorder", string embedding = "subset")
        => Download(preset, embedding, asynchronous: false);
    public Task<IActionResult> OnGetSaveAsync(string preset = "reorder", string embedding = "subset")
        => Download(preset, embedding, asynchronous: true);
    private async Task<IActionResult> Download(string preset, string embedding, bool asynchronous)
    {
        Headers(); if (!Select(preset, embedding, out var mode)) return BadRequest("Choose a fixed preset and full or subset.");
        var bytes = await PageEditsSample.Download(preset, mode, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(bytes, "application/pdf", "fixed-page-edits.pdf");
    }
    public async Task<IActionResult> OnGetDescribeAsync(string preset = "reorder", string embedding = "subset")
    {
        Headers(); if (!Select(preset, embedding, out var mode)) return BadRequest("Choose a fixed preset and full or subset.");
        var result = await PageEditsSample.Describe(preset, mode, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result);
    }
    public async Task<IActionResult> OnGetRemovedHandleAsync()
    {
        Headers(); await PageEditsSample.RemovedHandle(HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(new { verification = "deferred", operation = "DrawText", error = "InvalidOperationException",
            message = "Drawing through the deliberately removed page handle was refused. The image registration remained reusable." }) { StatusCode = 422 };
    }
    public async Task<IActionResult> OnGetLastPageAsync()
    {
        Headers();
        try { await PageEditsSample.LastPage(HttpContext.RequestAborted); }
        catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-003" && error.Operation == "SaveAsync")
        { return Refused(error, "The final page was removed; SaveAsync refuses an empty document."); }
        throw new InvalidOperationException("The fixed empty-document recipe unexpectedly saved.");
    }
    public async Task<IActionResult> OnGetPageLimitAsync()
    {
        Headers();
        try { await PageEditsSample.PageLimit(HttpContext.RequestAborted); }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
            && error.Operation == "InsertPage" && error.LimitName == "MaxPages")
        { return Refused(error, "The fixed page cap refused the insertion; no PDF was published."); }
        throw new InvalidOperationException("The fixed page-limit recipe unexpectedly inserted.");
    }
    private IActionResult Refused(PdfException error, string message)
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(new { error.Code, error.FeatureId, error.Operation, error.LimitName,
            verification = "deferred", message }) { StatusCode = 422 };
    }
}
