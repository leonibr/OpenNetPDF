using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Structure;

public sealed class AssemblyModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetAttributeReportAsync(string recipe = "all-values", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(StructureAttributesSample.Recipes, recipe) < 0) return NotFound();
        var result = await StructureAttributesSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetAttributeDownloadAsync(string recipe = "all-values", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(StructureAttributesSample.Recipes, recipe) < 0) return NotFound();
        var result = await StructureAttributesSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "fixed-structure-attributes.pdf");
    }
    public async Task<IActionResult> OnGetAttributeControlAsync(string control = "attribute-owner", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(StructureAttributesSample.Controls, control) < 0) return NotFound();
        var result = await StructureAttributesSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
    public async Task<IActionResult> OnGetReportAsync(string recipe = "partial", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(StructureAssemblySample.Recipes, recipe) < 0) return NotFound();
        var result = await StructureAssemblySample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "partial", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(StructureAssemblySample.Recipes, recipe) < 0) return NotFound();
        var result = await StructureAssemblySample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "fixed-structure-assembly.pdf");
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "default-component-cut", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(StructureAssemblySample.Controls, control) < 0) return NotFound();
        var result = await StructureAssemblySample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
