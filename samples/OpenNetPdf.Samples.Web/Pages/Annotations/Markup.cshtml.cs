using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Annotations;

public sealed class MarkupModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }

    public void OnGet() => Headers();

    public async Task<IActionResult> OnGetHighlightReportAsync(string recipe = "highlight", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationHighlightsSample.Recipes, recipe) < 0) return NotFound();
        var result = await AnnotationHighlightsSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }

    public async Task<IActionResult> OnGetHighlightDownloadAsync(string recipe = "highlight", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationHighlightsSample.Recipes, recipe) < 0) return NotFound();
        var result = await AnnotationHighlightsSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "fixed-highlight-annotations.pdf");
    }

    public async Task<IActionResult> OnGetHighlightControlAsync(string control = "clockwise", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationHighlightsSample.Controls, control) < 0) return NotFound();
        var result = await AnnotationHighlightsSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }

    public async Task<IActionResult> OnGetUnderlineReportAsync(string recipe = "baseline", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationUnderlineSample.Recipes, recipe) < 0) return NotFound();
        var result = await AnnotationUnderlineSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }

    public async Task<IActionResult> OnGetUnderlineDownloadAsync(string recipe = "baseline", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationUnderlineSample.Recipes, recipe) < 0) return NotFound();
        var result = await AnnotationUnderlineSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "fixed-underline-annotations.pdf");
    }

    public async Task<IActionResult> OnGetUnderlineControlAsync(string control = "clockwise", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationUnderlineSample.Controls, control) < 0) return NotFound();
        var result = await AnnotationUnderlineSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }

    public async Task<IActionResult> OnGetStrikeOutReportAsync(string recipe = "baseline", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationStrikeOutSample.Recipes, recipe) < 0) return NotFound();
        var result = await AnnotationStrikeOutSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }

    public async Task<IActionResult> OnGetStrikeOutDownloadAsync(string recipe = "baseline", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationStrikeOutSample.Recipes, recipe) < 0) return NotFound();
        var result = await AnnotationStrikeOutSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "fixed-strikeout-annotations.pdf");
    }

    public async Task<IActionResult> OnGetStrikeOutControlAsync(string control = "clockwise", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationStrikeOutSample.Controls, control) < 0) return NotFound();
        var result = await AnnotationStrikeOutSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }

    public async Task<IActionResult> OnGetSquigglyReportAsync(string recipe = "baseline", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationSquigglySample.Recipes, recipe) < 0) return NotFound();
        var result = await AnnotationSquigglySample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }

    public async Task<IActionResult> OnGetSquigglyDownloadAsync(string recipe = "baseline", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationSquigglySample.Recipes, recipe) < 0) return NotFound();
        var result = await AnnotationSquigglySample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "fixed-squiggly-annotations.pdf");
    }

    public async Task<IActionResult> OnGetSquigglyControlAsync(string control = "clockwise", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationSquigglySample.Controls, control) < 0) return NotFound();
        var result = await AnnotationSquigglySample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
