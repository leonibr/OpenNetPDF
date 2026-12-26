using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class AdditionalFiltersModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    private static bool Select(string preset, string workflow) => AdditionalFilterSample.IsPreset(preset) && AdditionalFilterSample.IsWorkflow(workflow);
    public async Task<IActionResult> OnGetDownloadAsync(string preset = "run", string workflow = "sync")
    {
        Headers(); if (!Select(preset, workflow) || AdditionalFilterSample.IsRefusal(preset)) return BadRequest("Choose a fixed drawing preset and sync, async or scratch.");
        var result = await AdditionalFilterSample.Run(preset, workflow, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return File(result.Pdf, "application/pdf", "fixed-filter-import.pdf");
    }
    public async Task<IActionResult> OnGetDescribeAsync(string preset = "run", string workflow = "sync")
    {
        Headers(); if (!Select(preset, workflow) || AdditionalFilterSample.IsRefusal(preset)) return BadRequest("Choose a fixed drawing preset and sync, async or scratch.");
        var result = await AdditionalFilterSample.Run(preset, workflow, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetInventoryAsync(string preset = "unknown", string workflow = "async", bool complete = false)
    {
        Headers(); if (!Select(preset, workflow)) return BadRequest("Choose a fixed preset and sync, async or scratch.");
        try
        {
            var result = await AdditionalFilterSample.InspectPreset(preset, workflow, complete, HttpContext.RequestAborted);
            HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result);
        }
        catch (PdfException error) when (complete && preset == "incomplete" && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-006"
            && error.Operation == (workflow == "sync" ? "InspectStreamFeatures" : "InspectStreamFeaturesAsync"))
        {
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            return new JsonResult(new { error.Code, error.FeatureId, error.Operation,
                note = "Complete inventory was requested; the unknown object-stream codec prevents resolving the requested Catalog's extension declarations." }) { StatusCode = 422 };
        }
    }
    public async Task<IActionResult> OnGetRefusalAsync(string preset = "extension", string workflow = "sync")
    {
        Headers(); if (!Select(preset, workflow) || !AdditionalFilterSample.IsRefusal(preset) || preset == "incomplete")
            return BadRequest("Choose a fixed refusal preset and sync, async or scratch.");
        var result = await AdditionalFilterSample.Refuse(preset, workflow, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
    public async Task<IActionResult> OnGetRevisionRefusalAsync(string workflow = "async")
    {
        Headers(); if (!AdditionalFilterSample.IsWorkflow(workflow)) return BadRequest("Choose sync, async or scratch.");
        var result = await AdditionalFilterSample.RefuseExtensionRevision(workflow, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
