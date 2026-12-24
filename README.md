# NPdf

Create, inspect and assemble PDF documents in .NET 10. Core has no NuGet dependencies. Add **NPdf.Layout** for paginated paragraphs and tables.

**0.1.0-alpha.1** is an unpublished preview. See the [supported operations and limits](docs/implementation/examples/r1-guide.md) before choosing it for a workload. The assemblies also contain experimental APIs outside this scope.

| Install | Import | Start here |
| --- | --- | --- |
| NPdf | `NPdf` | [Draw and inspect a page](src/PdfLibrary.Core/Package.md) |
| NPdf.Layout | `NPdf.Layout` and `NPdf` | [Paragraphs and tables](src/PdfLibrary.Layout/Package.md) |

NPdf.Layout brings in Core automatically. The [API review](docs/public-api-audit.md) maps the proposed preview contract to individual public members.

## Create your first PDF

From the repository root, run `dotnet run --project samples/PdfLibrary.Web` and open the displayed address. The [sample catalog](docs/implementation/examples/README.md) maps each operation to a page.

For a local package feed, run `pwsh ./release.ps1` with the SDK in [global.json](global.json). In a .NET 10 console project, install Core with `dotnet add package NPdf --version 0.1.0-alpha.1 --source <absolute-path-to-artifacts/packages>`. Use this as Program.cs to write a single US Letter page and inspect it before saving the file.

```csharp
using NPdf;

var result = CreateAndInspect(CancellationToken.None);
File.WriteAllBytes("letter.pdf", result.Pdf);

static (byte[] Pdf, PdfPageInfo Page) CreateAndInspect(CancellationToken cancellationToken)
{
    using var output = new MemoryStream(new byte[4096], writable: true);
    output.SetLength(0);
    using (var builder = PdfDocumentBuilder.Create())
    {
        builder.AddPage(new PdfPageSize(612, 792));
        builder.Save(output, new PdfSaveOptions
        {
            LeaveOpen = true,
            MaxOutputBytes = 4096,
            Deadline = TimeSpan.FromSeconds(5)
        }, cancellationToken);
    }
    output.Position = 0;
    PdfPageInfo page;
    using (var document = PdfDocument.Open(output, new PdfOpenOptions
    {
        LeaveOpen = true,
        MaxInputBytes = 4096,
        MaxPages = 1,
        Deadline = TimeSpan.FromSeconds(5)
    }, cancellationToken))
        page = document.GetPageInfo(0, cancellationToken);

    cancellationToken.ThrowIfCancellationRequested();
    return (output.ToArray(), page); // Publish only this completed result.
}
```

## Configure a workflow

Start with defaults for a small trusted document. Set only the limits relevant to your operation. The example above uses a fixed buffer so the write cannot grow beyond 4 KiB.

| Task | Options to set first | Lifetime |
| --- | --- | --- |
| Read | `PdfOpenOptions.MaxInputBytes`, `MaxPages`, `Deadline` | Keep the source stable until the reader is disposed. |
| Import | `PdfImportOptions.MaxPagesPerImport`, `MaxCopiedBytes` | Dispose the source after a successful import. |
| Write | `PdfSaveOptions.MaxOutputBytes`, `LeaveOpen` | Discard partial output after failure. |
| Paginate | `PdfParagraphLayoutOptions.MaxPages` or `PdfTableReportOptions.MaxRows` | Dispose plans before their builder. |

For a quota refusal, check `PdfException.Code == "ResourceLimitExceeded"` and use `LimitName` to identify the budget. Log `Operation` and `FeatureId` for diagnosis. Cancellation raises `OperationCanceledException`.
For literal search, `document.GetPageText(0).FindText("First")` searches content order. Adjacent visual lines can join without a separator.

## Choose a workflow

- [Import pages](docs/implementation/examples/page-import.md) or [combine, stamp and reopen an invoice](docs/implementation/examples/product-workflow.md).
- [Lay out paragraphs](docs/implementation/examples/paragraph-layout.md) and [build table reports](docs/implementation/examples/table-reports.md).
- [Handle untrusted inputs](docs/implementation/examples/r1-guide.md#hostile-input-defaults) with explicit limits. Discard partial output after failures.

See [release notes](CHANGELOG.md), [contributing](CONTRIBUTING.md), [security reporting](SECURITY.md), the [MIT license](LICENSE) and [third-party notices](THIRD-PARTY-NOTICES).
