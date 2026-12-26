using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class VersionsModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
    public void OnGet() => Headers();
    private IActionResult Describe(VersionSample.Result result)
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result.Description) { StatusCode = result.Refused ? 422 : 200 };
    }
    public async Task<IActionResult> OnGetFactsAsync(string preset = "catalog-upgrade", string workflow = "async", bool semantic = false)
    {
        Headers();
        if (!VersionSample.IsVersion(preset) || !VersionSample.IsWorkflow(workflow)) return BadRequest("Choose a fixed version preset and sync, async or scratch.");
        return Describe(await VersionSample.Version(preset, workflow, semantic, HttpContext.RequestAborted));
    }
    public async Task<IActionResult> OnGetCompatibilityAsync(string preset = "compat-unknown", string workflow = "async")
    {
        Headers();
        if (!VersionSample.IsCompatibility(preset) || !VersionSample.IsWorkflow(workflow)) return BadRequest("Choose a fixed compatibility preset and sync, async or scratch.");
        return Describe(await VersionSample.ReadCompatibility(preset, workflow, HttpContext.RequestAborted));
    }
    public async Task<IActionResult> OnGetPreserveAsync(string preset = "v14", string workflow = "async", bool download = false)
    {
        Headers();
        if (!VersionSample.CanPreserve(preset) || !VersionSample.IsWorkflow(workflow)) return BadRequest("Choose a supported fixed preservation preset and sync, async or scratch.");
        var result = await VersionSample.Preserve(preset, workflow, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return download ? File(result.Pdf!, "application/pdf", "fixed-version-import.pdf") : Describe(result);
    }
    public async Task<IActionResult> OnGetRefusalAsync(string preset = "compat-unknown", string workflow = "async", bool revision = false)
    {
        Headers();
        if ((!VersionSample.IsPartial(preset) && preset is not "signed" and not "recovered") || !VersionSample.IsWorkflow(workflow)
            || preset == "signed" && !revision || preset == "recovered" && revision)
            return BadRequest("Choose a partial compatibility source, signed revision, or recovered import with sync, async or scratch.");
        return Describe(await VersionSample.RefuseMutation(preset, workflow, revision, HttpContext.RequestAborted));
    }
    public async Task<IActionResult> OnGetInfoAsync(string preset = "info-utf8", string workflow = "async")
    {
        Headers();
        if (!VersionSample.IsInfo(preset) || !VersionSample.IsWorkflow(workflow)) return BadRequest("Choose a fixed Info preset and sync, async or scratch.");
        return Describe(await VersionSample.DocumentInfo(preset, workflow, HttpContext.RequestAborted));
    }
}
