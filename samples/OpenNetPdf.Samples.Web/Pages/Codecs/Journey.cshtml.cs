using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Codecs;

public sealed class JourneyModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }

    public void OnGet() => Headers();

    public async Task<IActionResult> OnGetRunAsync(bool asynchronous = true, string output = "report")
    {
        Headers();
        if (output is not ("report" or "pdf")) return BadRequest("Choose report or pdf.");
        var result = await CodecSample.RunJourney(asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return output == "pdf" ? File(result.Pdf, "application/pdf", "mixed-codec-journey.pdf")
            : new JsonResult(result.Description);
    }
}
