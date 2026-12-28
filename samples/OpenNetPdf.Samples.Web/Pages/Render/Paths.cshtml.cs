using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Render;

public sealed class PathsModel(RasterSampleAdmission admission) : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    private bool Known(string recipe) => Array.IndexOf(RasterPathsSample.Recipes, recipe) >= 0;

    public async Task<IActionResult> OnGetReportAsync(string recipe = "combined", bool asynchronous = true)
    {
        Headers(); if (!Known(recipe)) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try {
            using var result = await RasterPathsSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
        }
        finally { admission.Exit(); }
    }

    public async Task<IActionResult> OnGetPixelsAsync(string recipe = "combined", bool asynchronous = true)
    {
        Headers(); if (!Known(recipe)) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try {
            using var result = await RasterPathsSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
            var page = result.Page;
            Response.ContentType = "application/octet-stream";
            Response.ContentLength = checked((long)page.Stride * page.Height);
            Response.Headers["X-Raster-Width"] = page.Width.ToString(CultureInfo.InvariantCulture);
            Response.Headers["X-Raster-Height"] = page.Height.ToString(CultureInfo.InvariantCulture);
            Response.Headers["X-Raster-Format"] = "Rgba32StraightSrgb";
            var row = new byte[page.Stride];
            try {
                for (int at = 0; at < page.Height; at++) {
                    HttpContext.RequestAborted.ThrowIfCancellationRequested();
                    page.CopyRow(at, row);
                    await Response.Body.WriteAsync(row, HttpContext.RequestAborted);
                }
            }
            finally { Array.Clear(row); }
            return new EmptyResult();
        }
        finally { admission.Exit(); }
    }

    public async Task<IActionResult> OnGetControlAsync(string control = "pixels-cap", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(RasterPathsSample.Controls, control) < 0) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try {
            var result = await RasterPathsSample.Control(control, asynchronous, HttpContext.RequestAborted);
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
        }
        finally { admission.Exit(); }
    }

    public async Task<IActionResult> OnGetSourceAsync(string recipe = "combined", bool asynchronous = true)
    {
        Headers(); if (!Known(recipe)) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try {
            var source = await RasterPathsSample.Source(recipe, asynchronous, HttpContext.RequestAborted);
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            return File(source, "application/pdf", "fixed-raster-paths.pdf");
        }
        finally { admission.Exit(); }
    }
}
