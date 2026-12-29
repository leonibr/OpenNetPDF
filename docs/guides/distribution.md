# OpenNetPDF package identity, dependencies and redistribution

Install the preview from NuGet.org or use the local feed from the
[GitHub prerelease bundle](https://github.com/leonibr/OpenNetPDF/releases/tag/v0.1.0-alpha.1).
See the [installation instructions](../../README.md#install).

Try the shared Web journey at `/release/distribution`: obtain the exact embedded
first-party licence and aggregate third-party notices, then follow the existing
[blank-writer](../../src/OpenNetPdf/README.md) and [composed workflow](product-workflow.md) examples.
The output-limit control uses the existing writer refusal; no new parser or upload
surface is introduced. Each notice download is limited to 65,536 bytes and uses a
fixed resource and filename, with cancellation checked before reading and before
returning an attachment. Query parameters cannot select a file or remote source.

## Use the existing APIs

Each package ID matches its public namespace.
Both packages target the portable `net10.0` framework and contain managed
assemblies, without OS-specific package variants or runtime identifiers. Consumers
use the same package on different operating systems. The selected R1
[managed Flate/PNG codec](codec-hosts.md) has no library-imposed runtime-patch,
OS, architecture or RID gate.

Replace the earlier `NPdf` and `NPdf.Layout` package references and imports with
`OpenNetPdf` and `OpenNetPdf.Layout`. Update qualified type names and recompile.
Update direct DLL references to `OpenNetPdf.dll` and `OpenNetPdf.Layout.dll`.
During development use project references to
`src/OpenNetPdf/OpenNetPdf.csproj` and, when needed,
`src/OpenNetPdf.Layout/OpenNetPdf.Layout.csproj`, as the shared Web sample does.
The release script tests each package in its own console project using a local feed.

```csharp
using OpenNetPdf;

using var builder = PdfDocumentBuilder.Create();
builder.AddPage(new PdfPageSize(612, 792));
using var output = new MemoryStream(new byte[4096], writable: true);
output.SetLength(0);
builder.Save(output, new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = 4096 });
// Publish only after Save succeeds; the caller owns output.
```

The existing `/features/PDF-003?handler=Download` journey creates this bounded
blank page; `?handler=Limit` demonstrates an output-limit refusal. These API examples
do not prove that a NuGet package installs or contains the intended files.

## Runtime and project dependency inventory

This is a source inventory from current project files, the central package pins and
existing notices. It is not a resolved-package audit or vulnerability assessment.
All projects target .NET 10 through `Directory.Build.props`; the .NET runtime/SDK
and ASP.NET shared framework have their own distribution terms and are not bundled
inside either library package.

| First-party module | Direct first-party dependencies | External NuGet references | R1 package preparation |
| --- | --- | --- | --- |
| Core | None | None; Core lock file has an empty net10.0 dependency set | `OpenNetPdf` |
| Layout | Core | None | `OpenNetPdf.Layout` |
| Text | Core | None | Later train |
| Graphics | Core | None | Later train |
| Rendering | Core, Text, Graphics | None | Later train |
| Redaction | Core, Text, Graphics | None | Later train |
| Sanitization | Core | None | Later train |
| Signatures | Core | None | Later train |
| Svg | Core, Text | None | Later train |
| Svg.Export | Core, Text, Graphics, Rendering | None | Later train |

The Web sample references the modules it demonstrates, including later-train code;
it is not a dependency of Core or Layout. The measurement executable depends on
Core and is not packable. Its existing evidence facilities are outside this ticket.
The source trees retain later-train implementations; packaging the Core assembly
does not establish acceptance of every API contained in it.

## Shipped third-party material

Both packages explicitly include root [LICENSE](../../LICENSE) and
[THIRD-PARTY-NOTICES](../../THIRD-PARTY-NOTICES). The first-party licence is MIT,
copyright Ashley Marques. Third-party terms continue to apply to their own material.
The aggregate includes the full notices below, including permission, conditions
and disclaimers, rather than only links or licence labels.

| Material | Included source | Retained terms |
| --- | --- | --- |
| Adobe Standard Latin names/metrics | Core font import data | BSD-3-Clause; Adobe copyright and non-endorsement condition |
| fontTools 4.60.1 CFF identities | `Fonts/CffStandardData.cs` | Upstream MIT; Just van Rossum copyright; no fontTools runtime dependency |
| Unicode 17 shaping data | `ShapingUnicode*` | Unicode License v3, source attribution and adaptation notes |
| Unicode 17 paragraph/bidi/grapheme properties | `ParagraphUnicode*` | Unicode License v3, source attribution and adaptation notes |
| Unicode 17 line-break data and UAX #14 adaptation | `ParagraphLineBreaking*` | Unicode License v3, source attribution and adaptation notes |
| Unicode 3.2 normalization data | `Unicode32RawData.cs` | Unicode notice; fixed UnicodeData and CompositionExclusions attribution |
| RFC 3454 stringprep tables | `Unicode32RawData.cs` | Separate Internet Society copyright, permission and disclaimer from the [RFC's full copyright statement](https://www.rfc-editor.org/rfc/rfc3454.txt) |

Core also retains its five existing individually packed licence files, including
the three Unicode component notices. No upstream notice is replaced by the root
MIT declaration. The aggregate lists all embedded material even when its consuming
workflow belongs to a later train. It does not expand supported scripts, fonts,
algorithms or conformance claims.

OFL fonts such as ABeeZee, Source Sans 3 and the other sample/test fixtures remain
in sample/test asset directories with their existing notices and reserved-name
requirements. Neither Core nor Layout includes font binaries. Consumers supply
their own appropriately licensed font programs for embedding; the first-party MIT
licence does not grant rights to those programs or to arbitrary input PDFs.

## Development dependencies

Only the two test projects declare third-party NuGet references. The following
direct versions come from `Directory.Packages.props`; licence expressions were
read from the matching locally cached upstream package metadata. All these test
references retain `PrivateAssets=all`. They are not runtime dependencies of Core
or Layout. This list does not re-resolve or certify transitive test dependencies.

| Direct package | Pinned version | Upstream licence | Consumers |
| --- | --- | --- | --- |
| xunit.v3 | 3.2.2 | Apache-2.0 | Core.Tests, Web.Tests |
| xunit.runner.visualstudio | 3.1.4 | Apache-2.0 | Core.Tests, Web.Tests |
| Microsoft.NET.Test.Sdk | 18.0.1 | MIT | Core.Tests, Web.Tests |
| PdfPig | 0.1.14 | Apache-2.0 | Core.Tests, Web.Tests |
| Microsoft.AspNetCore.Mvc.Testing | 10.0.12 | MIT | Web.Tests |

## Limitations

The smoke test creates and reopens a single page and loads Layout. It does not cover every API. See the [preview limitations](release-notes-0.1.0-alpha.1.md).
