using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Annotations;

public sealed class RetirementModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "notes-add-remove", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationRetirementSample.Recipes, recipe) < 0) return NotFound();
        var result = await AnnotationRetirementSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "notes-add-remove", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationRetirementSample.Recipes, recipe) < 0) return NotFound();
        var result = await AnnotationRetirementSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return File(result.Pdf, "application/pdf", "fixed-annotation-retirement.pdf");
    }
}
