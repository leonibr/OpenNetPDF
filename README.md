<img src="docs/brand/opennetpdf.svg" alt="" width="72" align="right">

# OpenNetPDF

Create, inspect and assemble PDFs in C# on **.NET 10**. Draw vector graphics, embed fonts and images, and arrange paragraphs and tables across pages. Core has no NuGet dependencies.

[![Build and test](https://github.com/leonibr/OpenNetPDF/actions/workflows/ci.yml/badge.svg)](https://github.com/leonibr/OpenNetPDF/actions/workflows/ci.yml)
[![MIT license](https://img.shields.io/badge/license-MIT-13685c)](LICENSE)

**0.1.0-alpha.1 · Preview** &nbsp; [Sample gallery](https://leonibr.github.io/OpenNetPDF/examples/) · [Supported operations and limits](docs/guides/r1-guide.md) · [Benchmarks](docs/benchmarks/README.md)

## Pick a package

| Package | Use it for | Examples |
| --- | --- | --- |
| `OpenNetPdf` | Drawing, text extraction, page import and inspection | [Draw and inspect a page](src/OpenNetPdf/Package.md) |
| `OpenNetPdf.Layout` | Paragraphs, repeating table headers and page numbers | [Build a paginated report](src/OpenNetPdf.Layout/Package.md) |

Layout includes Core transitively. The [API review](docs/public-api-audit.md) distinguishes supported operations from experimental APIs in both assemblies.

## Install

Use the **.NET 10 SDK**. Choose a package source, then create your first PDF with the example below.

### From NuGet.org

`0.1.0-alpha.1` is available for [Core](https://www.nuget.org/packages/OpenNetPdf/0.1.0-alpha.1) and [Layout](https://www.nuget.org/packages/OpenNetPdf.Layout/0.1.0-alpha.1). To create your first PDF, run:

```sh
dotnet new console -n FirstChart -f net10.0 --no-restore
cd FirstChart
dotnet add package OpenNetPdf --version 0.1.0-alpha.1
```

For a report project, use `OpenNetPdf.Layout` in the package command. It installs Core transitively.

### From an extracted preview bundle

Download the offline bundle from the [GitHub prerelease](https://github.com/leonibr/OpenNetPDF/releases/tag/v0.1.0-alpha.1). Extract it to a fresh folder outside any source checkout. Open a terminal in the folder that contains both `.nupkg` files, then run:

```sh
dotnet new console -n FirstChart -f net10.0 --no-restore
cd FirstChart
dotnet add package OpenNetPdf --version 0.1.0-alpha.1 --source ..
```

If you previously installed another local build of the same version, set `NUGET_PACKAGES` to an empty directory before restoring. To build a feed from source, follow the [contributor instructions](CONTRIBUTING.md) and use the generated `artifacts/packages` directory as your source.

## Draw your first chart

Replace `FirstChart/Program.cs` with the example below, run `dotnet run --no-restore` in `FirstChart`, and open `letter.pdf`. Each bar is a closed path on a US Letter page. Coordinates are in points measured from the bottom left. Use `PdfLength.FromInches(0.5m)` for a 36-point offset. See [units and paper sizes](docs/guides/r1-guide.md#units-and-paper-sizes).

```csharp
using OpenNetPdf;

using var document = PdfDocumentBuilder.Create();
var page = document.AddPage(PdfPageSize.Letter);
page.SetFillRgb(0.05m, 0.46m, 0.43m);

int x = 66;
foreach (int height in new[] { 120, 240, 170, 320, 270, 410 })
{
    page.MoveTo(x, 180);
    page.LineTo(x + 60, 180);
    page.LineTo(x + 60, 180 + height);
    page.LineTo(x, 180 + height);
    page.ClosePath();
    page.Fill(PdfFillRule.Nonzero);
    x += 84;
}

using var output = new MemoryStream();
await document.SaveAsync(output, new() { MaxOutputBytes = 16_384 });
await File.WriteAllBytesAsync("letter.pdf", output.ToArray());
```

## Explore the samples

- [Sample gallery](docs/gallery/README.md) — download finished examples and inspect the C# that produced them in a local static site.
- [Report samples](samples/OpenNetPdf.Samples.ReportSamples/README.md) — explore two illustrated, three-page publications that also exercise experimental features.
- [Web catalog](docs/guides/README.md) — run `dotnet run --project samples/OpenNetPdf.Samples.Web` for individual operations, examples and limits.

## Configure a workflow

The chart uses an in-memory buffer for a small, bounded output. For large documents, save to a separate destination and publish it only after successful completion.

| Task | Options to set first | Lifetime |
| --- | --- | --- |
| Read | `PdfOpenOptions.MaxInputBytes`, `MaxPages`, `Deadline` | Keep the source stable until the reader is disposed. |
| Import | `PdfImportOptions.MaxPagesPerImport`, `MaxCopiedBytes` | Dispose the source after a successful import. |
| Write | `PdfSaveOptions.MaxOutputBytes`, `LeaveOpen` | Discard partial output after failure. |
| Paginate | `PdfParagraphLayoutOptions.MaxPages` or `PdfTableReportOptions.MaxRows` | Dispose plans before their builder. |

For a quota refusal, check `PdfException.Code == "ResourceLimitExceeded"` and use `LimitName` to identify the budget. Log `Operation` and `FeatureId` for diagnosis. Cancellation raises `OperationCanceledException`.
For literal search, `document.GetPageText(0).FindText("First")` searches content order. Adjacent visual lines can join without a separator.

## Choose a workflow

- [Preview, extract, merge, and paginate](docs/guides/common-workflows.md) with runnable console examples.
- [Import pages](docs/guides/page-import.md) or [combine, stamp and reopen an invoice](docs/guides/product-workflow.md).
- [Lay out paragraphs](docs/guides/paragraph-layout.md) and [build table reports](docs/guides/table-reports.md).
- [Handle untrusted inputs](docs/guides/r1-guide.md#hostile-input-defaults) with explicit limits. Discard partial output after failures.

See [release notes](CHANGELOG.md), [contributing](CONTRIBUTING.md), [security reporting](SECURITY.md), the [MIT license](LICENSE) and [third-party notices](THIRD-PARTY-NOTICES).
