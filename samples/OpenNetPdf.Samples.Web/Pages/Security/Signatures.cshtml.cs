using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Security;

public sealed class SignaturesModel(RasterSampleAdmission admission) : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    private static bool Known(string recipe) => Array.IndexOf(SignatureInventorySample.Recipes, recipe) >= 0;
    public async Task<IActionResult> OnGetReportAsync(string recipe = "whole-current", bool asynchronous = true)
    {
        Headers(); if (!Known(recipe)) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            var result = await SignatureInventorySample.Run(recipe, asynchronous, HttpContext.RequestAborted);
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result);
        }
        finally { admission.Exit(); }
    }
    public async Task<IActionResult> OnGetSourceAsync(string recipe = "whole-current")
    {
        Headers(); if (!Known(recipe)) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        byte[]? source = null;
        try
        {
            source = SignatureInventorySample.Source(recipe, HttpContext.RequestAborted);
            Response.ContentType = "application/pdf"; Response.ContentLength = source.Length;
            Response.Headers.ContentDisposition = "attachment; filename=\"signature-inventory-teaching-source.pdf\"";
            await Response.Body.WriteAsync(source, HttpContext.RequestAborted); return new EmptyResult();
        }
        finally { if (source is not null) Array.Clear(source); admission.Exit(); }
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "input-cap", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(SignatureInventorySample.Controls, control) < 0) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            var result = await SignatureInventorySample.Control(control, asynchronous, HttpContext.RequestAborted);
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
        }
        finally { admission.Exit(); }
    }
}
