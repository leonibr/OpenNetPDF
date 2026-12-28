using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Svg;

public sealed class ExportModel(RasterSampleAdmission admission):PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl="no-store";Response.Headers.XContentTypeOptions="nosniff";
    }
    public void OnGet()=>Headers();
    private static bool Known(string recipe)=>Array.IndexOf(SvgExportSample.Recipes,recipe)>=0;
    public async Task<IActionResult> OnGetReportAsync(string recipe="fill-rules",bool asynchronous=true)
    {
        Headers();if(!Known(recipe))return NotFound();
        if(!admission.TryEnter())return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            using var result=await SvgExportSample.Run(recipe,asynchronous,HttpContext.RequestAborted);
            HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result.Description);
        }
        finally{admission.Exit();}
    }
    public Task<IActionResult> OnGetDownloadAsync(string recipe="fill-rules",bool asynchronous=true)
        =>WriteSvg(recipe,asynchronous,true);
    public Task<IActionResult> OnGetPreviewAsync(string recipe="fill-rules",bool asynchronous=true)
        =>WriteSvg(recipe,asynchronous,false);
    private async Task<IActionResult> WriteSvg(string recipe,bool asynchronous,bool attachment)
    {
        Headers();if(!Known(recipe))return NotFound();
        if(!admission.TryEnter())return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            using var result=await SvgExportSample.Run(recipe,asynchronous,HttpContext.RequestAborted);
            Response.ContentType="image/svg+xml";Response.ContentLength=result.Bytes.Length;
            Response.Headers.ContentDisposition=(attachment?"attachment":"inline")+"; filename=\"fixed-visual-page.svg\"";
            Response.Headers["Content-Security-Policy"]="default-src 'none'; sandbox";
            await Response.Body.WriteAsync(result.Bytes,HttpContext.RequestAborted);
            return new EmptyResult();
        }
        finally{admission.Exit();}
    }
    public async Task<IActionResult> OnGetSourceAsync(string recipe="fill-rules",bool asynchronous=true)
    {
        Headers();if(!Known(recipe))return NotFound();
        if(!admission.TryEnter())return StatusCode(StatusCodes.Status429TooManyRequests);
        byte[]? source=null;
        try
        {
            source=await SvgExportSample.Source(recipe,asynchronous,HttpContext.RequestAborted);
            Response.ContentType="application/pdf";Response.ContentLength=source.Length;
            Response.Headers.ContentDisposition="attachment; filename=\"fixed-svg-export-source.pdf\"";
            await Response.Body.WriteAsync(source,HttpContext.RequestAborted);return new EmptyResult();
        }
        finally{if(source is not null)Array.Clear(source);admission.Exit();}
    }
    public async Task<IActionResult> OnGetControlAsync(string control="output-cap",bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(SvgExportSample.Controls,control)<0)return NotFound();
        if(!admission.TryEnter())return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            var result=await SvgExportSample.Control(control,asynchronous,HttpContext.RequestAborted);
            HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result){StatusCode=422};
        }
        finally{admission.Exit();}
    }
}
