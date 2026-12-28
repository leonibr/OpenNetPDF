# OpenNetPDF public API review

This is the proposed support boundary for the unpublished 0.1.0-alpha.1 packages.
The [Core inventory](../api-baselines/OpenNetPdf.txt) and [Layout inventory](../api-baselines/OpenNetPdf.Layout.txt)
classify each public type and declared public member. Review individual overloads and
option properties before relying on them. A supported type can contain experimental members.

| Classification | Core types | Core members | Layout types | Layout members |
| --- | ---: | ---: | ---: | ---: |
| S · Supported | 46 | 383 | 21 | 231 |
| E · Experimental | 392 | 3,293 | 33 | 380 |
| I · Implementation-only | 0 | 2 | 0 | 0 |
| Total | 438 | 3,678 | 54 | 611 |

- **Supported** covers the [preview workflows and limits](guides/r1-guide.md). The preview can still change before a stable release.
- **Experimental** APIs are callable and subject to change. Keep them out of the default examples. This includes recovery, advanced flow layout and tagged structure editing.
- **Implementation-only** covers `PdfException.ResourceLimit` and `PdfException.UnsupportedFeature`. Other assemblies use these factories to report Core errors. Consumer code should catch `PdfException` and read its properties. Both factories remain public pending review.

## Measurements

Core supports `PdfLength`, `PdfLengthUnit`, fixed conversion factors and additional `PdfPageSize` presets. Existing point values, page constructors and Layout defaults remain valid. The earlier HTML prototype kept the helper in its Layout namespace. Use `OpenNetPdf` for the [Core conversions](guides/r1-guide.md#units-and-paper-sizes).

## Deferred validation

The additive `PdfDocument.OpenPreview` and `OpenPreviewAsync` APIs expose only page geometry and count. The [preview contract](guides/r1-guide.md#preview-page-geometry) requires a stable caller-owned source. The experimental `OpenLazy` and `OpenLazyAsync` keep the index alive and resolve page geometry and text on demand. Both lazy text methods are experimental. Existing full opens retain their validation and ownership semantics.

## Document information compatibility

The optional `PdfDocumentInfo.CreationDate` and `ModificationDate` strings expose
PDF dates without normalization. Existing initializers need no changes.
Record equality includes both dates. Applications can now open PDFDocEncoding
Info text and standard date entries that previously failed admission.

## Namespace migration

Install `OpenNetPdf` and use `using OpenNetPdf;`. For paragraphs or tables install `OpenNetPdf.Layout`
and add `using OpenNetPdf.Layout;`. Layout references Core transitively.

Replace package references to `NPdf` and `NPdf.Layout` with `OpenNetPdf` and
`OpenNetPdf.Layout`. Update imports, fully qualified names and reflection strings to
the new namespaces, then recompile. This is a source and binary breaking change.
The library assemblies are now `OpenNetPdf.dll` and `OpenNetPdf.Layout.dll`. Update any
direct DLL references and assembly-name lookups. Type names, members, parameter
names and exception data keys are preserved. See the [repository naming map](naming.md) for the
new project paths.

## Recommended boundary for the first release

| Workflow | Supported entry points | Boundary |
| --- | --- | --- |
| Open and inspect | `PdfDocument.Open`, `GetPageInfo`, `GetDocumentInfo`, `InspectStreamFeatures` | Use the supported properties in `PdfOpenOptions`. Recovery is experimental. |
| Extract and search | `GetPageText`, `PdfPageText.FindText` | Search uses content order. `AllContent` is supported and `VisibleOnly` is experimental. |
| Create and draw | `PdfDocumentBuilder.Create`, `AddPage`, `PdfPageBuilder.DrawText`, `DrawImage`, path and paint methods | Use supported TrueType, JPEG and PNG profiles. Check individual options in the inventory. |
| Assemble | `ImportPages`, `ReorderPages`, `RemovePage`, `ResizePage`, `AddTextStamp` | The simple removal overload is supported. Overloads that also manage navigation or structure are experimental. |
| Save | `Save`, `SaveAsync`, `PdfSaveReport` | Set `MaxOutputBytes` to bound output. Discard partial output on failure. |
| Paginate | `PdfParagraphLayout` and `PdfTableReportLayout` planning and emission | Use `OpenNetPdf.Layout.PdfTableCell` for authoring. The extraction type `OpenNetPdf.PdfTableCell` is experimental. |

Keep the current classifications for `0.1.0-alpha.1`. The supported surface
covers opening, creating and assembling a document and, with Layout, planning and
emitting a report. Include sync and async entry points where listed in the inventory.

| Keep experimental | Reason |
| --- | --- |
| Recovery, incremental writes, optimization and linearization | Admission, rewrite and preservation behavior need their own compatibility evidence. |
| Encryption, signing, redaction and sanitization | These workflows need independent verification of their security and output guarantees. |
| Forms, annotations, attachments, navigation and tagged structure | Document relationships and preservation need explicit support boundaries. The preview's basic page edits cover page content and geometry. |
| Visible-only extraction, pattern search, reading-order analysis and table extraction | The supported extraction contract is content-order text and glyph metrics with ordinal literal search. |
| Rendering, broader color and graphics profiles, advanced font handling and `PdfFlow*` | The initial graphics and layout contracts cover the documented resource profiles and paragraph and table pagination. |

The Folio experiment adds line caps, joins, dashes and widths, Unicode glyph
advance measurement, trim and bleed boxes, and an option to defer direct-shading
geometry validation. These APIs are experimental. Existing callers need no migration.

Keep the caller-supplied scratch interfaces supported because they enable the
documented nonseekable stream workflows. Keep stream feature inspection supported
as an inventory of declarations. Its completeness flags describe the inventory
and its limits. Keep table placement and report-band results supported so callers
can inspect a plan before emitting it. The report feature set includes repeating
headers, page numbers, image cells and optional bands.

For `PdfTextExtractionOptions.OptionalContentMode`, support `AllContent` and
document it as the default. `VisibleOnly` and `OptionalContentState` stay
experimental. For removal, support `RemovePage(int, CancellationToken)`. The
overloads that manage navigation or structure stay experimental. Keep the two
exception factories classified as implementation-only.

The largest review decisions concern the shared Core types. Of 156 declared members
on `PdfDocumentBuilder`, 23 are supported. The corresponding counts are 11 of 51 on
`PdfDocument` and 17 of 44 on `PdfPageBuilder`. Only 29 of 134 `PdfOpenOptions`
properties and 17 of 115 `PdfBuildOptions` properties are in scope. Start with
[the settings for your task](../README.md#configure-a-workflow).

Keep the parameter name `token` on `PdfTableReportLayout.Emit` for now. Changing it
to `cancellationToken` would break named arguments. No proposed visibility reductions,
type removals or parameter renames have been applied.

## Verification and documentation

The [release script](../release.ps1) compares Release assemblies to both inventories,
including experimental and implementation-only entries. Each property counts once.
Constructors, enum values and generated public record members count separately.
Inherited and protected members are excluded. The check detects signature drift.
Behavioral compatibility and independent PDF interoperability require separate review.

The [Core](../src/OpenNetPdf/Package.md) and [Layout](../src/OpenNetPdf.Layout/Package.md)
quickstarts run against locally packed dependencies. XML documentation covers supported
types and members except generated record helpers such as equality, cloning and
deconstruction. See [contributing](../CONTRIBUTING.md#review-public-api-changes) for the review process.
