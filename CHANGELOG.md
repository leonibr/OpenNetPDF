# Release notes

## 0.1.0 (stable)

Install [Core](https://www.nuget.org/packages/OpenNetPdf/0.1.0) or
[Layout](https://www.nuget.org/packages/OpenNetPdf.Layout/0.1.0) from NuGet.org.

OpenNetPDF Core and Layout target .NET 10. The
[stable support matrix](docs/milestone-4-support-matrix.md) defines the
supported input profiles and workflows for inspection, selected-page access,
extraction, authoring, assembly, saving, and paragraph and table pagination.
The [compatibility policy](docs/milestone-4-compatibility-policy.md) covers
source and binary upgrades, saved PDFs, resource limits, and stream ownership.

For preview consumers, upgrade Core and Layout together. Layout declares a dependency on
the corresponding Core version. Review the support matrix for the profiles included
in the stable contract. The package gate recompiles a published-preview
consumer, replays its original binary against the replacement assemblies,
and reopens representative PDFs saved by the published packages.

## 0.1.0-alpha.3 (candidate)

Batches buffered raw embedded-font reads during asynchronous text extraction.
See the [large-document verification plan](docs/milestone-2-plan.md).

## 0.1.0-alpha.2 (candidate)

Added [runnable workflow examples](docs/guides/common-workflows.md) and
[repeatable package compatibility checks](tests/integration/PreviewCompatibility/README.md).
See the [candidate release notes](docs/guides/release-notes-0.1.0-alpha.2.md)
for scope and deferred test coverage.

## 0.1.0-alpha.1 (preview)

Install [Core](https://www.nuget.org/packages/OpenNetPdf/0.1.0-alpha.1) or
[Layout](https://www.nuget.org/packages/OpenNetPdf.Layout/0.1.0-alpha.1).
See the [GitHub prerelease](https://github.com/leonibr/OpenNetPDF/releases/tag/v0.1.0-alpha.1)
for downloads and checksums.

**Breaking change for project consumers.** OpenNetPDF replaces the `NPdf` and `NPdf.Layout`
package IDs with `OpenNetPdf` and `OpenNetPdf.Layout`. Import the matching namespaces,
update fully qualified names and reflection strings, and recompile. The library assemblies
are now `OpenNetPdf.dll` and `OpenNetPdf.Layout.dll`. Update any direct DLL references
or assembly-name lookups. See the [naming map](docs/naming.md) for project locations.

Core adds `PdfLength` and `PdfLengthUnit` for physical units and CSS pixels, plus A0 through A6, Legal, Tabloid and Ledger presets alongside Letter. Existing point-based APIs and layout defaults are unchanged.

Use `PdfDocument.OpenPreview` or `OpenPreviewAsync` for page count and layout on a seekable stream. [Validate later](docs/guides/r1-guide.md#preview-page-geometry) to obtain a full document. Existing opens keep their strict behavior.

The first preview targets .NET 10. Core supports selected PDF reading, writing, text extraction, image embedding, vector drawing and page assembly workflows. Layout adds paragraph and table pagination.

Document information now accepts PDFDocEncoding text and preserves supported creation and modification dates. This includes the creator, producer and creation date in the PDFsharp two-page comparison file.

Core supports on-demand page geometry and content-order text for selected unencrypted PDFs through `OpenLazy` and `OpenLazyAsync`. Page authoring supports stroke widths, caps, joins and dash patterns. See the [first-release support decisions](docs/public-api-audit.md#first-release-support-decisions).

Explore the [five-example gallery](docs/gallery/README.md) and [matched package benchmarks](docs/benchmarks/README.md). Experimental database streaming and the native companion package remain separate from these two NuGet packages.

See the [scope and exclusions](docs/guides/r1-guide.md). Rendering, signing, sanitization and tagged structure editing are outside the preview contract. Prerelease APIs may change. No throughput or memory baseline is claimed.
