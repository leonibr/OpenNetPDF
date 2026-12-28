using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Attachments;

public sealed class CreateModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetRunAsync(bool asynchronous = true, string output = "report")
    {
        Headers(); if (output is not ("report" or "pdf")) return BadRequest("Choose a fixed authoring output.");
        var result = await AttachmentAuthoringSample.Create(asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return output == "pdf" ? File(result.Pdf, "application/pdf", "attachments-created.pdf") : new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetControlAsync(string control, bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(AttachmentAuthoringSample.Controls, control) < 0) return NotFound();
        var result = await AttachmentAuthoringSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result) { StatusCode = 422 };
    }
}
