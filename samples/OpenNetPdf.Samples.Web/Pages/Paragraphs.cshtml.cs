using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using OpenNetPdf.Layout;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class ParagraphsModel : PageModel
{
    public void OnGet() => Headers();
    private void Headers()
    { HttpContext.RequestAborted.ThrowIfCancellationRequested(); Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff"; }
    private static bool Select(string preset, string embedding, out PdfFontEmbeddingMode mode)
    { mode = embedding == "subset" ? PdfFontEmbeddingMode.Subset : PdfFontEmbeddingMode.Full; return ParagraphSample.IsPreset(preset) && embedding is "full" or "subset"; }
    public async Task<IActionResult> OnGetDescribeAsync(string preset = "wrap", string embedding = "full")
    {
        Headers(); if (!Select(preset, embedding, out var mode)) return BadRequest("Choose a fixed preset and full or subset.");
        try { var result = await ParagraphSample.Describe(preset, mode, HttpContext.RequestAborted); HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result); }
        catch (PdfParagraphLayoutException e) when (preset == "overwide" && e.Reason == "WordTooWide" && e.ParagraphIndex == 0 && e.InputOffset == 0 && e.WordIndex == 0)
        { return Overflow(e); }
    }
    public async Task<IActionResult> OnGetDownloadAsync(string preset = "wrap", string embedding = "full")
    {
        Headers(); if (!Select(preset, embedding, out var mode)) return BadRequest("Choose a fixed preset and full or subset.");
        try { var bytes = await ParagraphSample.Download(preset, mode, HttpContext.RequestAborted); HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(bytes, "application/pdf", "fixed-paragraph-layout.pdf"); }
        catch (PdfParagraphLayoutException e) when (preset == "overwide" && e.Reason == "WordTooWide" && e.ParagraphIndex == 0 && e.InputOffset == 0 && e.WordIndex == 0)
        { return Overflow(e); }
    }
    public async Task<IActionResult> OnGetLineLimitAsync()
    {
        Headers();
        try { _ = await ParagraphSample.Describe("wrap", PdfFontEmbeddingMode.Full, HttpContext.RequestAborted, quota: true); }
        catch (PdfException e) when (e.Code == "ResourceLimitExceeded" && e.FeatureId == "PDF-080" && e.Operation == "PlanParagraphs" && e.LimitName == "MaxLines")
        { HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(new { e.Code, e.FeatureId, e.Operation, e.LimitName, verification = "deferred", message = "The fixed line quota refused planning; no PDF was published." }) { StatusCode = 422 }; }
        throw new InvalidOperationException("The fixed line-limit recipe unexpectedly succeeded.");
    }
    private IActionResult Overflow(PdfParagraphLayoutException e)
    { HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(new { e.Reason, e.ParagraphIndex, e.InputOffset, e.WordIndex, verification = "deferred", message = "The fixed word is too wide; no PDF was published." }) { StatusCode = 422 }; }
}
