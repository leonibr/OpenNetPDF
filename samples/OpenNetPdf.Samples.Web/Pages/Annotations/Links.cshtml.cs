using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Annotations;

public sealed class LinksModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }

    public void OnGet() => Headers();

    public async Task<IActionResult> OnGetStyleControlAsync(bool asynchronous = true)
    {
        Headers();
        var result = await AnnotationLinksSample.NativeStyleControl(asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result) { StatusCode = 422 };
    }

    public IActionResult OnGetControl(string control = "empty-rectangle")
    {
        Headers();
        if (Array.IndexOf(AnnotationLinksSample.Controls, control) < 0) return NotFound();
        return new JsonResult(AnnotationLinksSample.Control(control, HttpContext.RequestAborted)) { StatusCode = 422 };
    }

    public async Task<IActionResult> OnGetReportAsync(string recipe = "solid", bool asynchronous = true)
    {
        Headers();
        if (Array.IndexOf(AnnotationLinksSample.Recipes, recipe) < 0) return NotFound();
        var result = await AnnotationLinksSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result.Description);
    }

    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "solid", bool asynchronous = true)
    {
        Headers();
        if (Array.IndexOf(AnnotationLinksSample.Recipes, recipe) < 0) return NotFound();
        var result = await AnnotationLinksSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return File(result.Pdf, "application/pdf", "fixed-styled-link-annotations.pdf");
    }
}
