using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Forms;

public sealed class InterchangeModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    private static PdfFormDataFormat? Format(string format) => format switch
        { "fdf" => PdfFormDataFormat.Fdf, "xfdf" => PdfFormDataFormat.Xfdf, _ => null };
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "authored", string format = "fdf", bool asynchronous = true)
    {
        Headers(); var selected = Format(format);
        if (selected is null || Array.IndexOf(FormDataExportSample.Recipes, recipe) < 0) return NotFound();
        var result = await FormDataExportSample.Run(recipe, selected.Value, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "authored", string format = "fdf", bool asynchronous = true)
    {
        Headers(); var selected = Format(format);
        if (selected is null || Array.IndexOf(FormDataExportSample.Recipes, recipe) < 0) return NotFound();
        var result = await FormDataExportSample.Run(recipe, selected.Value, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return selected == PdfFormDataFormat.Fdf ? File(result.Data, "application/vnd.fdf", "form-values.fdf")
            : File(result.Data, "application/vnd.adobe.xfdf", "form-values.xfdf");
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "ambiguous-list", string format = "fdf", bool asynchronous = true)
    {
        Headers(); var selected = Format(format);
        if (selected is null || Array.IndexOf(FormDataExportSample.Controls, control) < 0
            || control == "xml-control-character" && selected != PdfFormDataFormat.Xfdf) return NotFound();
        var result = await FormDataExportSample.Control(control, selected.Value, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
    public async Task<IActionResult> OnGetImportReportAsync(string recipe = "all-types", string format = "fdf", bool asynchronous = true)
    {
        Headers(); var selected = Format(format);
        if (selected is null || Array.IndexOf(FormDataImportSample.RecipesFor(selected.Value), recipe) < 0) return NotFound();
        var result = await FormDataImportSample.Run(recipe, selected.Value, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetImportDownloadAsync(string recipe = "all-types", string format = "fdf", bool asynchronous = true)
    {
        Headers(); var selected = Format(format);
        if (selected is null || Array.IndexOf(FormDataImportSample.RecipesFor(selected.Value), recipe) < 0) return NotFound();
        var result = await FormDataImportSample.Run(recipe, selected.Value, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "applied-form-values.pdf");
    }
    public async Task<IActionResult> OnGetImportControlAsync(string control = "unknown-field", string format = "fdf", bool asynchronous = true)
    {
        Headers(); var selected = Format(format);
        if (selected is null || Array.IndexOf(FormDataImportSample.ControlsFor(selected.Value), control) < 0) return NotFound();
        var result = await FormDataImportSample.Control(control, selected.Value, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
