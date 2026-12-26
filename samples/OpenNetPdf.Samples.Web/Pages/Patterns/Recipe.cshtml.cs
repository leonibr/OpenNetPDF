using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Patterns;

public sealed class RecipeModel : PageModel
{
    public string Selected { get; private set; } = "tiling";
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
    public IActionResult OnGet(string recipe)
    {
        Headers(); if (!PatternSample.IsRecipe(recipe)) return NotFound();
        Selected = recipe; return Page();
    }
    public async Task<IActionResult> OnGetRunAsync(string recipe, bool asynchronous = true, bool download = false)
    {
        Headers(); if (!PatternSample.IsRecipe(recipe)) return NotFound();
        var result = await PatternSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return download ? File(result.Pdf, "application/pdf", $"patterns-{recipe}.pdf") : new JsonResult(result.Description);
    }
    public IActionResult OnGetControl(string recipe, string control = "uncolored-color")
    {
        Headers();
        if (recipe != "uncolored" || control is not ("uncolored-color" or "uncolored-dependency")) return NotFound();
        var result = control == "uncolored-color" ? PatternSample.UncoloredColorControl(HttpContext.RequestAborted)
            : PatternSample.UncoloredDependencyControl(HttpContext.RequestAborted);
        return new JsonResult(result.Description) { StatusCode = result.Refused ? 422 : 200 };
    }
}
