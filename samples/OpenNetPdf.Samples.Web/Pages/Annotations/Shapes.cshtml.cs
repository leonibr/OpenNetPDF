using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Annotations;

public sealed class ShapesModel : PageModel
{
    private void Headers()
    {HttpContext.RequestAborted.ThrowIfCancellationRequested();Response.Headers.CacheControl="no-store";Response.Headers.XContentTypeOptions="nosniff";}
    public void OnGet()=>Headers();
    public async Task<IActionResult> OnGetReportAsync(string shape="square",string recipe="shape",bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(AnnotationShapesSample.Shapes,shape)<0||Array.IndexOf(AnnotationShapesSample.Recipes,recipe)<0)return NotFound();
        var result=await AnnotationShapesSample.Run(shape,recipe,asynchronous,HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string shape="square",string recipe="shape",bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(AnnotationShapesSample.Shapes,shape)<0||Array.IndexOf(AnnotationShapesSample.Recipes,recipe)<0)return NotFound();
        var result=await AnnotationShapesSample.Run(shape,recipe,asynchronous,HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();return File(result.Pdf,"application/pdf","fixed-"+shape+"-annotations.pdf");
    }
    public async Task<IActionResult> OnGetControlAsync(string shape="square",string control="empty-rectangle",bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(AnnotationShapesSample.Shapes,shape)<0||Array.IndexOf(AnnotationShapesSample.Controls,control)<0)return NotFound();
        var result=await AnnotationShapesSample.Control(shape,control,asynchronous,HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result){StatusCode=422};
    }
}
