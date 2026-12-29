# OpenNetPDF 0.1.0-alpha.1

This .NET 10 preview includes Core and optional Layout. See
[installation](../../README.md#install) and the [consumer guide](r1-guide.md).
The [GitHub prerelease](https://github.com/leonibr/OpenNetPDF/releases/tag/v0.1.0-alpha.1)
includes the offline bundle, sample gallery and benchmark downloads.

## Packages and usage

- `OpenNetPdf`: the bounded reader/writer and selected document operations.
- `OpenNetPdf.Layout`: optional paragraph/table pagination, depending only on OpenNetPdf.

Both packages target portable `net10.0`. Public namespaces are `OpenNetPdf` and
`OpenNetPdf.Layout`. Recompile earlier project consumers after updating imports. Core has no
NuGet package dependencies. First-party code is MIT, with the complete applicable
third-party notices included in both packages. Sample/test font binaries are not
included.

Start with the [R1 consumer guide](r1-guide.md),
[distribution instructions](distribution.md), or the shared Web sample's
`/release/distribution` page. The preview guide describes the scope
and its resource limits.

## Selected R1 surfaces

The declared profiles cover strict PDF opening and page inspection, blank and
multipage writing, Flate/ASCII filters and predictors, xref/object streams and
latest-revision inspection, vectors, explicit Full/Subset TrueType embedding,
text extraction/literal search, JPEG/PNG images and alpha, page import/merge/split,
structural page edits, text stamps, Document Info, paragraph/table/invoice layout,
and the delivered async/scratch workflows. The guide's matrix defines exact
supported inputs, resource limits, ownership and diagnosed refusals. Strict Open
covers selected unencrypted PDF 1.4 through 1.7 profiles. Supported Document Info
text fields accept PDFDocEncoding or UTF-16BE with a byte-order mark. Core also
supports absolute length conversions and named page sizes, plus provisional page
count and geometry through OpenPreview and OpenPreviewAsync. Use Validate or
ValidateAsync for a strict open after preview. OpenLazy and OpenLazyAsync support
on-demand geometry and content-order text for selected unencrypted PDFs. Page
vector strokes support line widths, caps, joins and dashes.

See the [first-release support decisions](../public-api-audit.md#first-release-support-decisions)
for the shipped packages, supported member inventories and experimental workflows.

## Independent checks on Linux x64

pypdf 7.4.2 opened all four PDFs produced by the package examples in strict
mode. MuPDF 1.28.7 rendered all four and extracted the expected paragraph and
table text. Both readers confirmed US Letter geometry. OpenNetPDF opened a two-page
PDF 1.4 classic-xref file from pypdf, read its title, and imported pages in the
order `[1, 0, 1]`. Both readers verified the output page order by geometry.

OpenNetPDF opened MuPDF-generated PDF 1.7 files from both a default save and a save
with xref and object streams. Both files kept MuPDF's original catalog, which
contains a direct `/Info` dictionary with a single `/Producer` string. OpenNetPDF
tolerates that marker during page reading and import. `GetDocumentInfo` reads
metadata from the trailer. For the streamed file, OpenNetPDF normalizes object zero's
one-byte free sentinel from 255 to 65535. Both inputs passed sync and async
import and save, and MuPDF rendered all four outputs in the expected page order.

A second check used three-page PDF 1.7 inputs with embedded ABeeZee TrueType
text, 8-bit RGB images and grayscale soft masks. PyMuPDF 2.3 generated the pages
with MuPDF 1.28.7. The inputs covered classic xref, xref and object streams,
and baseline JPEG with a JFIF 1.2 marker. pypdf 7.4.2 also serialized a separate
classic-xref copy of the Flate image input. The passing inputs used Flate for
sampled image streams and matching PostScript font names and `CapHeight` in
the font dictionaries.

The local OpenNetPDF package opened all four inputs through both sync and async APIs,
extracted the expected text, found the literal query on each page, and imported
pages in order `[2, 0, 1, 2]`. pypdf in strict mode recovered the expected text
from all eight outputs. In MuPDF, all 32 output pages matched the corresponding
source page's geometry, image count and rendered RGB pixel bytes at the default
render scale.

The image compatibility fixes let OpenNetPDF open the four original MuPDF text and
image files and extract their text through both sync and async APIs. A separate
two-page PDF saved with MuPDF's default options contained a baseline JPEG with
a JFIF 1.1 marker and an unfiltered RGB image with a grayscale soft mask. Both
unfiltered streams carry empty `/DecodeParms` dictionaries. OpenNetPDF imported the
pages in order `[1, 0, 1]` and saved through both APIs. MuPDF rendered all six
output pages pixel-identically to the corresponding source pages. Direct sync
and async JPEG registration also rendered pixel-identically.

The reader now imports the four original MuPDF text-and-image PDFs through
both sync and async APIs. For the embedded Identity-H TrueType font, it matches
the Type0 and descriptor full name and the descendant PostScript name to the
embedded font's name table. This profile accepts an omitted `CapHeight`.
pypdf recovered the expected text in the new page order from all eight outputs.
MuPDF verified the embedded font program and `ToUnicode` bytes and rendered
all 32 pages pixel-identically to the corresponding source pages.

NuGet Audit reported no known vulnerable direct or transitive packages across
the 14 solution projects using NuGet.org advisory data. This checks published
dependency advisories. An independent review of OpenNetPDF's parser and resource
limits remains open.

The portability increment replaces the R1 platform-codec dependency with bounded
managed RFC 1950/1951 decoding and deterministic encoding. 
No new PDF grammar or filter variant is added.

## Known limits

This prerelease does not accept every API shipped in Core. Later-train rendering,
signing, sanitization, tagged-structure and other APIs retain their separate
implementation/verification status. The release test lists contain 204 skipped cases: 140 measurement or source-evidence
tests and 64 paused tagged-structure tests. The active tests check the bounded
refusal of both Arabic annotation stamp recipes. Object-stream and revision
reader fixture tests run independently of the historical measurement tools.

Paused ListNumbering/text-flow Layout authoring has known serialization and
same-builder storage-accounting defects. Discard any builder used through those
affected set/clear APIs before starting a supported R1 workflow. Nested tagged-Form
editing also has a known refusal. See the [attribute limitations](structure-attributes.md)
and [tagged-Form limitations](tagged-form-content-edits.md). These APIs remain
callable; the exclusions are not runtime isolation or a correctness claim.

CPU, allocation, peak-memory and low-memory measurements are pending. Broader
PDF interoperability, fuzz and corpus coverage, browser execution, trimming and
NativeAOT verification remain open.
