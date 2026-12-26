using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class ProductWorkflowModel : PageModel
{
    public void OnGet() => Headers();
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
    private static bool Select(string preset, string embedding, out PdfFontEmbeddingMode mode)
    {
        mode = embedding == "subset" ? PdfFontEmbeddingMode.Subset : PdfFontEmbeddingMode.Full;
        return (preset is "merge" or "split") && (embedding is "full" or "subset");
    }
    public Task<IActionResult> OnGetDownloadAsync(string preset = "merge", string embedding = "subset")
        => Download(preset, embedding, false);
    public Task<IActionResult> OnGetSaveAsync(string preset = "merge", string embedding = "subset")
        => Download(preset, embedding, true);
    private async Task<IActionResult> Download(string preset, string embedding, bool asynchronous)
    {
        Headers();
        if (!Select(preset, embedding, out var mode)) return BadRequest("Choose merge or split, and full or subset.");
        var result = await P1WorkflowSample.Run(mode, preset == "split", asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return File(result.Pdf, "application/pdf", preset == "split" ? "fixed-invoice-split.pdf" : "fixed-product-workflow.pdf");
    }
    public async Task<IActionResult> OnGetDescribeAsync(string preset = "merge", string embedding = "subset", bool asynchronous = false)
    {
        Headers();
        if (!Select(preset, embedding, out var mode)) return BadRequest("Choose merge or split, and full or subset.");
        var result = await P1WorkflowSample.Run(mode, preset == "split", asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result.Description);
    }
}
