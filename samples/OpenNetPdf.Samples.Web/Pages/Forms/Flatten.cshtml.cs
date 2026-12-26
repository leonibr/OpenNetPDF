using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Forms;

public sealed class FlattenModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "remove", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(FormFlattenSample.Recipes, recipe) < 0) return NotFound();
        var result = await FormFlattenSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "remove", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(FormFlattenSample.Recipes, recipe) < 0) return NotFound();
        var result = await FormFlattenSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "flattened-form.pdf");
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "unknown-field", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(FormFlattenSample.Controls, control) < 0) return NotFound();
        var result = await FormFlattenSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
