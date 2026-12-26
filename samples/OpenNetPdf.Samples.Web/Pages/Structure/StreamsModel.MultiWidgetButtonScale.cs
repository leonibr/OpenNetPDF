using Microsoft.AspNetCore.Mvc;

namespace OpenNetPdf.Samples.Web.Pages.Structure;

public sealed partial class StreamsModel
{
    public async Task<IActionResult> OnGetMultiWidgetButtonScaleAsync(bool asynchronous = true)
    {
        Headers();
        var report = await StructureMultiWidgetButtonScaleSample.Run(asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(report);
    }
}
