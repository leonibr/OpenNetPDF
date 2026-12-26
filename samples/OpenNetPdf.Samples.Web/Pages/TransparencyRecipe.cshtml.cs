using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class TransparencyRecipeModel : PageModel
{
    public string Selected { get; private set; } = "alpha";
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public IActionResult OnGet(string recipe)
    {
        Headers(); if (!TransparencySample.IsPreset(recipe)) return NotFound();
        Selected = recipe; return Page();
    }
    public async Task<IActionResult> OnGetRunAsync(string recipe, bool asynchronous = true, bool download = false)
    {
        Headers(); if (!TransparencySample.IsPreset(recipe)) return NotFound();
        var result = await TransparencySample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return download ? File(result.Pdf, "application/pdf", $"transparency-{recipe}.pdf") : new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetSourceAsync(string recipe, string control = "transfer", bool asynchronous = true)
    {
        Headers();
        if (recipe is not ("alpha-mask" or "luminosity-mask" or "blends" or "journey")) return NotFound();
        if (!TransparencySample.IsControl(control)) return BadRequest("Choose a fixed source control.");
        var result = await TransparencySample.SourceControl(control, asynchronous, HttpContext.RequestAborted);
        return new JsonResult(result.Description) { StatusCode = result.Refused ? 422 : 200 };
    }
}
