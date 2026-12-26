# OpenNetPDF repository naming map

Use **OpenNetPDF** as the product name and `OpenNetPdf` as the C# and project prefix.
Project files use the same name as their containing folder. The solution is
`OpenNetPdf.slnx`.

| Area | Previous names | OpenNetPDF names |
| --- | --- | --- |
| Core | `src/PdfLibrary.Core` | `src/OpenNetPdf` |
| Layout | `src/PdfLibrary.Layout` | `src/OpenNetPdf.Layout` |
| Feature projects | `src/PdfLibrary.{Graphics,Redaction,Rendering,Sanitization,Signatures,Svg,Svg.Export,Text}` | `src/OpenNetPdf.{Graphics,Redaction,Rendering,Sanitization,Signatures,Svg,Svg.Export,Text}` |
| Web samples | `samples/PdfLibrary.Web` | `samples/OpenNetPdf.Samples.Web` |
| Native report samples and Folio Studio | `samples/PdfLibrary.ReportSamples` and `samples/PdfLibrary.ReportStudio` | `samples/OpenNetPdf.Samples.ReportSamples` and `samples/OpenNetPdf.Samples.ReportStudio` |
| Core and Web tests | `tests/PdfLibrary.Core.Tests` and `tests/PdfLibrary.Web.Tests` | `tests/OpenNetPdf.Tests.Core` and `tests/OpenNetPdf.Tests.Web` |
| SQLite browser test | `tools/SqliteBrowserDownload` | `tests/integration/OpenNetPdf.Tests.SqliteBrowserDownload` |
| API review and measurements | `tools/ApiReview` and `tools/PdfLibrary.Measurements` | `tools/OpenNetPdf.Tools.ApiReview` and `tools/OpenNetPdf.Tools.Measurements` |
| API inventories | `api/PdfLibrary.Core.txt` and `api/PdfLibrary.Layout.txt` | `api-baselines/OpenNetPdf.txt` and `api-baselines/OpenNetPdf.Layout.txt` |
| User guides | `docs/implementation/examples` | `docs/guides` |

## Consumer names

| Component | NuGet package ID | C# namespace | Assembly |
| --- | --- | --- | --- |
| Core | `OpenNetPdf` | `OpenNetPdf` | `OpenNetPdf.dll` |
| Layout | `OpenNetPdf.Layout` | `OpenNetPdf.Layout` | `OpenNetPdf.Layout.dll` |

The release script packs Core and Layout. Feature projects use the shared
`OpenNetPdf` namespace. Their assembly names match their projects, and their
existing package IDs are preserved. The measurements tool and its bundle entry names
retain their historical filenames. Folio and the native report samples use
`OpenNetPdf.Samples.Reporting` for their shared scene types.

Consumers upgrading from the old namespaces must update their package references,
imports, qualified names and reflection strings, then recompile. The API
inventories retain the same support classifications. Their filenames follow the
NuGet IDs, while IntelliSense filenames follow the assemblies.

The fixture IDs, fixture bytes and historical evidence manifests retain the paths
and names recorded at capture time. Use their matching historical source revision
to reproduce those captures.
