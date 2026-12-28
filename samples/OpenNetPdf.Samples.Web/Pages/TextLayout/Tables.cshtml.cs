using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.TextLayout;

public sealed class TablesModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe = "table-grid", bool asynchronous = true, bool display = false)
    {
        Headers(); if (Array.IndexOf(TextTableSample.Recipes, recipe) < 0) return NotFound();
        var result = await TextTableSample.Run(recipe, asynchronous, display, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetCsvAsync(string recipe = "table-grid", bool asynchronous = true, bool display = false)
    {
        Headers(); if (Array.IndexOf(TextTableSample.Recipes, recipe) < 0) return NotFound();
        var result = await TextTableSample.Run(recipe, asynchronous, display, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return result.Csv is null ? NotFound() : File(Encoding.UTF8.GetBytes(result.Csv), "text/csv; charset=utf-8", "table-candidate.csv");
    }
    public async Task<IActionResult> OnGetControlAsync(string control = "work-cap", bool asynchronous = true)
    {
        Headers(); if (control is not ("work-cap" or "lower-stage")) return NotFound();
        var result = await TextTableSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }
}
