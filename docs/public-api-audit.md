# OpenNetPDF public API review

This is the support boundary for the published 0.1.0-alpha.1 preview packages.
The [Core inventory](../api-baselines/OpenNetPdf.txt) and [Layout inventory](../api-baselines/OpenNetPdf.Layout.txt)
classify each public type and declared public member. Review individual overloads and
option properties before relying on them. A supported type can contain experimental members.

| Classification | Core types | Core members | Layout types | Layout members |
| --- | ---: | ---: | ---: | ---: |
| S · Supported | 49 | 403 | 21 | 231 |
| E · Experimental | 389 | 3,273 | 33 | 380 |
| I · Implementation-only | 0 | 2 | 0 | 0 |
| Total | 438 | 3,678 | 54 | 611 |

- **Supported** covers the [preview workflows and limits](guides/r1-guide.md). The preview can still change before a stable release.
- **Experimental** APIs are callable and subject to change. Keep them out of the default examples. This includes recovery, advanced flow layout and tagged structure editing.
- **Implementation-only** covers `PdfException.ResourceLimit` and `PdfException.UnsupportedFeature`. Other assemblies use these factories to report Core errors. Consumer code should catch `PdfException` and read its properties. Both factories remain public pending review.

## Measurements

Core supports `PdfLength`, `PdfLengthUnit`, fixed conversion factors and additional `PdfPageSize` presets. Existing point values, page constructors and Layout defaults remain valid. The earlier HTML prototype kept the helper in its Layout namespace. Use `OpenNetPdf` for the [Core conversions](guides/r1-guide.md#units-and-paper-sizes).

## Deferred validation

The additive `PdfDocument.OpenPreview` and `OpenPreviewAsync` APIs expose only page geometry and count. The [preview contract](guides/r1-guide.md#preview-page-geometry) requires a stable caller-owned source. [On-demand page access](guides/r1-guide.md#on-demand-page-access) through `OpenLazy` and `OpenLazyAsync` supports geometry and content-order text for selected inputs. The index stays alive until disposal or validation. Existing full opens retain their validation and ownership semantics.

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

## First-release support decisions

| Workflow | Supported entry points | Boundary |
| --- | --- | --- |
| Open and inspect | `PdfDocument.Open` and `OpenAsync`, page count and geometry, Document Info and stream feature inspection | Selected unencrypted PDFs and only the supported options in the inventory. Stream feature inspection inventories declarations. |
| Preview geometry | `OpenPreview` and `OpenPreviewAsync`, followed by `Validate` or `ValidateAsync` when full opening is required | Geometry and page count are provisional. Keep the seekable source available for validation. Use `OpenLazy` or `OpenLazyAsync` for provisional geometry and content-order text on selected pages. |
| Measurements | `PdfLength`, `PdfLengthUnit` and named `PdfPageSize` presets | Absolute lengths in PDF points. Custom builder page sizes round to whole points. |
| Extract and search | `GetPageText`, `PdfPageText.FindText` | Search uses content order. `AllContent` is supported and `VisibleOnly` is experimental. |
| Create and draw | `PdfDocumentBuilder.Create`, `AddPage`, `PdfPageBuilder.DrawText`, `DrawImage`, path and paint methods | Use supported static TrueType fonts, baseline Gray/RGB JPEG and selected PNG profiles, including PNG alpha masks. General opacity and blend modes are experimental. |
| Assemble | `ImportPages`, `ReorderPages`, `RemovePage`, `SetPageRotation`, `SetPageCropBox`, `ResizePage`, `AddTextStamp` | Page edits cover content and geometry. Crop retains hidden content. Text stamps support opaque overlays and underlays. Overloads that also manage navigation or structure are experimental. |
| Save | `Save`, `SaveAsync`, `PdfSaveReport` | Write a complete document to a separate destination. Use supported stream and scratch options, set `MaxOutputBytes` and discard partial output on failure. |
| Paginate | `PdfParagraphLayout` and `PdfTableReportLayout` planning and emission | Use `OpenNetPdf.Layout.PdfTableCell` for authoring. The extraction type `OpenNetPdf.PdfTableCell` is experimental. |

The two inventories are authoritative down to individual overloads, properties and enum values. The preview supports 704 entries across both packages, including 70 types and 634 members. The workflows above apply to the sync and async variants classified as supported. For example, the password parameter on `Validate` is present in the signature. The supported workflow uses it with the default null value on unencrypted input.

### Promotions after evidence review

| Workflow | Promoted | Evidence and scope |
| --- | --- | --- |
| On-demand page access | `OpenLazy`, `OpenLazyAsync`, `PdfLazyDocument` and all eight declared members | [DocumentPreviewTests](../tests/OpenNetPdf.Tests.Core/DocumentPreviewTests.cs) covers sync and async geometry and text, reference output, skipped malformed pages, work limits, cancellation, caller ownership and strict validation. Support is limited to the documented unencrypted inputs and supported content-order extraction options. |
| Page stroke styles | `SetLineWidth`, `SetLineCap`, `SetLineJoin`, `SetLineDash`, plus `PdfLineCap`, `PdfLineJoin` and their six values | [LineStyleAuthoringTests](../tests/OpenNetPdf.Tests.Core/LineStyleAuthoringTests.cs) verifies sync and async serialization, scoped graphics state, dash pattern ownership, and that rejected values leave output unchanged. This covers page authoring. |

### Experimental APIs that remain in the packages

| Keep experimental | Reason |
| --- | --- |
| Recovery, incremental writes, optimization and linearization | Admission, rewrite and preservation behavior need their own compatibility evidence. |
| Password-protected PDF opening, encryption, signing, redaction and sanitization | These workflows need independent verification of their security and output guarantees. |
| Forms, annotations, attachments, navigation and tagged structure | Document relationships and preservation need explicit support boundaries. The preview's basic page edits cover page content and geometry. |
| Visible-only extraction, pattern search, reading-order analysis and table extraction | The supported extraction contract is content-order text and glyph metrics with ordinal literal search. |
| Broader color and graphics profiles, advanced font handling and `PdfFlow*` | The initial graphics and layout contracts cover the documented resource profiles and paragraph and table pagination. |

| Candidate for a later promotion | Remaining verification |
| --- | --- |
| General transparency, shading and blend modes | The illustrated reports and pixel checks exercise selected options. They do not cover the full set of graphics-state combinations, including custom masks, isolation and knockout. |
| Unicode glyph advances and advanced font APIs | Check agreement between measurement, emitted glyph placement and text extraction across supported scripts and font profiles. |
| Trim and bleed boxes | Verify the box contract through creation, page import and resizing, then check the result with an independent reader. |
| Deferred direct-shading validation | Define the broader shading contract and verify failures across the supported output paths before exposing the timing option as supported. |

The inventories classify each remaining experimental entry. The decision applies to the tested paths above. Layout classifications remain as reviewed for the first release.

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

Use the chart, Harbor Ceramics invoice and three-page statement to demonstrate supported workflows. The Grid at Dusk and How a Leaf Learns Summer may appear in the gallery with a visible experimental graphics label. Keep known-defective tagged list numbering and text-flow operations out of the quickstart, package examples and supported workflows.

### Projects outside the preview packages

Publish only Core and Layout. Keep the separate rendering, SVG import and export, text, graphics, redaction, sanitization and signatures projects outside the first package release. Report Studio, HTML conversion, the browser playground, the specialized database writer and the native companion are separate initiatives. The SQLite download test covers streaming in the sample application.

### Compatibility for this preview

Retain current public signatures, including the experimental entries and the two implementation-only factories. Keep existing parameter names, including `token` on `PdfTableReportLayout.Emit`. Use the inventories and documentation to mark support. Blanket compiler diagnostics would change the build experience for early consumers and are outside this decision.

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
