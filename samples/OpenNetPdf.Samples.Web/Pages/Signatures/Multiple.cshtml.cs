using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Signatures;

public sealed class MultipleModel(RasterSampleAdmission admission) : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "native-two", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(SignatureMultipleSample.Recipes, recipe) < 0) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            using var result = await SignatureMultipleSample.Run(recipe, asynchronous, HttpContext.RequestAborted).ConfigureAwait(false);
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
        }
        finally { admission.Exit(); }
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "native-two", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(SignatureMultipleSample.Recipes, recipe) < 0) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            using var result = await SignatureMultipleSample.Run(recipe, asynchronous, HttpContext.RequestAborted).ConfigureAwait(false);
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            Response.ContentType = "application/pdf"; Response.ContentLength = result.Bytes.Length;
            Response.Headers.ContentDisposition = "attachment; filename=\"successive-teaching-approvals.pdf\"";
            await Response.Body.WriteAsync(result.Bytes, HttpContext.RequestAborted).ConfigureAwait(false);
            return new EmptyResult();
        }
        finally { admission.Exit(); }
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "default-policy", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(SignatureMultipleSample.Controls, control) < 0) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            var result = await SignatureMultipleSample.Control(control, asynchronous, HttpContext.RequestAborted).ConfigureAwait(false);
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result);
        }
        finally { admission.Exit(); }
    }
}
