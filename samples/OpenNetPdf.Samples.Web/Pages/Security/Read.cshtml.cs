using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Security;

public sealed class ReadModel(RasterSampleAdmission admission):PageModel
{
    private void Headers(){HttpContext.RequestAborted.ThrowIfCancellationRequested();Response.Headers.CacheControl="no-store";Response.Headers.XContentTypeOptions="nosniff";}
    public void OnGet()=>Headers();
    private static bool Known(string recipe)=>Array.IndexOf(SecurityReadSample.Recipes,recipe)>=0;
    public async Task<IActionResult> OnGetReportAsync(string recipe,bool asynchronous=true)
    {
        Headers();if(!Known(recipe))return NotFound();
        if(!admission.TryEnter())return StatusCode(StatusCodes.Status429TooManyRequests);
        try{using var result=await SecurityReadSample.Run(recipe,asynchronous,HttpContext.RequestAborted);HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result.Description);}
        finally{admission.Exit();}
    }
    public async Task<IActionResult> OnGetPixelsAsync(string recipe,bool asynchronous=true)
    {
        Headers();if(!Known(recipe))return NotFound();
        if(!admission.TryEnter())return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            using var result=await SecurityReadSample.Run(recipe,asynchronous,HttpContext.RequestAborted);
            var page=result.Page;Response.ContentType="application/octet-stream";Response.ContentLength=checked((long)page.Stride*page.Height);
            Response.Headers["X-Raster-Width"]=page.Width.ToString(CultureInfo.InvariantCulture);
            Response.Headers["X-Raster-Height"]=page.Height.ToString(CultureInfo.InvariantCulture);
            Response.Headers["X-Raster-Format"]="Rgba32StraightSrgb";
            var row=new byte[page.Stride];
            try{for(int y=0;y<page.Height;y++){HttpContext.RequestAborted.ThrowIfCancellationRequested();page.CopyRow(y,row);await Response.Body.WriteAsync(row,HttpContext.RequestAborted);}}
            finally{Array.Clear(row);}
            return new EmptyResult();
        }
        finally{admission.Exit();}
    }
    public IActionResult OnGetSource(string recipe)
    {
        Headers();if(!Known(recipe))return NotFound();
        if(!admission.TryEnter())return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(HttpContext.RequestAborted);
            deadline.CancelAfter(TimeSpan.FromSeconds(120));
            return File(SecurityReadSample.EncryptedSource(recipe,deadline.Token),"application/pdf","fixed-encrypted-teaching-input.pdf");
        }
        finally{admission.Exit();}
    }
    public async Task<IActionResult> OnGetControlAsync(string control,bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(SecurityReadSample.Controls,control)<0)return NotFound();
        if(!admission.TryEnter())return StatusCode(StatusCodes.Status429TooManyRequests);
        try{var result=await SecurityReadSample.Control(control,asynchronous,HttpContext.RequestAborted);HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result){StatusCode=422};}
        finally{admission.Exit();}
    }
    public async Task<IActionResult> OnGetImportReportAsync(string recipe,bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(SecurityImportSample.Recipes,recipe)<0)return NotFound();
        if(!admission.TryEnter())return StatusCode(StatusCodes.Status429TooManyRequests);
        try{var result=await SecurityImportSample.Run(recipe,asynchronous,HttpContext.RequestAborted);HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result);}
        finally{admission.Exit();}
    }
    public async Task<IActionResult> OnGetImportControlAsync(string control,bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(SecurityImportSample.Controls,control)<0)return NotFound();
        if(!admission.TryEnter())return StatusCode(StatusCodes.Status429TooManyRequests);
        try{var result=await SecurityImportSample.Control(control,asynchronous,HttpContext.RequestAborted);HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result){StatusCode=422};}
        finally{admission.Exit();}
    }
    public async Task<IActionResult> OnGetEditReportAsync(string recipe,bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(SecurityImportSample.EditRecipes,recipe)<0)return NotFound();
        if(!admission.TryEnter())return StatusCode(StatusCodes.Status429TooManyRequests);
        try{var result=await SecurityImportSample.EditRun(recipe,asynchronous,HttpContext.RequestAborted);HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result);}
        finally{admission.Exit();}
    }
    public async Task<IActionResult> OnGetEditControlAsync(string control,bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(SecurityImportSample.EditControls,control)<0)return NotFound();
        if(!admission.TryEnter())return StatusCode(StatusCodes.Status429TooManyRequests);
        try{var result=await SecurityImportSample.EditControl(control,asynchronous,HttpContext.RequestAborted);HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result){StatusCode=422};}
        finally{admission.Exit();}
    }
    public async Task<IActionResult> OnGetClearReportAsync(string recipe,bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(SecurityImportSample.ClearRecipes,recipe)<0)return NotFound();
        if(!admission.TryEnter())return StatusCode(StatusCodes.Status429TooManyRequests);
        try{var result=await SecurityImportSample.ClearRun(recipe,asynchronous,HttpContext.RequestAborted);HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result);}
        finally{admission.Exit();}
    }
    public async Task<IActionResult> OnGetClearControlAsync(string control,bool asynchronous=true)
    {
        Headers();if(Array.IndexOf(SecurityImportSample.ClearControls,control)<0)return NotFound();
        if(!admission.TryEnter())return StatusCode(StatusCodes.Status429TooManyRequests);
        try{var result=await SecurityImportSample.ClearControl(control,asynchronous,HttpContext.RequestAborted);HttpContext.RequestAborted.ThrowIfCancellationRequested();return new JsonResult(result){StatusCode=422};}
        finally{admission.Exit();}
    }
}
