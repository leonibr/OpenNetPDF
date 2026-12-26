using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class FlateStreamsModel : PageModel
{
    private const int Limit = 65536;

    public IActionResult OnGetRevisionCycleRefusal()
    {
        var token = HttpContext.RequestAborted;
        token.ThrowIfCancellationRequested();
        using var source = new MemoryStream(RevisionSampleInputs.LoadRefusal(token), writable: false);
        try
        {
            using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = Limit, LeaveOpen = true }, token);
        }
        catch (PdfException error) when (error.Code == "MalformedInput" && error.FeatureId == "PDF-001" && error.Operation == "Open")
        {
            token.ThrowIfCancellationRequested();
            Response.Headers.XContentTypeOptions = "nosniff";
            Response.Headers.CacheControl = "no-store";
            return new ContentResult { StatusCode = StatusCodes.Status422UnprocessableEntity,
                ContentType = "text/plain", Content = "The PDF contains an invalid revision chain." };
        }
        throw new InvalidOperationException("The fixed invalid revision chain unexpectedly allowed the PDF.");
    }

    public IActionResult OnGetRevisionInspect()
    {
        var token = HttpContext.RequestAborted;
        token.ThrowIfCancellationRequested();
        var inputs = new List<object>(3);
        foreach (var input in RevisionSampleInputs.Load(token))
        {
            PdfPageInfo page; PdfDocumentInfo? info; int count;
            using (var source = new MemoryStream(input.Bytes, writable: false))
            using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = Limit, LeaveOpen = true }, token))
            {
                count = reader.PageCount; page = reader.GetPageInfo(0, token); info = reader.GetDocumentInfo(token);
            }
            inputs.Add(new { label = input.Label, pageCount = count, mediaBox = page.MediaBox, info });
        }
        token.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return new JsonResult(new { preset = "Latest revisions", inputs });
    }

    public IActionResult OnGetObjectIndexRefusal()
    {
        var token = HttpContext.RequestAborted;
        token.ThrowIfCancellationRequested();
        using var source = new MemoryStream(ObjectSampleInputs.LoadRefusal(token), writable: false);
        try
        {
            using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = Limit, LeaveOpen = true }, token);
        }
        catch (PdfException error) when (error.Code == "MalformedInput" && error.FeatureId == "PDF-001" && error.Operation == "Open")
        {
            token.ThrowIfCancellationRequested();
            Response.Headers.XContentTypeOptions = "nosniff";
            Response.Headers.CacheControl = "no-store";
            return new ContentResult { StatusCode = StatusCodes.Status422UnprocessableEntity,
                ContentType = "text/plain", Content = "The PDF contains an invalid object-stream member reference." };
        }
        throw new InvalidOperationException("The fixed invalid member reference unexpectedly allowed the PDF.");
    }

    public IActionResult OnGetObjectInspect()
    {
        var token = HttpContext.RequestAborted;
        token.ThrowIfCancellationRequested();
        var inputs = new List<object>(3);
        foreach (var input in ObjectSampleInputs.Load(token))
        {
            PdfPageInfo page; PdfDocumentInfo? info; int count;
            using (var source = new MemoryStream(input.Bytes, writable: false))
            using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = Limit, LeaveOpen = true }, token))
            {
                count = reader.PageCount; page = reader.GetPageInfo(0, token); info = reader.GetDocumentInfo(token);
            }
            inputs.Add(new { label = input.Label, pageCount = count, mediaBox = page.MediaBox, info });
        }
        token.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return new JsonResult(new { preset = "Compressed objects", inputs });
    }

    public IActionResult OnGetXrefLimit()
    {
        var token = HttpContext.RequestAborted;
        token.ThrowIfCancellationRequested();
        using var source = new MemoryStream(XrefSampleInputs.LoadLimited(token), writable: false);
        try
        {
            using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = Limit,
                MaxIndirectObjects = 6, LeaveOpen = true }, token);
        }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" &&
            error.Operation == "Open" && error.LimitName == "MaxIndirectObjects")
        {
            token.ThrowIfCancellationRequested();
            Response.Headers.XContentTypeOptions = "nosniff";
            Response.Headers.CacheControl = "no-store";
            return new ContentResult { StatusCode = StatusCodes.Status422UnprocessableEntity,
                ContentType = "text/plain", Content = "The PDF exceeds the sample index-entry limit." };
        }
        throw new InvalidOperationException("The fixed index-entry limit unexpectedly allowed the PDF.");
    }

    public IActionResult OnGetXrefInspect()
    {
        var token = HttpContext.RequestAborted;
        token.ThrowIfCancellationRequested();
        var inputs = new List<object>(3);
        foreach (var input in XrefSampleInputs.Load(token))
        {
            PdfPageInfo page; PdfDocumentInfo? info; int count;
            using (var source = new MemoryStream(input.Bytes, writable: false))
            using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = Limit, LeaveOpen = true }, token))
            {
                count = reader.PageCount; page = reader.GetPageInfo(0, token); info = reader.GetDocumentInfo(token);
            }
            inputs.Add(new { label = input.Label, pageCount = count, mediaBox = page.MediaBox, info });
        }
        token.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return new JsonResult(new { preset = "Standalone xref indexes", inputs });
    }

    public IActionResult OnGetIntermediateLimit()
    {
        var token = HttpContext.RequestAborted;
        token.ThrowIfCancellationRequested();
        using var source = new MemoryStream(AsciiSampleInputs.LoadIntermediate(token), writable: false);
        try
        {
            using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = Limit,
                MaxContentBytesPerStream = 36, LeaveOpen = true }, token);
        }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" &&
            error.Operation == "Open" && error.LimitName == "MaxContentBytesPerStream")
        {
            token.ThrowIfCancellationRequested();
            Response.Headers.XContentTypeOptions = "nosniff";
            Response.Headers.CacheControl = "no-store";
            return new ContentResult { StatusCode = StatusCodes.Status422UnprocessableEntity,
                ContentType = "text/plain", Content = "The PDF exceeds the sample decoded-data limit." };
        }
        throw new InvalidOperationException("The fixed intermediate-data limit unexpectedly allowed the PDF.");
    }

    public IActionResult OnGetAsciiInspect()
    {
        var token = HttpContext.RequestAborted;
        token.ThrowIfCancellationRequested();
        var inputs = new List<object>(3);
        foreach (var input in AsciiSampleInputs.Load(token))
        {
            PdfPageInfo page; int count;
            using (var source = new MemoryStream(input.Bytes, writable: false))
            using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = Limit, LeaveOpen = true }, token))
            {
                count = reader.PageCount; page = reader.GetPageInfo(0, token);
            }
            inputs.Add(new { label = input.Label, pageCount = count, mediaBox = page.MediaBox });
        }
        token.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return new JsonResult(new { preset = "ASCII and ordered filters", pageCount = 1,
            supportedInputs = new[] { "ASCIIHex", "ASCII85", "ASCIIHex → Flate" }, inputs });
    }

    public IActionResult OnGetDecodedLimit()
    {
        var token = HttpContext.RequestAborted;
        token.ThrowIfCancellationRequested();
        using var source = new MemoryStream(Limit);
        WriteSquare(source, token); source.Position = 0;
        try
        {
            using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = Limit,
                MaxContentBytesPerStream = 1, LeaveOpen = true }, token);
        }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" &&
            error.Operation == "Open" && error.LimitName == "MaxContentBytesPerStream")
        {
            token.ThrowIfCancellationRequested();
            Response.Headers.XContentTypeOptions = "nosniff";
            Response.Headers.CacheControl = "no-store";
            return new ContentResult { StatusCode = StatusCodes.Status422UnprocessableEntity,
                ContentType = "text/plain", Content = "The PDF exceeds the sample decoded-data limit." };
        }
        throw new InvalidOperationException("The fixed decoded-data limit unexpectedly allowed the PDF.");
    }

    public IActionResult OnGetInspect()
    {
        var token = HttpContext.RequestAborted;
        token.ThrowIfCancellationRequested();
        using var plain = new MemoryStream(Limit);
        WriteSquare(plain, token); plain.Position = 0;
        var inputs = new List<object>(8);
        void Inspect(string label, Stream source)
        {
            PdfPageInfo page; int count;
            using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = Limit, LeaveOpen = true }, token))
            {
                count = reader.PageCount; page = reader.GetPageInfo(0, token);
            }
            inputs.Add(new { label, pageCount = count, mediaBox = page.MediaBox });
        }
        Inspect("Plain Flate", plain);
        foreach (var input in FlateSampleInputs.Load(token))
        {
            using var source = new MemoryStream(input.Bytes, writable: false);
            Inspect(input.Label, source);
        }
        token.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return new JsonResult(new { preset = "Compressed vector paths", pageCount = 1,
            supportedInputs = new[] { "Plain Flate", "TIFF2", "PNG10", "PNG11", "PNG12", "PNG13", "PNG14", "PNG15" }, inputs });
    }

    public IActionResult OnGetDownload()
    {
        var token = HttpContext.RequestAborted;
        token.ThrowIfCancellationRequested();
        using var output = new MemoryStream(Limit);
        WriteSquare(output, token);
        var bytes = output.ToArray();
        token.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return File(bytes, "application/pdf", "compressed-vector.pdf");
    }

    private static void WriteSquare(Stream output, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new PdfPageSize(100, 100));
        page.MoveTo(10, 10, token); page.LineTo(30, 10, token);
        page.LineTo(30, 30, token); page.LineTo(10, 30, token);
        page.ClosePath(token); page.Fill(PdfFillRule.Nonzero, token);
        builder.Save(output, new PdfSaveOptions { ContentCompression = PdfContentCompression.Flate,
            MaxOutputBytes = Limit, LeaveOpen = true }, token);
    }
}
