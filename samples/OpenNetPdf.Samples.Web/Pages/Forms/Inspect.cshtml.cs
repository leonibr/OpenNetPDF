using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Forms;

public sealed class InspectModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "all-types", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(FormInventorySample.Recipes, recipe) < 0) return NotFound();
        var result = await FormInventorySample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result);
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "action", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(FormInventorySample.Controls, control) < 0) return NotFound();
        var result = await FormInventorySample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
    public async Task<IActionResult> OnGetPreserveAsync(string recipe = "all-types", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(FormInventorySample.Recipes, recipe) < 0) return NotFound();
        var result = await FormInventorySample.Preserve(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
}
