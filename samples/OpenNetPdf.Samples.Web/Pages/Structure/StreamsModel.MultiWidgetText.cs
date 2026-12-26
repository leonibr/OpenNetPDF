using Microsoft.AspNetCore.Mvc;

namespace OpenNetPdf.Samples.Web.Pages.Structure;

public sealed partial class StreamsModel
{
    public async Task<IActionResult> OnGetMultiWidgetTextAsync(bool asynchronous = true)
    {
        Headers();
        var report = await StructureMultiWidgetTextSample.Run(asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(report);
    }
}
