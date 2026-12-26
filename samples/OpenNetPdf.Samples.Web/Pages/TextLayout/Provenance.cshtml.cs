using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.TextLayout;

public sealed class ProvenanceModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }

    public void OnGet() => Headers();

    public async Task<IActionResult> OnGetReportAsync(string recipe = "forms", bool asynchronous = true, bool display = false)
    {
        Headers(); if (Array.IndexOf(TextLayoutProvenanceSample.Recipes, recipe) < 0) return NotFound();
        var result = await TextLayoutProvenanceSample.Run(recipe, asynchronous, display, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result);
    }

    public async Task<IActionResult> OnGetControlAsync(string control, bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(TextLayoutProvenanceSample.Controls, control) < 0) return NotFound();
        var result = await TextLayoutProvenanceSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
