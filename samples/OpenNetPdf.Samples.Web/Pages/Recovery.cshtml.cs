using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class RecoveryModel : PageModel
{
    public void OnGet() => Headers();
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }

    public async Task<IActionResult> OnGetDescribeAsync(string preset = "r1", string workflow = "sync")
    {
        Headers();
        if (!RecoverySample.IsPreset(preset) || !RecoverySample.IsWorkflow(workflow))
            return BadRequest("Choose a fixed recovery preset and sync, async or scratch workflow.");
        // The helper filters only the exact selected recovery/import refusal codes,
        // feature and operation. Cancellation, I/O and unexpected failures propagate.
        var result = await RecoverySample.Run(preset, workflow, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result) { StatusCode = result.Refused ? StatusCodes.Status422UnprocessableEntity : StatusCodes.Status200OK };
    }
}
