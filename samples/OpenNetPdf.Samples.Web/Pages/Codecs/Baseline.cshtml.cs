using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Codecs;

public sealed class BaselineModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetRunAsync(string preset = "rgb", bool asynchronous = true, string output = "report")
    {
        Headers();
        if (!CodecSample.IsPreset(preset) || output is not ("report" or "pdf" or "samples"))
            return BadRequest("Choose gray or rgb and report, pdf or samples.");
        var result = await CodecSample.Baseline(preset, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return output switch
        {
            "pdf" => File(result.Pdf, "application/pdf", $"jpeg-baseline-{preset}.pdf"),
            "samples" => File(result.Samples, "application/octet-stream", $"jpeg-baseline-{preset}-samples.bin"),
            _ => new JsonResult(result.Description)
        };
    }
}
