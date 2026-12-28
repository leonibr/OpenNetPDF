using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.TextLayout;

public sealed class LinesModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }

    public void OnGet() => Headers();

    public async Task<IActionResult> OnGetReportAsync(string recipe = "geometry-0", bool asynchronous = true, bool display = false)
    {
        Headers();
        if (Array.IndexOf(TextLayoutProvenanceSample.LineRecipes, recipe) < 0) return NotFound();
        var result = await TextLayoutProvenanceSample.Run(recipe, asynchronous, display,
            HttpContext.RequestAborted, PdfTextLayoutStage.Lines);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result);
    }
}
