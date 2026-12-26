using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Annotations;

public sealed class LinesModel : PageModel
{
    private void Headers()
    {HttpContext.RequestAborted.ThrowIfCancellationRequested();Response.Headers.CacheControl="no-store";Response.Headers.XContentTypeOptions="nosniff";}
    public void OnGet()=>Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe="line",bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(AnnotationLineSample.Recipes,recipe)<0)return NotFound();
        var result=await AnnotationLineSample.Run(recipe,asynchronous,HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe="line",bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(AnnotationLineSample.Recipes,recipe)<0)return NotFound();
        var result=await AnnotationLineSample.Run(recipe,asynchronous,HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();return File(result.Pdf,"application/pdf","fixed-line-annotations.pdf");
    }
    public async Task<IActionResult> OnGetControlAsync(string control="coincident",bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(AnnotationLineSample.Controls,control)<0)return NotFound();
        var result=await AnnotationLineSample.Control(control,asynchronous,HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result){StatusCode=422};
    }
}
