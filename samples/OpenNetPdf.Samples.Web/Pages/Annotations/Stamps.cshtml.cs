using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Annotations;

public sealed class StampsModel : PageModel
{
    private void Headers()
    {HttpContext.RequestAborted.ThrowIfCancellationRequested();Response.Headers.CacheControl="no-store";Response.Headers.XContentTypeOptions="nosniff";}
    public void OnGet()=>Headers();
    public async Task<IActionResult> OnGetReportAsync(string recipe="text",bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(AnnotationStampsSample.Recipes,recipe)<0)return NotFound();
        var result=await AnnotationStampsSample.Run(recipe,asynchronous,HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe="text",bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(AnnotationStampsSample.Recipes,recipe)<0)return NotFound();
        var result=await AnnotationStampsSample.Run(recipe,asynchronous,HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();return File(result.Pdf,"application/pdf","fixed-stamp-annotations.pdf");
    }
    public async Task<IActionResult> OnGetControlAsync(string control="foreign-paragraph",bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(AnnotationStampsSample.Controls,control)<0)return NotFound();
        var result=await AnnotationStampsSample.Control(control,asynchronous,HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result){StatusCode=422};
    }
}
