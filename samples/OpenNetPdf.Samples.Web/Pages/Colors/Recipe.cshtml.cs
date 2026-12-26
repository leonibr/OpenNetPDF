using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Colors;

public sealed class RecipeModel : PageModel
{
    public string Selected { get; private set; } = "cmyk";
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public IActionResult OnGet(string recipe)
    {
        Headers(); if (!ColorSample.IsRecipe(recipe)) return NotFound();
        Selected = recipe; return Page();
    }
    public async Task<IActionResult> OnGetRunAsync(string recipe, string preset, bool asynchronous = true, string output = "report")
    {
        Headers();
        if (!ColorSample.IsPreset(recipe, preset) || output is not ("report" or "pdf"))
            return BadRequest("Choose a fixed color recipe, preset and output.");
        var result = await ColorSample.Run(recipe, preset, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return output == "pdf" ? File(result.Pdf, "application/pdf", $"color-{recipe}-{preset}.pdf")
            : new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetControlAsync(string recipe, string control, bool asynchronous = true)
    {
        Headers();
        if (!ColorSample.IsRecipe(recipe) || !ColorSample.IsControl(control)) return NotFound();
        var result = await ColorSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result) { StatusCode = 422 };
    }
}
