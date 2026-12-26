using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Assets;

public sealed class ImagesModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "ordinary", bool decoded = false, bool asynchronous = true, bool samples = false)
    {
        Headers(); if (!AssetImageSample.Recipes.Any(item => item.Id == recipe)) return NotFound();
        var result = await AssetImageSample.Run(recipe, decoded, asynchronous, HttpContext.RequestAborted, samples: samples);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "ordinary", bool decoded = false, bool asynchronous = true, int? assetIndex = null, bool samples = false)
    {
        Headers(); if (!AssetImageSample.Recipes.Any(item => item.Id == recipe)) return NotFound();
        if (assetIndex is < 0 or >= 128) return NotFound();
        try
        {
            var result = await AssetImageSample.Run(recipe, decoded, asynchronous, HttpContext.RequestAborted, assetIndex, samples);
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            return File(result.Payload, "application/octet-stream", samples ? "asset-samples.bin" : decoded ? "asset-transport-decoded.bin" : "asset-encoded.bin");
        }
        catch (ArgumentOutOfRangeException error) when (error.ParamName == "assetIndex") { return NotFound(); }
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "foreign", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AssetImageSample.Controls, control) < 0) return NotFound();
        var result = await AssetImageSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
