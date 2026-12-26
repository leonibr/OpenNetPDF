# Release notes

## 0.1.0-alpha.1 (unpublished)

**Breaking change for project consumers.** OpenNetPDF replaces the `NPdf` and `NPdf.Layout`
package IDs with `OpenNetPdf` and `OpenNetPdf.Layout`. Import the matching namespaces,
update fully qualified names and reflection strings, and recompile. The library assemblies
are now `OpenNetPdf.dll` and `OpenNetPdf.Layout.dll`. Update any direct DLL references
or assembly-name lookups. See the [naming map](docs/naming.md) for project locations.

The first preview targets .NET 10. Core supports selected PDF reading, writing, text extraction, image embedding, vector drawing and page assembly workflows. Layout adds paragraph and table pagination.

See the [scope and exclusions](docs/guides/r1-guide.md). Rendering, signing, sanitization and tagged structure editing are outside the preview contract. Prerelease APIs may change. No throughput or memory baseline is claimed.
