using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Codecs;

public sealed class RecipeModel : PageModel
{
    public string Selected { get; private set; } = "fax-1d";
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
    public IActionResult OnGet(string recipe)
    {
        Headers();
        if (!CodecSample.IsRecipe(recipe) || recipe == "jpeg-baseline") return NotFound();
        Selected = recipe; return Page();
    }
    public async Task<IActionResult> OnGetRunAsync(string recipe, string preset, bool asynchronous = true, string output = "report")
    {
        Headers();
        if (!CodecSample.IsRecipe(recipe) || !CodecSample.IsPreset(recipe, preset)
            || output is not ("report" or "pdf" or "samples")) return BadRequest("Choose a fixed recipe, preset and output.");
        var result = await CodecSample.Run(recipe, preset, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return output switch
        {
            "pdf" => File(result.Pdf, "application/pdf", $"{recipe}-{preset}.pdf"),
            "samples" => File(result.Samples, "application/octet-stream", $"{recipe}-{preset}-samples.bin"),
            _ => new JsonResult(result.Description)
        };
    }
    public async Task<IActionResult> OnGetControlAsync(string recipe, string control, bool asynchronous = true)
    {
        Headers();
        if (!CodecSample.IsRecipe(recipe) || control is not ("malformed-tiff" or "associated-alpha" or "decode-output-limit" or "jbig2-truncated"))
            return NotFound();
        var result = await CodecSample.Control(control, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result) { StatusCode = 422 };
    }
}
