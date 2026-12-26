using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Annotations;

public sealed class NotesModel : PageModel
{
    private void Headers()
    { HttpContext.RequestAborted.ThrowIfCancellationRequested(); Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff"; }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "note", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationNotesSample.Recipes, recipe) < 0) return NotFound();
        var result = await AnnotationNotesSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "note", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationNotesSample.Recipes, recipe) < 0) return NotFound();
        var result = await AnnotationNotesSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "fixed-annotation-notes.pdf");
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "contents-lf", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AnnotationNotesSample.Controls, control) < 0) return NotFound();
        var result = await AnnotationNotesSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
