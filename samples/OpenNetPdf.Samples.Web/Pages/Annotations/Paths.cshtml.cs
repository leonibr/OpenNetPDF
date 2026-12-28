using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Annotations;

public sealed class PathsModel:PageModel
{
    private void Headers()
    {HttpContext.RequestAborted.ThrowIfCancellationRequested();Response.Headers.CacheControl="no-store";Response.Headers.XContentTypeOptions="nosniff";}
    public void OnGet()=>Headers();
    public async Task<IActionResult> OnGetReportAsync(string kind="polygon",string recipe="canonical",bool asynchronous=true)
    {
        Headers();if(!AnnotationPathsSample.ValidRecipe(kind,recipe))return NotFound();
        var result=await AnnotationPathsSample.Run(kind,recipe,asynchronous,HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string kind="polygon",string recipe="canonical",bool asynchronous=true)
    {
        Headers();if(!AnnotationPathsSample.ValidRecipe(kind,recipe))return NotFound();
        var result=await AnnotationPathsSample.Run(kind,recipe,asynchronous,HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();return File(result.Pdf,"application/pdf","fixed-"+kind+"-annotations.pdf");
    }
    public async Task<IActionResult> OnGetControlAsync(string kind="polygon",string control="too-few",bool asynchronous=true)
    {
        Headers();if(!AnnotationPathsSample.ValidControl(kind,control))return NotFound();
        var result=await AnnotationPathsSample.Control(kind,control,asynchronous,HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result){StatusCode=422};
    }
}
