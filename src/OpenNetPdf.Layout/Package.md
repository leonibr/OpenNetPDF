# OpenNetPdf.Layout

Paginate paragraphs and tables in .NET 10. Install `OpenNetPdf.Layout` to bring in Core automatically. Use `OpenNetPdf` for the builder and `OpenNetPdf.Layout` for layout.

Install into an existing .NET 10 project with `dotnet add package OpenNetPdf.Layout --version 0.1.0`. For a local feed, point `--source` to the directory containing both packages. See the [stable support matrix](https://github.com/leonibr/OpenNetPDF/blob/main/docs/milestone-4-support-matrix.md) and [compatibility policy](https://github.com/leonibr/OpenNetPDF/blob/main/docs/milestone-4-compatibility-policy.md).

Each example is a separate Program.cs for a console app with implicit usings enabled. Put a static TrueType font licensed for embedding in the working directory as `licensed-font.ttf`. The examples use printable ASCII.

## Paragraphs

```csharp
using OpenNetPdf;
using OpenNetPdf.Layout;

var token = CancellationToken.None;
using var builder = PdfDocumentBuilder.Create();
using var input = File.OpenRead("licensed-font.ttf");
var font = builder.EmbedTrueTypeFont(input, cancellationToken: token);
var style = new PdfParagraphStyle { Font = font, FontSize = 12, LineHeight = 18 };
using var plan = PdfParagraphLayout.Plan(builder,
    [new PdfParagraph("First paragraph.", style), new PdfParagraph("Second paragraph.", style)],
    new() { MaxPages = 2 }, token);
Console.WriteLine($"Pages planned: {plan.PageCount}");
PdfParagraphLayout.Emit(plan, token);
using var output = new MemoryStream();
await builder.SaveAsync(output, new() { MaxOutputBytes = 4194304 }, token);
await File.WriteAllBytesAsync("paragraphs.pdf", output.ToArray(), token);
```

## Table with a repeating header

```csharp
using OpenNetPdf;
using OpenNetPdf.Layout;

var token = CancellationToken.None;
using var builder = PdfDocumentBuilder.Create();
using var input = File.OpenRead("licensed-font.ttf");
var font = builder.EmbedTrueTypeFont(input, cancellationToken: token);
var style = new PdfParagraphStyle { Font = font };
PdfTableRow Row(string value) => new() { Cells = [new() { Text = value }] };
var report = new PdfTableReport
{
    ColumnWidths = [240],
    Header = Row("Item"),
    Rows = [Row("Notebook"), Row("Pencil")],
    DefaultTextStyle = style,
    PageNumberStyle = style
};
using var plan = PdfTableReportLayout.Plan(builder, report, new() { MaxRows = 10 }, token);
PdfTableReportLayout.Emit(plan, token);
using var output = new MemoryStream();
builder.Save(output, new() { MaxOutputBytes = 4194304 }, token);
File.WriteAllBytes("table.pdf", output.ToArray());
```

## Planning and failure

Dimensions are in points. The default page is 612 by 792 with 36-point margins. Use PdfParagraphLayoutOptions or PdfTableReportOptions for margins, page limits and deadlines. Rows stay together. Planning fails with `WordTooWide` if a word cannot fit on a line. Use the Reason and location properties on PdfParagraphLayoutException or PdfTableLayoutException to identify the problem. For quota failures inspect PdfException.LimitName.

Keep the builder alive throughout planning and emission. Fonts and images must belong to that builder. Dispose plans when finished. Emission can change the builder before failing. Use a fresh builder and publish output only after successful emission and save. Flow layout is experimental.
