using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Render;

public sealed class PngModel(RasterSampleAdmission admission) : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    private static bool Known(string recipe) => Array.IndexOf(RasterPngSample.Recipes, recipe) >= 0;

    public async Task<IActionResult> OnGetReportAsync(string recipe = "combined", bool asynchronous = true, bool asynchronousOutput = false)
    {
        Headers(); if (!Known(recipe)) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try {
            var result = await RasterPngSample.Run(recipe, asynchronous, HttpContext.RequestAborted, asynchronousOutput);
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
        }
        finally { admission.Exit(); }
    }

    public async Task<IActionResult> OnGetControlAsync(string control = "output-cap", bool asynchronous = true, bool asynchronousOutput = false)
    {
        Headers(); if (Array.IndexOf(RasterPngSample.Controls, control) < 0) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try {
            var result = await RasterPngSample.Control(control, asynchronous, HttpContext.RequestAborted, asynchronousOutput);
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
        }
        finally { admission.Exit(); }
    }

    public async Task<IActionResult> OnGetPngAsync(string recipe = "combined", bool asynchronous = true, bool asynchronousOutput = false)
    {
        Headers(); if (!Known(recipe)) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try {
            var result = await RasterPngSample.Run(recipe, asynchronous, HttpContext.RequestAborted, asynchronousOutput);
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Png, "image/png");
        }
        finally { admission.Exit(); }
    }
}
