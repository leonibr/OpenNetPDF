using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Navigation;

public sealed class RecipeModel : PageModel
{
    public string Selected { get; private set; } = "xmp";
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
    public IActionResult OnGet(string recipe)
    {
        Headers(); if (!NavigationSample.IsRecipe(recipe)) return NotFound();
        Selected = recipe; return Page();
    }
    public async Task<IActionResult> OnGetRunAsync(string recipe, bool asynchronous = true,
        string preset = "authored", string output = "report")
    {
        Headers();
        if (!NavigationSample.IsRecipe(recipe) || output is not ("report" or "pdf")
            || preset is not ("authored" or "native-source")
            || preset == "native-source" && !NavigationSample.HasSource(recipe))
            return BadRequest("Choose a fixed navigation recipe, preset and output.");
        var result = preset == "native-source"
            ? await NavigationSample.Source(recipe, asynchronous, HttpContext.RequestAborted)
            : await NavigationSample.Run(recipe, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return output == "pdf" ? File(result.Pdf, "application/pdf", $"navigation-{recipe}-{preset}.pdf")
            : new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetControlAsync(string recipe, string control, bool asynchronous = true)
    {
        Headers(); if (!NavigationSample.IsControl(recipe, control)) return NotFound();
        var result = await NavigationSample.Control(recipe, control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result) { StatusCode = 422 };
    }
}
