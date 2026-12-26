using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Render;

public sealed class TransparencyModel(RasterSampleAdmission admission) : PageModel
{
    private void Headers() {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    private static bool Known(string recipe) => Array.IndexOf(RasterTransparencySample.Recipes, recipe) >= 0;
    public async Task<IActionResult> OnGetReportAsync(string recipe, bool asynchronous = true) {
        Headers(); if (!Known(recipe)) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try {
            using var result = await RasterTransparencySample.Run(recipe, asynchronous, HttpContext.RequestAborted);
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
        }
        finally { admission.Exit(); }
    }
    public async Task<IActionResult> OnGetPixelsAsync(string recipe, bool asynchronous = true) {
        Headers(); if (!Known(recipe)) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try {
            using var result = await RasterTransparencySample.Run(recipe, asynchronous, HttpContext.RequestAborted);
            var page = result.Page; Response.ContentType = "application/octet-stream";
            Response.ContentLength = checked((long)page.Stride * page.Height);
            Response.Headers["X-Raster-Width"] = page.Width.ToString(CultureInfo.InvariantCulture);
            Response.Headers["X-Raster-Height"] = page.Height.ToString(CultureInfo.InvariantCulture);
            Response.Headers["X-Raster-Format"] = "Rgba32StraightSrgb";
            var row = new byte[page.Stride];
            try {
                for (int at = 0; at < page.Height; at++) {
                    HttpContext.RequestAborted.ThrowIfCancellationRequested(); page.CopyRow(at, row);
                    await Response.Body.WriteAsync(row, HttpContext.RequestAborted);
                }
            }
            finally { Array.Clear(row); }
            return new EmptyResult();
        }
        finally { admission.Exit(); }
    }
    public async Task<IActionResult> OnGetSourceAsync(string recipe, bool asynchronous = true) {
        Headers(); if (!Known(recipe)) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try {
            var source = await RasterTransparencySample.Source(recipe, asynchronous, HttpContext.RequestAborted);
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            return File(source.Pdf, "application/pdf", "fixed-raster-transparency.pdf");
        }
        finally { admission.Exit(); }
    }
    public async Task<IActionResult> OnGetControlAsync(string control, bool asynchronous = true) {
        Headers(); if (Array.IndexOf(RasterTransparencySample.Controls, control) < 0) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try {
            var result = await RasterTransparencySample.Control(control, asynchronous, HttpContext.RequestAborted);
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
        }
        finally { admission.Exit(); }
    }
}
