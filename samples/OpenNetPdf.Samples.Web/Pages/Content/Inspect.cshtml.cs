using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Content;

public sealed class InspectModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }

    public void OnGet() => Headers();

    public async Task<IActionResult> OnGetReportAsync(string recipe = "authored", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(ContentInventorySample.Recipes, recipe) < 0) return NotFound();
        var result = await ContentInventorySample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }

    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "authored", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(ContentInventorySample.Recipes, recipe) < 0) return NotFound();
        var result = await ContentInventorySample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return File(result.Pdf, "application/pdf", "content-inventory.pdf");
    }
}
