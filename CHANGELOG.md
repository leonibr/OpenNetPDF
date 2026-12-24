# Release notes

## 0.1.0-alpha.1 (unpublished)

**Breaking change for project consumers.** Replace `using PdfLibrary;` with `using NPdf;` and `using PdfLibrary.Layout;` with `using NPdf.Layout;`. Update fully qualified type names and recompile. Assembly names remain unchanged.

The first preview targets .NET 10. Core supports selected PDF reading, writing, text extraction, image embedding, vector drawing and page assembly workflows. Layout adds paragraph and table pagination.

See the [scope and exclusions](docs/implementation/examples/r1-guide.md). Rendering, signing, sanitization and tagged structure editing are outside the preview contract. Prerelease APIs may change. No throughput or memory baseline is claimed.
