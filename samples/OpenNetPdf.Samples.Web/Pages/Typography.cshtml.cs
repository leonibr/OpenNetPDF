using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class TypographyModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetLineBreaksAsync(string preset = "line-break-mixed",
        bool asynchronous = true, bool download = false)
    {
        Headers();
        if (Array.IndexOf(TypographySample.LineBreakPresets, preset) < 0)
            return BadRequest("Choose a fixed line-break preset.");
        var result = await TypographySample.RunLineBreaks(preset, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return download ? File(result.Pdf!, "application/pdf", "paragraph-explicit-lines.pdf")
            : new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetParagraphStampsAsync(bool asynchronous = true, bool download = false)
    {
        Headers();
        var result = await TypographySample.RunParagraphStamps(asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return download ? File(result.Pdf!, "application/pdf", "paragraph-stamps.pdf")
            : new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetFallbackAsync(string preset = "fallback-arabic",
        bool asynchronous = true, bool download = false)
    {
        Headers();
        if (Array.IndexOf(TypographySample.FallbackPresets, preset) < 0)
            return BadRequest("Choose a fixed fallback preset.");
        var result = await TypographySample.RunFallback(preset, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        if (result.Refused || !download)
            return new JsonResult(result.Description) { StatusCode = result.Refused ? 422 : 200 };
        return File(result.Pdf!, "application/pdf", "paragraph-fallback.pdf");
    }
    public async Task<IActionResult> OnGetWorkflowAsync(string preset = "mixed-bidi",
        bool asynchronous = true, bool download = false)
    {
        Headers();
        if (!TypographySample.IsPreset(preset)) return BadRequest("Choose a fixed typography preset.");
        var result = await TypographySample.Run(preset, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        if (result.Refused || !download)
            return new JsonResult(result.Description) { StatusCode = result.Refused ? 422 : 200 };
        return File(result.Pdf!, "application/pdf", "paragraph-logical-text.pdf");
    }
}
