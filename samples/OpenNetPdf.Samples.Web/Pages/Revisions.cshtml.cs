using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class RevisionsModel : PageModel
{
    public void OnGet() => Headers();
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    private static bool Select(string preset, string workflow) => RevisionSample.IsPreset(preset) && RevisionSample.IsWorkflow(workflow);
    private static bool Policy(string preset) => preset is "signed" or "historical-signed" or "indeterminate";
    public async Task<IActionResult> OnGetDownloadAsync(string preset = "classic", string workflow = "sync")
    {
        Headers();
        if (!Select(preset, workflow) || Policy(preset)) return BadRequest("Choose a fixed unsigned preset and sync, async or scratch workflow.");
        var result = await RevisionSample.Run(preset, workflow, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return File(result.Pdf, "application/pdf", "fixed-incremental-revision.pdf");
    }
    public async Task<IActionResult> OnGetDescribeAsync(string preset = "classic", string workflow = "sync")
    {
        Headers();
        if (!Select(preset, workflow) || Policy(preset)) return BadRequest("Choose a fixed unsigned preset and sync, async or scratch workflow.");
        var result = await RevisionSample.Run(preset, workflow, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetPolicyAsync(string preset = "signed", string workflow = "sync")
    {
        Headers();
        if (!Select(preset, workflow) || !Policy(preset)) return BadRequest("Choose signed, historical-signed or indeterminate and a fixed workflow.");
        // The helper catches only the selected SignatureImpactRequiresPolicy/PDF-004/SaveRevision[Async] context.
        var result = await RevisionSample.InspectAndRefuse(preset, workflow, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
