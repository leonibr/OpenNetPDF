using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Content;

public sealed class NestedModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    private bool Valid(string recipe, int occurrence) => occurrence is >= 0 and <= 3 && ContentNestedSample.Recipes.Any(item => item.Id == recipe);
    public async Task<IActionResult> OnGetReportAsync(string recipe = "native-text-replace", int occurrence = 0, bool asynchronous = true)
    {
        Headers(); if (!Valid(recipe, occurrence)) return NotFound();
        var result = await ContentNestedSample.Run(recipe, occurrence, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "native-text-replace", int occurrence = 0, bool asynchronous = true)
    {
        Headers(); if (!Valid(recipe, occurrence)) return NotFound();
        var result = await ContentNestedSample.Run(recipe, occurrence, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "nested-occurrence-edit.pdf");
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "stale", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(ContentNestedSample.Controls, control) < 0) return NotFound();
        var result = await ContentNestedSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
