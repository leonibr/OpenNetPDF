using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Attachments;

public sealed class ExtractModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetRunAsync(string recipe = "text", bool asynchronous = true,
        string output = "report")
    {
        Headers();
        if (Array.IndexOf(AttachmentExtractionSample.Recipes, recipe) < 0) return NotFound();
        if (output is not ("report" or "bytes")) return BadRequest("Choose a fixed extraction output.");
        var result = await AttachmentExtractionSample.Extract(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return output == "bytes" ? File(result.Bytes, "application/octet-stream", "attachment-payload.bin")
            : new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetControlAsync(string control, bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AttachmentExtractionSample.Controls, control) < 0) return NotFound();
        var result = await AttachmentExtractionSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result) { StatusCode = 422 };
    }
}
