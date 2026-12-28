using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Security;

public sealed class SignatureRevocationProviderModel(RasterSampleAdmission admission) : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "ocsp-echo", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(SignatureRevocationProviderSample.Recipes, recipe) < 0) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            var report = await SignatureRevocationProviderSample.Run(recipe, asynchronous, HttpContext.RequestAborted).ConfigureAwait(false);
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(report);
        }
        finally { admission.Exit(); }
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "calls-cap", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(SignatureRevocationProviderSample.Controls, control) < 0) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            var report = await SignatureRevocationProviderSample.Control(control, asynchronous, HttpContext.RequestAborted).ConfigureAwait(false);
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(report);
        }
        finally { admission.Exit(); }
    }
}
