using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Forms;

public sealed class FillModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "text", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(FormFillSample.Recipes, recipe) < 0) return NotFound();
        var result = await FormFillSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe = "text", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(FormFillSample.Recipes, recipe) < 0) return NotFound();
        var result = await FormFillSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "filled-form.pdf");
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "overflow", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(FormFillSample.Controls, control) < 0) return NotFound();
        var result = await FormFillSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
    public async Task<IActionResult> OnGetLayoutReportAsync(string recipe = "multiline", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(FormTextLayoutSample.Recipes, recipe) < 0) return NotFound();
        var result = await FormTextLayoutSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetLayoutDownloadAsync(string recipe = "multiline", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(FormTextLayoutSample.Recipes, recipe) < 0) return NotFound();
        var result = await FormTextLayoutSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "form-text-layout.pdf");
    }
    public async Task<IActionResult> OnGetLayoutControlAsync(string control = "multiline-auto-size", bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(FormTextLayoutSample.Controls, control) < 0) return NotFound();
        var result = await FormTextLayoutSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
    public Task<IActionResult> OnGetButtonReportAsync(string recipe = "checkbox", bool asynchronous = true) =>
        FeatureResult(recipe, asynchronous, FormButtonFillSample.Recipes, FormButtonFillSample.Run);
    public Task<IActionResult> OnGetButtonDownloadAsync(string recipe = "checkbox", bool asynchronous = true) =>
        FeatureResult(recipe, asynchronous, FormButtonFillSample.Recipes, FormButtonFillSample.Run, "filled-buttons.pdf");
    public Task<IActionResult> OnGetButtonControlAsync(string control = "unknown-state", bool asynchronous = true) =>
        FeatureControl(control, asynchronous, FormButtonFillSample.Controls, FormButtonFillSample.Control);
    public Task<IActionResult> OnGetChoiceReportAsync(string recipe = "combo", bool asynchronous = true) =>
        FeatureResult(recipe, asynchronous, FormChoiceFillSample.Recipes, FormChoiceFillSample.Run);
    public Task<IActionResult> OnGetChoiceDownloadAsync(string recipe = "combo", bool asynchronous = true) =>
        FeatureResult(recipe, asynchronous, FormChoiceFillSample.Recipes, FormChoiceFillSample.Run, "filled-choices.pdf");
    public Task<IActionResult> OnGetChoiceControlAsync(string control = "combo-export-value", bool asynchronous = true) =>
        FeatureControl(control, asynchronous, FormChoiceFillSample.Controls, FormChoiceFillSample.Control);
    public Task<IActionResult> OnGetRichReportAsync(string recipe = "rich-bold", bool asynchronous = true) =>
        FeatureResult(recipe, asynchronous, FormRichAppearanceSample.Recipes, FormRichAppearanceSample.Run);
    public Task<IActionResult> OnGetRichDownloadAsync(string recipe = "rich-bold", bool asynchronous = true) =>
        FeatureResult(recipe, asynchronous, FormRichAppearanceSample.Recipes, FormRichAppearanceSample.Run, "rich-appearances.pdf");
    public Task<IActionResult> OnGetRichControlAsync(string control = "inconsistent-projection", bool asynchronous = true) =>
        FeatureControl(control, asynchronous, FormRichAppearanceSample.Controls, FormRichAppearanceSample.Control);
    public Task<IActionResult> OnGetPasswordReportAsync(string recipe = "style-null", bool asynchronous = true) =>
        FeatureResult(recipe, asynchronous, FormPasswordClearSample.Recipes, FormPasswordClearSample.Run);
    public Task<IActionResult> OnGetPasswordDownloadAsync(string recipe = "style-null", bool asynchronous = true) =>
        FeatureResult(recipe, asynchronous, FormPasswordClearSample.Recipes, FormPasswordClearSample.Run, "cleared-password-metadata.pdf");

    private async Task<IActionResult> FeatureResult(string recipe, bool asynchronous, string[] recipes,
        Func<string, bool, CancellationToken, Task<FormFillSample.Result>> run, string? fileName = null)
    {
        Headers(); if (Array.IndexOf(recipes, recipe) < 0) return NotFound();
        var result = await run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return fileName is null ? new JsonResult(result.Description) : File(result.Pdf, "application/pdf", fileName);
    }
    private async Task<IActionResult> FeatureControl(string control, bool asynchronous, string[] controls,
        Func<string, bool, CancellationToken, Task<object>> run)
    {
        Headers(); if (Array.IndexOf(controls, control) < 0) return NotFound();
        var result = await run(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
