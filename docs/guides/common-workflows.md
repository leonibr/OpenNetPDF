# Preview, extract, merge, and paginate PDFs

Use .NET 10 and an [installed preview package](../../README.md#install). Use
Core for the first three examples and Layout for the last. Copy one example
at a time into a console project's `Program.cs`.

To reproduce the examples, use [classic.pdf](../../tests/integration/PreviewCompatibility/classic.pdf)
and [mupdf-embedded-truetype.pdf](../../tests/fixtures/I08/mupdf-embedded-truetype.pdf).
For the table, use a static TrueType font licensed for embedding, such as
[ABeeZee](../../tests/fixtures/I11/ABeeZee-Regular.ttf) under the
[Open Font License](../../tests/fixtures/I11/OFL.txt).

## Preview page geometry and validate

Run with `dotnet run -- classic.pdf`. The preview gives provisional page
geometry in PDF points. Keep the seekable stream open and stable through
validation. Validation can still refuse content after preview succeeds.

```csharp
using OpenNetPdf;

await using var input = File.OpenRead(args[0]);
var options = new PdfOpenOptions { MaxInputBytes = 131_072, MaxPages = 8, LeaveOpen = true };
var preview = await PdfDocument.OpenPreviewAsync(input, options);
var box = preview.GetPageInfo(0).MediaBox;
Console.WriteLine(FormattableString.Invariant($"Provisional: {preview.PageCount} pages, first page {box.Right - box.Left} x {box.Top - box.Bottom} pt"));
await using var document = await preview.ValidateAsync();
Console.WriteLine(FormattableString.Invariant($"Validated: {document.PageCount} pages"));
```

## Extract and search text

Run with `dotnet run -- classic.pdf "Third page"`. Extraction returns text
in content order, which can differ from visual reading order. Page indexes
start at zero. The text budget limits the extracted UTF-16 code units.

```csharp
using OpenNetPdf;

await using var input = File.OpenRead(args[0]);
var options = new PdfOpenOptions { MaxInputBytes = 131_072, MaxPages = 8, LeaveOpen = true };
await using var document = await PdfDocument.OpenAsync(input, options);
var page = await document.GetPageTextAsync(0, new PdfTextExtractionOptions { MaxTextCodeUnits = 4096 });
Console.WriteLine(page.Text);
Console.WriteLine(FormattableString.Invariant($"Matches: {page.FindText(args[1]).Count}"));
```

## Merge selected pages

Run with `dotnet run -- classic.pdf mupdf-embedded-truetype.pdf merged.pdf`.
The first input needs at least two pages. The second contributes its first
page twice. Successful import owns the copied page data, so each stream can
close before saving. The example publishes a new file after a complete save
into memory capped by the output budget.

```csharp
using OpenNetPdf;

using var builder = PdfDocumentBuilder.Create();
await ImportAsync(args[0], [1, 0]);
await ImportAsync(args[1], [0, 0]);
using var buffer = new MemoryStream();
await builder.SaveAsync(buffer, new PdfSaveOptions { MaxOutputBytes = 1_048_576, LeaveOpen = true });
buffer.Position = 0;
await using var output = new FileStream(args[2], FileMode.CreateNew);
await buffer.CopyToAsync(output);

async Task ImportAsync(string path, int[] pages)
{
    await using var input = File.OpenRead(path);
    var open = new PdfOpenOptions { MaxInputBytes = 131_072, MaxPages = 8, LeaveOpen = true };
    await using var document = await PdfDocument.OpenAsync(input, open);
    await builder.ImportPagesAsync(document, pages,
        new PdfImportOptions { MaxPagesPerImport = 2, MaxCopiedBytes = 131_072 });
}
```

## Paginate a table

Run with `dotnet run -- ABeeZee-Regular.ttf report.pdf`. The example puts
six rows on two 240 by 172 point pages, with a repeated header and page
numbers. Keep the builder alive while the plan is in use. If emission fails,
discard that builder before retrying.

```csharp
using OpenNetPdf;
using OpenNetPdf.Layout;

using var builder = PdfDocumentBuilder.Create();
await using var fontFile = File.OpenRead(args[0]);
var font = builder.EmbedTrueTypeFont(fontFile);
var style = new PdfParagraphStyle { Font = font, FontSize = 10, LineHeight = 12 };
static PdfTableRow Row(string text) => new() { Cells = [new() { Text = text }] };
var report = new PdfTableReport
{
    Header = Row("Item"),
    Rows = [Row("Row 1"), Row("Row 2"), Row("Row 3"), Row("Row 4"), Row("Row 5"), Row("Row 6")],
    DefaultTextStyle = style,
    PageNumberStyle = style,
    ColumnWidths = [160]
};
using var plan = PdfTableReportLayout.Plan(builder, report,
    new PdfTableReportOptions { PageSize = new PdfPageSize(240, 172), MaxRows = 6, MaxPages = 2 });
PdfTableReportLayout.Emit(plan);
using var buffer = new MemoryStream();
await builder.SaveAsync(buffer, new PdfSaveOptions { MaxOutputBytes = 1_048_576, LeaveOpen = true });
buffer.Position = 0;
await using var output = new FileStream(args[1], FileMode.CreateNew);
await buffer.CopyToAsync(output);
```

If writing the final file fails, discard the partial destination. For large
outputs, use temporary file storage and publish only after the save succeeds.
See the [preview profiles and resource limits](r1-guide.md).
