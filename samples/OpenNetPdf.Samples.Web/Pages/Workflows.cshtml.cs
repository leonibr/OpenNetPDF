using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class WorkflowsModel : PageModel
{
    public void OnGet() => Headers();
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
    private static bool Select(string workflow, string embedding, out PdfFontEmbeddingMode mode)
    {
        mode = embedding == "subset" ? PdfFontEmbeddingMode.Subset : PdfFontEmbeddingMode.Full;
        return PageImportSample.IsWorkflow(workflow) && embedding is "full" or "subset";
    }
    public async Task<IActionResult> OnGetDownloadAsync(string workflow = "async", string embedding = "subset", bool compressed = false)
    {
        Headers(); if (!Select(workflow, embedding, out var mode)) return BadRequest("Choose sync, async or scratch and full or subset.");
        var token = HttpContext.RequestAborted;
        var result = await PageImportSample.StreamWorkflow(workflow, mode, compressed, token);
        token.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "fixed-stream-workflow.pdf");
    }
    public async Task<IActionResult> OnGetDescribeAsync(string workflow = "async", string embedding = "subset", bool compressed = false)
    {
        Headers(); if (!Select(workflow, embedding, out var mode)) return BadRequest("Choose sync, async or scratch and full or subset.");
        var token = HttpContext.RequestAborted;
        var result = await PageImportSample.StreamWorkflow(workflow, mode, compressed, token);
        token.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
}
