using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class RedactionImagesModel(RasterSampleAdmission admission) : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    private static bool Known(string recipe) => Array.IndexOf(RedactionImageSample.Recipes, recipe) >= 0;
    public async Task<IActionResult> OnGetReportAsync(string recipe = "xobject", bool asynchronous = true)
    {
        Headers(); if (!Known(recipe)) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            using var result = await RedactionImageSample.Run(recipe, asynchronous, HttpContext.RequestAborted).ConfigureAwait(false);
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            return new JsonResult(result.Description);
        }
        finally { admission.Exit(); }
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "xobject", bool asynchronous = true)
    {
        Headers(); if (!Known(recipe)) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            using var result = await RedactionImageSample.Run(recipe, asynchronous, HttpContext.RequestAborted).ConfigureAwait(false);
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            Response.ContentType = "application/pdf";
            Response.ContentLength = result.Bytes.Length;
            Response.Headers.ContentDisposition = "attachment; filename=\"image-redaction-teaching-output.pdf\"";
            await Response.Body.WriteAsync(result.Bytes, HttpContext.RequestAborted).ConfigureAwait(false);
            return new EmptyResult();
        }
        finally { admission.Exit(); }
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "soft-mask", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(RedactionImageSample.Controls, control) < 0) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            var result = await RedactionImageSample.Control(control, asynchronous, HttpContext.RequestAborted).ConfigureAwait(false);
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result);
        }
        finally { admission.Exit(); }
    }
}
