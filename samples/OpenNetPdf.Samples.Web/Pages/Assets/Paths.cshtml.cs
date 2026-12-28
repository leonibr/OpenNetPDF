using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Assets;

public sealed class PathsModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "mixed", bool asynchronous = true, bool allKinds = false, bool download = false)
    {
        Headers(); if (Array.IndexOf(AssetPathSample.Recipes, recipe) < 0) return NotFound();
        var result = await AssetPathSample.Run(recipe, asynchronous, allKinds, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        if (download) Response.Headers.ContentDisposition = "attachment; filename=path-assets.json";
        return new JsonResult(result);
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "segments-cap", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AssetPathSample.Controls, control) < 0) return NotFound();
        var result = await AssetPathSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
