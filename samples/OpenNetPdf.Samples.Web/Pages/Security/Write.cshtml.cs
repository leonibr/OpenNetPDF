using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Security;

public sealed class WriteModel(RasterSampleAdmission admission):PageModel
{
    private void Headers(){HttpContext.RequestAborted.ThrowIfCancellationRequested();Response.Headers.CacheControl="no-store";Response.Headers.XContentTypeOptions="nosniff";}
    public void OnGet()=>Headers();
    private static bool Known(string recipe)=>Array.IndexOf(SecurityWriteSample.Recipes,recipe)>=0;
    public async Task<IActionResult> OnGetReportAsync(string recipe="blank-generated-owner",bool asynchronous=true)
    {
        Headers();if(!Known(recipe))return NotFound();if(!admission.TryEnter())return StatusCode(StatusCodes.Status429TooManyRequests);
        try{using var result=await SecurityWriteSample.Run(recipe,asynchronous,HttpContext.RequestAborted);HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result.Description);}
        finally{admission.Exit();}
    }
    public async Task<IActionResult> OnGetDownloadAsync(string recipe="blank-generated-owner",string variant="first",bool asynchronous=true)
    {
        Headers();if(!Known(recipe)||variant is not("first" or "second"))return NotFound();if(!admission.TryEnter())return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            using var result=await SecurityWriteSample.Run(recipe,asynchronous,HttpContext.RequestAborted);var bytes=result.Bytes(variant);
            Response.ContentType="application/pdf";Response.ContentLength=bytes.Length;
            Response.Headers.ContentDisposition="attachment; filename=\"encrypted-teaching-copy.pdf\"";
            await Response.Body.WriteAsync(bytes,HttpContext.RequestAborted);return new EmptyResult();
        }
        finally{admission.Exit();}
    }
    public async Task<IActionResult> OnGetControlAsync(string control="missing-user",bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(SecurityWriteSample.Controls,control)<0)return NotFound();if(!admission.TryEnter())return StatusCode(StatusCodes.Status429TooManyRequests);
        try{var result=await SecurityWriteSample.Control(control,asynchronous,HttpContext.RequestAborted);HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result){StatusCode=422};}
        finally{admission.Exit();}
    }
}
