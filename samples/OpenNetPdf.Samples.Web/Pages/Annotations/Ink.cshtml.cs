using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Annotations;

public sealed class InkModel : PageModel
{
    private void Headers()
    { HttpContext.RequestAborted.ThrowIfCancellationRequested(); Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff"; }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "strokes", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationInkSample.Recipes, recipe) < 0) return NotFound();
        var result = await AnnotationInkSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "strokes", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationInkSample.Recipes, recipe) < 0) return NotFound();
        var result = await AnnotationInkSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "fixed-ink-annotations.pdf");
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "no-strokes", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationInkSample.Controls, control) < 0) return NotFound();
        var result = await AnnotationInkSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
