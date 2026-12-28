using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Layers;

public sealed class AssemblyModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }

    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "merge-lifecycle", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(LayerAssemblySample.Recipes, recipe) < 0) return NotFound();
        var result = await LayerAssemblySample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }

    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "merge-lifecycle", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(LayerAssemblySample.Recipes, recipe) < 0) return NotFound();
        var result = await LayerAssemblySample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "layers-assembled.pdf");
    }

    public async Task<IActionResult> OnGetControlAsync(string control = "intent-conflict", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(LayerAssemblySample.Controls, control) < 0) return NotFound();
        var result = await LayerAssemblySample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
