# OpenNetPDF

Create, read and assemble PDFs in .NET 10. Install `OpenNetPdf` and import `OpenNetPdf`. Core has no NuGet dependencies. Add `OpenNetPdf.Layout` for paginated paragraphs and tables.

## Create and inspect one US Letter page

Paste this into Program.cs in a .NET 10 console app with implicit usings enabled. The page size is in points. Page indexes start at zero.

```csharp
using OpenNetPdf;

var token = CancellationToken.None;
using var buffer = new MemoryStream(new byte[4096], writable: true);
buffer.SetLength(0);
using (var builder = PdfDocumentBuilder.Create())
{
    var page = builder.AddPage(new(612, 792));
    page.MoveTo(72, 720, token);
    page.LineTo(540, 720, token);
    page.Stroke(token);
    builder.Save(buffer, new() { MaxOutputBytes = 4096 }, token);
}
buffer.Position = 0;
using (var document = PdfDocument.Open(buffer, new() { MaxInputBytes = 4096, MaxPages = 1 }, token))
    Console.WriteLine(document.GetPageInfo(0, token).MediaBox);

File.WriteAllBytes("drawing.pdf", buffer.ToArray());
```

## Choose the operation and limits

- Read with `PdfDocument.Open` or `OpenAsync`. Keep the source stable until disposal. For a nonseekable input supply the matching scratch factory and a scratch limit. Streams stay open by default.
- Use `GetPageText` and then `FindText` for literal search. Adjacent text runs can join across lines. Extraction follows PDF content order and does not perform OCR.
- Call `builder.ImportPages(source, [2, 0, 2])` to append three selected occurrences from a document with at least three pages. A failed import appends none. Already consumed work remains charged.
- For reading, set `MaxInputBytes`, `MaxPages` and `Deadline` on `PdfOpenOptions`. Use `PdfBuildOptions` for builder limits and `PdfSaveOptions.MaxOutputBytes` to bound the final document. Use a separate unpublished destination and discard partial output after failure.
- Catch `PdfException` and inspect `Code`, `Operation`, `FeatureId` and `LimitName`. For example, a save that exceeds its output budget reports `ResourceLimitExceeded` and `MaxOutputBytes`. Cancellation raises `OperationCanceledException`. Stream I/O failures can propagate directly.

This preview covers selected PDF profiles, fixed-position graphics, printable ASCII with supported static TrueType fonts, baseline Gray/RGB JPEG and selected PNG images. Unsupported inputs can fail explicitly. Advanced operations including recovery, signing and tagged structure editing are outside the supported preview.
