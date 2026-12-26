using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Content;

public sealed class AssemblyModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "catalog-lifecycle", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(ContentAssemblySample.Recipes, recipe) < 0) return NotFound();
        var result = await ContentAssemblySample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "catalog-lifecycle", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(ContentAssemblySample.Recipes, recipe) < 0) return NotFound();
        var result = await ContentAssemblySample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "content-lifecycle.pdf");
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "unmapped-rollback", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(ContentAssemblySample.Controls, control) < 0) return NotFound();
        var result = await ContentAssemblySample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
