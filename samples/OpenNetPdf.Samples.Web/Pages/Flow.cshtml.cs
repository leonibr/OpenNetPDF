using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class FlowModel : PageModel
{
    public string Preset { get; private set; } = "lists";
    internal FlowSample.Result? Report { get; private set; }
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
    public IActionResult OnGet(string preset = "lists")
    {
        Headers();
        if (!FlowSample.IsPreset(preset)) return BadRequest("Choose a fixed Flow preset.");
        Preset = preset; return Page();
    }
    public async Task<IActionResult> OnGetInspectAsync(string preset = "lists")
    {
        Headers();
        if (!FlowSample.IsPreset(preset)) return BadRequest("Choose a fixed Flow preset.");
        Preset = preset;
        Report = await FlowSample.Run(preset, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        if (Report.Refused) Response.StatusCode = 422;
        return Page();
    }
    public async Task<IActionResult> OnGetRunAsync(string preset = "lists", bool download = false)
    {
        Headers();
        if (!FlowSample.IsPreset(preset)) return BadRequest("Choose a fixed Flow preset.");
        var result = await FlowSample.Run(preset, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        if (result.Refused || !download)
            return new JsonResult(result.Description) { StatusCode = result.Refused ? 422 : 200 };
        return File(result.Pdf!, "application/pdf", $"flow-{preset}.pdf");
    }
}
