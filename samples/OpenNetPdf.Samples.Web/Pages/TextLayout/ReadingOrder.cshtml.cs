using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.TextLayout;

public sealed class ReadingOrderModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "columns", string mode = "columns",
        bool asynchronous = true, bool display = false, bool rtl = false)
    {
        Headers();
        if (Array.IndexOf(TextLayoutProvenanceSample.ReadingRecipes, recipe) < 0 ||
            mode is not ("source" or "rows" or "columns")) return NotFound();
        var order = mode switch { "rows" => PdfTextReadingOrderMode.Rows,
            "columns" => PdfTextReadingOrderMode.Columns, _ => PdfTextReadingOrderMode.ContentOrder };
        var result = await TextLayoutProvenanceSample.Run(recipe, asynchronous, display,
            HttpContext.RequestAborted, PdfTextLayoutStage.ReadingOrder, order,
            rtl ? PdfParagraphBaseDirection.RightToLeft : PdfParagraphBaseDirection.FirstStrong);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result);
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "block-cap", bool asynchronous = true)
    {
        Headers(); if (control is not ("block-cap" or "depth-cap")) return NotFound();
        var result = await TextLayoutProvenanceSample.Control(control, asynchronous,
            HttpContext.RequestAborted, PdfTextLayoutStage.ReadingOrder);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result) { StatusCode = 422 };
    }
}
