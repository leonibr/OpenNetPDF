using Microsoft.AspNetCore.Mvc;

namespace OpenNetPdf.Samples.Web.Pages.Structure;

public sealed partial class StreamsModel
{
    public async Task<IActionResult> OnGetMultiPagePatternRelocationReportAsync(bool asynchronous = true)
    {
        Headers();
        var result = await StructureStreamsMultiPagePatternRelocationSample.Run(asynchronous, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result.Description);
    }
}
