using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Content;

public sealed class TextModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public IActionResult OnGetTaggedStructure()
    {
        Headers();
        return new JsonResult(TaggedStructureTextEditSample.Run(HttpContext.RequestAborted));
    }
    public async Task<IActionResult> OnGetReportAsync(string recipe = "Tj", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(ContentTextSample.Recipes, recipe) < 0) return NotFound();
        var result = await ContentTextSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "Tj", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(ContentTextSample.Recipes, recipe) < 0) return NotFound();
        var result = await ContentTextSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        return File(result.Pdf, "application/pdf", "edited-text.pdf");
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "foreign", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(ContentTextSample.Controls, control) < 0) return NotFound();
        return new JsonResult(await ContentTextSample.Control(control, asynchronous, HttpContext.RequestAborted)) { StatusCode = 422 };
    }
}
