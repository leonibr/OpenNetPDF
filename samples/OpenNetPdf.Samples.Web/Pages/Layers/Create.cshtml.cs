using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Layers;

public sealed class CreateModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }

    public void OnGet() => Headers();

    public async Task<IActionResult> OnGetReportAsync(string recipe = "markers", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(LayerAuthoringSample.Recipes, recipe) < 0) return NotFound();
        var result = await LayerAuthoringSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result.Description);
    }

    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "markers", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(LayerAuthoringSample.Recipes, recipe) < 0) return NotFound();
        var result = await LayerAuthoringSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return File(result.Pdf, "application/pdf", "layers-created.pdf");
    }

    public async Task<IActionResult> OnGetControlAsync(string control, bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(LayerAuthoringSample.Controls, control) < 0) return NotFound();
        var result = await LayerAuthoringSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result) { StatusCode = 422 };
    }
}
