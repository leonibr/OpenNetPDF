using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.TextLayout;

public sealed class PatternsModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "longest", bool asynchronous = true)
    {
        Headers(); if (!TextPatternSample.Recipes.Any(item => item.Id == recipe)) return NotFound();
        var result = await TextPatternSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result);
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "work-cap", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(TextPatternSample.Controls, control) < 0) return NotFound();
        var result = await TextPatternSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
