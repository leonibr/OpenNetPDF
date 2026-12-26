using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Attachments;

public sealed class PortfolioModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public async Task<IActionResult> OnGetRunAsync(string recipe = "create", bool asynchronous = true, string output = "report")
    {
        Headers(); if (Array.IndexOf(PortfolioSample.Recipes, recipe) < 0) return NotFound();
        if (output is not ("report" or "pdf")) return BadRequest("Choose a fixed portfolio output.");
        var result = await PortfolioSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return output == "pdf" ? File(result.Pdf, "application/pdf", "attachments-portfolio.pdf") : new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetControlAsync(string control, bool asynchronous = true)
    {
        Headers(); if (Array.IndexOf(PortfolioSample.Controls, control) < 0) return NotFound();
        var result = await PortfolioSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result) { StatusCode = 422 };
    }
}
