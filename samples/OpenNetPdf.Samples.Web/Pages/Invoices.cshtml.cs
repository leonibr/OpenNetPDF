using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using OpenNetPdf.Layout;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class InvoicesModel : PageModel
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
        return InvoiceSample.IsPreset(preset) && embedding is "full" or "subset";
    }
    public async Task<IActionResult> OnGetDownloadAsync(string preset = "multipage", string embedding = "subset")
    {
        Headers(); if (!Select(preset, embedding, out var mode)) return BadRequest("Choose a fixed preset and full or subset.");
        try
        {
            var bytes = await InvoiceSample.Download(preset, mode, HttpContext.RequestAborted);
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            return File(bytes, "application/pdf", preset == "small"
                ? "professional-invoice-sample.pdf" : "fixed-layout-sample.pdf");
        }
        catch (PdfTableLayoutException error) when (preset == "oversized" && error.Reason == "RowTooTall" && error.RowIndex == 0)
        { return Oversized(error); }
    }
    public async Task<IActionResult> OnGetDescribeAsync(string preset = "multipage", string embedding = "subset")
    {
        Headers(); if (!Select(preset, embedding, out var mode)) return BadRequest("Choose a fixed preset and full or subset.");
        try
        {
            var result = await InvoiceSample.Describe(preset, mode, HttpContext.RequestAborted);
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result);
        }
        catch (PdfTableLayoutException error) when (preset == "oversized" && error.Reason == "RowTooTall" && error.RowIndex == 0)
        { return Oversized(error); }
    }
    public async Task<IActionResult> OnGetRowLimitAsync()
    {
        Headers();
        try { _ = await InvoiceSample.Describe("multipage", PdfFontEmbeddingMode.Subset, HttpContext.RequestAborted, rowQuota: true); }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
            && error.Operation == "PlanTableReport" && error.LimitName == "MaxRows")
        {
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            return new JsonResult(new { error.Code, error.FeatureId, error.Operation, error.LimitName,
                verification = "deferred", message = "The fixed row quota refused planning; no PDF was published." }) { StatusCode = 422 };
        }
        throw new InvalidOperationException("The fixed row-limit recipe unexpectedly succeeded.");
    }
    private IActionResult Oversized(PdfTableLayoutException error)
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(new { error.Reason, error.RowIndex, error.CellIndex, error.InputOffset, error.BlockKind,
            verification = "deferred", message = "The fixed row cannot fit a fresh page; no PDF was published." }) { StatusCode = 422 };
    }
}
