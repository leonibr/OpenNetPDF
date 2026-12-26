using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Optimization;

public sealed class LosslessModel(RasterSampleAdmission admission) : PageModel
{
    private void Headers() {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "jpeg-equal", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(LosslessOptimizationSample.Recipes, recipe) < 0) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try {
            using var result = await LosslessOptimizationSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
        }
        finally { admission.Exit(); }
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "jpeg-equal", string variant = "second", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(LosslessOptimizationSample.Recipes, recipe) < 0 || variant is not ("baseline" or "first" or "second")) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try {
            using var result = await LosslessOptimizationSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
            var bytes = result.Bytes(variant); Response.ContentType = "application/pdf"; Response.ContentLength = bytes.Length;
            Response.Headers.ContentDisposition = "attachment; filename=\"fixed-lossless-" + variant + ".pdf\"";
            await Response.Body.WriteAsync(bytes, HttpContext.RequestAborted); return new EmptyResult();
        }
        finally { admission.Exit(); }
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "objects-cap", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(LosslessOptimizationSample.Controls, control) < 0) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try { return new JsonResult(await LosslessOptimizationSample.Control(control, asynchronous, HttpContext.RequestAborted)); }
        finally { admission.Exit(); }
    }
}
