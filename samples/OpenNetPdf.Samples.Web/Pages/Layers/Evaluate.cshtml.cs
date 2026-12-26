using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Layers;

public sealed class EvaluateModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    public IActionResult OnGetRun(string recipe = "policies")
    {
        Headers(); if (Array.IndexOf(LayerEvaluationSample.Recipes, recipe) < 0) return NotFound();
        return new JsonResult(LayerEvaluationSample.Run(recipe, HttpContext.RequestAborted));
    }
    public async Task<IActionResult> OnGetSourceAsync(string sourceCase = "affecting", bool asynchronous = true)
    {
        Headers();
        if (Array.IndexOf(LayerEvaluationSample.SourceCases, sourceCase) < 0) return NotFound();
        var result = await LayerEvaluationSample.RunSource(sourceCase, asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result);
    }
    public IActionResult OnGetControl(string control)
    {
        Headers(); if (Array.IndexOf(LayerEvaluationSample.Controls, control) < 0) return NotFound();
        return new JsonResult(LayerEvaluationSample.Control(control, HttpContext.RequestAborted)) { StatusCode = 422 };
    }
}
