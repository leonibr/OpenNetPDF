using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Structure;

public sealed partial class StreamsModel : PageModel
{
    private void Headers(){HttpContext.RequestAborted.ThrowIfCancellationRequested();Response.Headers.CacheControl="no-store";Response.Headers.XContentTypeOptions="nosniff";}
    public void OnGet()=>Headers();
    public async Task<IActionResult> OnGetMultiWidgetTextScaleAsync(bool asynchronous=true)
    {
        Headers();var result=await StructureMultiWidgetTextScaleSample.Run(asynchronous,HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result);
    }
    public async Task<IActionResult> OnGetAppearanceReportAsync(string recipe="normal",bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(StructureAppearanceSample.Recipes,recipe)<0)return NotFound();
        var result=await StructureAppearanceSample.Run(recipe,asynchronous,HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetAppearanceDownloadAsync(string recipe="normal",bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(StructureAppearanceSample.Recipes,recipe)<0)return NotFound();
        var result=await StructureAppearanceSample.Run(recipe,asynchronous,HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();return File(result.Pdf,"application/pdf","fixed-appearance-stream-structure.pdf");
    }
    public async Task<IActionResult> OnGetAppearanceControlAsync(string control="wrong-owner",bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(StructureAppearanceFixtures.Controls,control)<0)return NotFound();
        var result=await StructureAppearanceSample.Control(control,asynchronous,HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result){StatusCode=422};
    }
    public async Task<IActionResult> OnGetReportAsync(string recipe="authored-form",bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(StructureStreamsSample.Recipes,recipe)<0)return NotFound();
        var result=await StructureStreamsSample.Run(recipe,asynchronous,HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result.Description);
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe="authored-form",bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(StructureStreamsSample.Recipes,recipe)<0)return NotFound();
        var result=await StructureStreamsSample.Run(recipe,asynchronous,HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();return File(result.Pdf,"application/pdf","fixed-form-stream-structure.pdf");
    }
    public async Task<IActionResult> OnGetControlAsync(string control="second-do",bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(StructureStreamsSample.Controls,control)<0)return NotFound();
        var result=await StructureStreamsSample.Control(control,asynchronous,HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result){StatusCode=422};
    }
}
