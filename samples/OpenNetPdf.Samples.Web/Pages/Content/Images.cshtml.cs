using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Content;

public sealed class ImagesModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "copied-replace", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(ContentImageSample.Recipes, recipe) < 0) return NotFound();
        var result = await ContentImageSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "copied-replace", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(ContentImageSample.Recipes, recipe) < 0) return NotFound();
        var result = await ContentImageSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "edited-image.pdf");
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "foreign-image", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(ContentImageSample.Controls, control) < 0) return NotFound();
        var result = await ContentImageSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
