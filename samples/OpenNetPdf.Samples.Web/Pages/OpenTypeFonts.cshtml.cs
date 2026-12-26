using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class OpenTypeFontsModel : PageModel
{
    private void Headers()
    { HttpContext.RequestAborted.ThrowIfCancellationRequested(); Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff"; }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetWorkflowAsync(string preset = "glyf-regular", bool asynchronous = true,
        bool subset = false, bool download = false)
    {
        Headers();
        if (!OpenTypeFontSample.IsPreset(preset)) return BadRequest("Choose a fixed OpenType preset.");
        var result = await OpenTypeFontSample.Run(preset, asynchronous,
            subset ? PdfFontEmbeddingMode.Subset : PdfFontEmbeddingMode.Full, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        if (result.Refused || !download) return new JsonResult(result.Description) { StatusCode = result.Refused ? 422 : 200 };
        return File(result.Pdf!, "application/pdf", "selected-opentype-face.pdf");
    }
}
