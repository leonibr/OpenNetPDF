using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Structure;

public sealed class FoundationModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }

    public void OnGet() => Headers();

    public async Task<IActionResult> OnGetMultiWidgetTextRemovalAsync(bool asynchronous = true)
    {
        Headers();
        var result = await StructureMultiWidgetTextRemovalSample.Run(asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result);
    }

    public async Task<IActionResult> OnGetMultiWidgetButtonRemovalAsync(bool asynchronous = true)
    {
        Headers();
        var result = await StructureMultiWidgetButtonRemovalSample.Run(asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result);
    }

    public async Task<IActionResult> OnGetMultiWidgetButtonReplacementAsync(bool asynchronous = true)
    {
        Headers();
        var result = await StructureMultiWidgetButtonReplacementSample.Run(asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result);
    }

    public async Task<IActionResult> OnGetMultiWidgetButtonTailReplacementAsync(bool asynchronous = true)
    {
        Headers();
        var result = await StructureMultiWidgetButtonTailReplacementSample.Run(asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result);
    }

    public async Task<IActionResult> OnGetMultiWidgetTextReplacementAsync(bool asynchronous = true)
    {
        Headers();
        var result = await StructureMultiWidgetTextReplacementSample.Run(asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result);
    }

    public async Task<IActionResult> OnGetReportAsync(string recipe = "authored-order", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(StructureFoundationSample.Recipes, recipe) < 0) return NotFound();
        var result = await StructureFoundationSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }

    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "authored-order", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(StructureFoundationSample.Recipes, recipe) < 0) return NotFound();
        var result = await StructureFoundationSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return File(result.Pdf, "application/pdf", "fixed-page-structure.pdf");
    }

    public async Task<IActionResult> OnGetControlAsync(string control = "orphan", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(StructureFoundationSample.Controls, control) < 0) return NotFound();
        var result = await StructureFoundationSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }

    public async Task<IActionResult> OnGetObjectReportAsync(string recipe = "annotation-note", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(StructureObjectsSample.Recipes, recipe) < 0) return NotFound();
        var result = await StructureObjectsSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }

    public async Task<IActionResult> OnGetObjectDownloadAsync(string recipe = "annotation-note", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(StructureObjectsSample.Recipes, recipe) < 0) return NotFound();
        var result = await StructureObjectsSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "fixed-structure-objects.pdf");
    }

    public async Task<IActionResult> OnGetObjectControlAsync(string control = "wrong-owner", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(StructureObjectsSample.Controls, control) < 0) return NotFound();
        var result = await StructureObjectsSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
