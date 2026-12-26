using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Assets;

public sealed class FontsModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "glyf-subset", bool decoded = false, bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AssetFontSample.Recipes, recipe) < 0) return NotFound();
        var result = await AssetFontSample.Run(recipe, decoded, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "glyf-subset", bool decoded = true, bool asynchronous = true, int? assetIndex = null)
    {
        Headers(); if (Array.IndexOf(AssetFontSample.Recipes, recipe) < 0 || recipe == "nonembedded" || assetIndex is < 0 or >= 128) return NotFound();
        try
        {
            var result = await AssetFontSample.Run(recipe, decoded, asynchronous, HttpContext.RequestAborted, assetIndex);
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            return File(result.Payload, "application/octet-stream", decoded ? "font-program-decoded.bin" : "font-program-encoded.bin");
        }
        catch (ArgumentOutOfRangeException error) when (error.ParamName == "assetIndex") { return NotFound(); }
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "nonembedded", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AssetFontSample.Controls, control) < 0) return NotFound();
        var result = await AssetFontSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
