using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Forms;

public sealed class CreateModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "basic", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(FormAuthoringSample.Recipes, recipe) < 0) return NotFound();
        var result = await FormAuthoringSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "basic", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(FormAuthoringSample.Recipes, recipe) < 0) return NotFound();
        var result = await FormAuthoringSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "authored-text-form.pdf");
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "duplicate-name", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(FormAuthoringSample.Controls, control) < 0) return NotFound();
        var result = await FormAuthoringSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }

    public Task<IActionResult> OnGetButtonReportAsync(string recipe = "checkbox", bool asynchronous = true) =>
        VariantReport(recipe, asynchronous, FormButtonAuthoringSample.Recipes, FormButtonAuthoringSample.Run, false);
    public Task<IActionResult> OnGetButtonDownloadAsync(string recipe = "checkbox", bool asynchronous = true) =>
        VariantReport(recipe, asynchronous, FormButtonAuthoringSample.Recipes, FormButtonAuthoringSample.Run, true);
    public Task<IActionResult> OnGetButtonControlAsync(string control = "reserved-off", bool asynchronous = true) =>
        VariantControl(control, asynchronous, FormButtonAuthoringSample.Controls, FormButtonAuthoringSample.Control);
    public Task<IActionResult> OnGetChoiceReportAsync(string recipe = "combo", bool asynchronous = true) =>
        VariantReport(recipe, asynchronous, FormChoiceAuthoringSample.Recipes, FormChoiceAuthoringSample.Run, false);
    public Task<IActionResult> OnGetChoiceDownloadAsync(string recipe = "combo", bool asynchronous = true) =>
        VariantReport(recipe, asynchronous, FormChoiceAuthoringSample.Recipes, FormChoiceAuthoringSample.Run, true);
    public Task<IActionResult> OnGetChoiceControlAsync(string control = "combo-ambiguity", bool asynchronous = true) =>
        VariantControl(control, asynchronous, FormChoiceAuthoringSample.Controls, FormChoiceAuthoringSample.Control);
    public Task<IActionResult> OnGetRichReportAsync(string recipe = "rich-text", bool asynchronous = true) =>
        VariantReport(recipe, asynchronous, FormRichAuthoringSample.Recipes, FormRichAuthoringSample.Run, false);
    public Task<IActionResult> OnGetRichDownloadAsync(string recipe = "rich-text", bool asynchronous = true) =>
        VariantReport(recipe, asynchronous, FormRichAuthoringSample.Recipes, FormRichAuthoringSample.Run, true);
    public Task<IActionResult> OnGetRichControlAsync(string control = "malformed-xml", bool asynchronous = true) =>
        VariantControl(control, asynchronous, FormRichAuthoringSample.Controls, FormRichAuthoringSample.Control);

    private async Task<IActionResult> VariantReport(string recipe, bool asynchronous, string[] recipes,
        Func<string, bool, CancellationToken, Task<FormAuthoringSample.Result>> run, bool download)
    {
        Headers(); if (Array.IndexOf(recipes, recipe) < 0) return NotFound();
        var result = await run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        if (download) return File(result.Pdf, "application/pdf", "authored-form.pdf");
        return new JsonResult(result.Description);
    }

    private async Task<IActionResult> VariantControl(string control, bool asynchronous, string[] controls,
        Func<string, bool, CancellationToken, Task<object>> run)
    {
        Headers(); if (Array.IndexOf(controls, control) < 0) return NotFound();
        var result = await run(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result) { StatusCode = 422 };
    }
}
