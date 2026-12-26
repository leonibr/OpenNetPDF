using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Forms;

public sealed class AssemblyModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "all-types", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(FormAssemblySample.Recipes, recipe) < 0) return NotFound();
        var result = await FormAssemblySample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "all-types", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(FormAssemblySample.Recipes, recipe) < 0) return NotFound();
        var result = await FormAssemblySample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "form-lifecycle.pdf");
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "partial-field", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(FormAssemblySample.Controls, control) < 0) return NotFound();
        var result = await FormAssemblySample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
