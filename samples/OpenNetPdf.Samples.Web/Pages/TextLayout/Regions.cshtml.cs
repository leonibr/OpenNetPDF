using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.TextLayout;

public sealed class RegionsModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "geometry-0", string region = "partial", bool asynchronous = true, bool display = false)
    {
        Headers();
        if (Array.IndexOf(TextRegionSample.Recipes, recipe) < 0 || Array.IndexOf(TextRegionSample.Regions, region) < 0) return NotFound();
        var result = await TextRegionSample.Run(recipe, region, asynchronous, display, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result);
    }
    public async Task<IActionResult> OnGetControlAsync(bool asynchronous = true)
    {
        Headers();
        var result = await TextRegionSample.WorkControl(asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result) { StatusCode = 422 };
    }
}
