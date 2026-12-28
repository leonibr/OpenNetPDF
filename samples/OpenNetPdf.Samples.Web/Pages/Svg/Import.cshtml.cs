using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Svg;

public sealed class ImportModel(RasterSampleAdmission admission) : PageModel
{
    private void Headers() {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe, bool asynchronous = true) {
        Headers(); if (Array.IndexOf(SvgImportSample.Recipes, recipe) < 0) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try {
            var result = await SvgImportSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            return new JsonResult(result.Description);
        }
        finally { admission.Exit(); }
    }
    public async Task<IActionResult> OnGetPdfAsync(string recipe, bool asynchronous = true) {
        Headers(); if (Array.IndexOf(SvgImportSample.Recipes, recipe) < 0) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try {
            var result = await SvgImportSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            return File(result.Pdf, "application/pdf", "fixed-svg-import.pdf");
        }
        finally { admission.Exit(); }
    }
    public IActionResult OnGetSource(string recipe) {
        Headers(); if (Array.IndexOf(SvgImportSample.Recipes, recipe) < 0) return NotFound();
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        // Download as inert text; the sample never injects SVG markup into its DOM.
        return File(System.Text.Encoding.UTF8.GetBytes(SvgImportSample.Source(recipe)), "text/plain", "fixed-source.svg");
    }
    public async Task<IActionResult> OnGetControlAsync(string control, bool asynchronous = true) {
        Headers(); if (Array.IndexOf(SvgImportSample.Controls, control) < 0) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try {
            var result = await SvgImportSample.Control(control, asynchronous, HttpContext.RequestAborted);
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            return new JsonResult(result) { StatusCode = 422 };
        }
        finally { admission.Exit(); }
    }
}
