# OpenNetPDF

Create, read and assemble PDFs in .NET 10. Install `OpenNetPdf` and import `OpenNetPdf`. Core has no NuGet dependencies. Add `OpenNetPdf.Layout` for paginated paragraphs and tables.

For this preview, install into an existing .NET 10 project with `dotnet add package OpenNetPdf --version 0.1.0-alpha.3`. For a local preview, point `--source` to the directory containing both preview packages. See the [supported profiles and limits](https://github.com/leonibr/OpenNetPDF/blob/main/docs/guides/r1-guide.md).

## Create and inspect one US Letter page

Paste this into Program.cs in a .NET 10 console app with implicit usings enabled. The page size is in points. Page indexes start at zero.

```csharp
using OpenNetPdf;

var token = CancellationToken.None;
using var buffer = new MemoryStream(new byte[4096], writable: true);
buffer.SetLength(0);
using (var builder = PdfDocumentBuilder.Create())
{
    var page = builder.AddPage(PdfPageSize.Letter);
    decimal margin = PdfLength.FromInches(1m);
    page.MoveTo(margin, PdfLength.FromInches(10m), token);
    page.LineTo(PdfLength.FromInches(7.5m), PdfLength.FromInches(10m), token);
    page.Stroke(token);
    builder.Save(buffer, new() { MaxOutputBytes = 4096 }, token);
}
buffer.Position = 0;
using (var document = PdfDocument.Open(buffer, new() { MaxInputBytes = 4096, MaxPages = 1 }, token))
    Console.WriteLine(document.GetPageInfo(0, token).MediaBox);

File.WriteAllBytes("drawing.pdf", buffer.ToArray());
```

## Preview page layout before opening content

Run this example alongside the drawing from the first example. Preview reads the page tree and geometry. Use a direct `OpenAsync` when you already need a fully opened document.

```csharp
using OpenNetPdf;

await using var source = File.OpenRead("drawing.pdf");
var preview = await PdfDocument.OpenPreviewAsync(source);
Console.WriteLine($"{preview.PageCount} pages, first box {preview.GetPageInfo(0).MediaBox}");

// Only do this when content is needed. Errors in deferred content can surface here.
await using var document = await preview.ValidateAsync();
if (document.PageCount != preview.PageCount) throw new InvalidDataException();
```

Keep the caller-owned readable, seekable stream at position zero initially and its bytes unchanged until the document is disposed. Preview requires `LeaveOpen = true` (the default). Validation rewinds the source and runs the full reader once with fresh counters under the original limits. Use the default null password for supported unencrypted inputs. The synchronous pair is `OpenPreview` and `Validate`.

For sparse page access, use `OpenLazy` or `OpenLazyAsync` on the same kind of
stream. The reader resolves geometry and content-order text for selected pages.
Match the I/O mode used at open. Keep the source open and unchanged until
you dispose the lazy reader or, if validation succeeds, until you dispose the
returned document. Page count and geometry remain provisional until
`Validate` or `ValidateAsync` consumes the session and opens the full document.
On-demand text extraction excludes encrypted PDFs, tagged structure and AcroForms.

## Choose the operation and limits

- Read with `PdfDocument.Open` or `OpenAsync`. Keep the source stable until disposal. For a nonseekable input supply the matching scratch factory and a scratch limit. Streams stay open by default.
- Use `GetPageText` and then `FindText` for literal search. Adjacent text runs can join across lines. Extraction follows PDF content order and does not perform OCR.
- Set page stroke width, cap, join and dash pattern with `SetLineWidth`, `SetLineCap`, `SetLineJoin` and `SetLineDash`. The width and dash lengths are in user-space units.
- Call `builder.ImportPages(source, [2, 0, 2])` to append three selected occurrences from a document with at least three pages. A failed import appends none. Already consumed work remains charged.
- For reading, set `MaxInputBytes`, `MaxPages` and `Deadline` on `PdfOpenOptions`. Use `PdfBuildOptions` for builder limits and `PdfSaveOptions.MaxOutputBytes` to bound the final document. Use a separate unpublished destination and discard partial output after failure.
- Catch `PdfException` and inspect `Code`, `Operation`, `FeatureId` and `LimitName`. For example, a save that exceeds its output budget reports `ResourceLimitExceeded` and `MaxOutputBytes`. Cancellation raises `OperationCanceledException`. Stream I/O failures can propagate directly.

This preview covers selected PDF profiles, fixed-position graphics, printable ASCII with supported static TrueType fonts, baseline Gray/RGB JPEG and selected PNG images. Unsupported inputs can fail explicitly. Advanced operations including recovery, signing and tagged structure editing are outside the supported preview.
