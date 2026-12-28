using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Signatures;

public sealed class SignModel(RasterSampleAdmission admission) : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    private static bool Known(string recipe) => Array.IndexOf(SignatureSigningSample.Recipes, recipe) >= 0;
    public async Task<IActionResult> OnGetReportAsync(string recipe = "native", bool asynchronous = true)
    {
        Headers(); if (!Known(recipe)) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        SignatureSigningSample.Result? result = null;
        try
        {
            result = await SignatureSigningSample.Run(recipe, asynchronous, HttpContext.RequestAborted).ConfigureAwait(false);
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
        }
        finally { if (result is not null) Array.Clear(result.Pdf); admission.Exit(); }
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "native", bool asynchronous = true)
    {
        Headers(); if (!Known(recipe)) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        SignatureSigningSample.Result? result = null;
        try
        {
            result = await SignatureSigningSample.Run(recipe, asynchronous, HttpContext.RequestAborted).ConfigureAwait(false);
            Response.ContentType = "application/pdf"; Response.ContentLength = result.Pdf.Length;
            Response.Headers.ContentDisposition = "attachment; filename=\"approval-signing-teaching-output.pdf\"";
            await Response.Body.WriteAsync(result.Pdf, HttpContext.RequestAborted).ConfigureAwait(false);
            return new EmptyResult();
        }
        finally { if (result is not null) Array.Clear(result.Pdf); admission.Exit(); }
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "provider-key", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(SignatureSigningSample.Controls, control) < 0) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            var result = await SignatureSigningSample.Control(control, asynchronous, HttpContext.RequestAborted).ConfigureAwait(false);
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result);
        }
        finally { admission.Exit(); }
    }
}
