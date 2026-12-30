# OpenNetPDF stable support matrix · draft

This matrix proposes the scope of the first stable contract for Core and
Layout on .NET 10. The current preview classifications are in the
[Core](../api-baselines/OpenNetPdf.txt) and [Layout](../api-baselines/OpenNetPdf.Layout.txt)
inventories. Those inventories identify the applicable overloads and option
properties. The [consumer guide](guides/r1-guide.md) lists defaults, units,
and resource limits. Each row below identifies the evidence available today
and the evidence needed before accepting the stable claim.

## Workflow and evidence

| Workflow and entry points | Proposed guarantee and supported profile | Evidence and remaining work |
| --- | --- | --- |
| Strict inspection via `PdfDocument.Open` and `OpenAsync`, `GetPageInfo`, and `GetDocumentInfo` | Selected unencrypted PDF 1.4–1.7 profiles. Return page count, inherited page geometry, and admitted Info fields under the configured limits. Keep a seekable source stable through disposal. The default is caller ownership. A nonseekable input requires the matching explicit scratch factory. | [C01–C03](milestone-1-plan.md#compatibility-matrix) cover classic and stream xrefs, geometry, Info, and `MaxPages` refusal. [Reader ownership tests](../tests/OpenNetPdf.Tests.Core/ReaderOwnershipTests.cs) cover the source lifecycle. Record [scratch](guides/async-explicit-scratch.md) and hybrid-xref evidence separately before including each profile in the release claim. |
| Geometry preview via `OpenPreview` and `OpenPreviewAsync`, then `Validate` or `ValidateAsync` | Return provisional count and geometry from a readable, seekable, caller-owned source, starting at zero. Keep the bytes stable for validation. With the default null password, validation runs the strict reader and can refuse deferred content. | C04 and C05 cover successful validation and a deferred JPEG refusal in both modes. [Preview tests](../tests/OpenNetPdf.Tests.Core/DocumentPreviewTests.cs) also exercise ownership and cancellation. |
| Selected page access via `OpenLazy` and `OpenLazyAsync` | Resolve geometry and content-order text for documented unencrypted inputs with a stable, seekable source. Exclude tagged structure and AcroForms from the selected-page profile. Match I/O mode to the open call and retain the source until validation completes or the lazy reader is disposed. | [C11](../tests/integration/PreviewCompatibility/README.md#stable-contract-cases) covers selected geometry and text, cancellation, caller ownership, and strict validation on the MuPDF fixture. [Preview tests](../tests/OpenNetPdf.Tests.Core/DocumentPreviewTests.cs) cover malformed unvisited pages and additional refusal boundaries. |
| Extraction and literal search via `GetPageText`, `GetPageTextAsync`, and `PdfPageText.FindText` | Extract in content order with the [declared text operators and font mappings](guides/r1-guide.md#text-extraction-and-search-matrix). Default to `AllContent` and match literals ordinally and case-sensitively. OCR, inferred reading order, and ink visibility are outside this contract. | C01/C02 and the package guide check exercise fixture text and a literal match. [Extraction tests](../tests/OpenNetPdf.Tests.Core/TextExtractionTests.cs) and [lifecycle tests](../tests/OpenNetPdf.Tests.Core/TextExtractionLifecycleTests.cs) exercise more mappings and bounds. Map the supported font, CMap, and Form combinations to specific cases before claiming broader interoperability. |
| Create and draw via `PdfDocumentBuilder.Create`, `AddPage`, `DrawText`, `DrawImage`, and the supported graphics-state/path members | Use page coordinates in points. Admit the documented static TrueType authoring repertoire, baseline Gray/RGB JPEG, and selected 8-bit noninterlaced PNG. Full font embedding is the default. Publish only complete output that fits the configured budgets. | [Text authoring](../tests/OpenNetPdf.Tests.Core/TrueTypeTextWriterTests.cs), [stroke styles](../tests/OpenNetPdf.Tests.Core/LineStyleAuthoringTests.cs), and [image workflows](../tests/OpenNetPdf.Tests.Web/R1FontImageDemoTests.cs) give source-level evidence. C08 covers authored text in a table. Verify each proposed image profile with independent output evidence before including it in package claims. |
| Assemble via `ImportPages` and `ImportPagesAsync`, page edits, and `AddTextStamp` | Preserve the order of requested page occurrences, including duplicates, for the admitted import resource closure. A rejected import appends no pages. Page edits cover content and geometry. Crop preserves hidden content and stamps use the documented opaque layering order. | C06 checks a two-producer merge against an independent reader. [Page workflow tests](../tests/OpenNetPdf.Tests.Web/R1PageWorkflowDemoTests.cs) exercise edits and stamps. Review the supported import limits and resource cases in the [import guide](guides/page-import.md) before extending the producer or relationship claims. |
| Save via `Save` and `SaveAsync` | Write a complete PDF to a separate destination on success. The destination stays open by default. Bound output with `MaxOutputBytes` and discard partial output after failure or cancellation. The caller owns publication. | C06/C08 cover completed output, C07 covers a bounded refusal and pre-cancellation, and C10 reopens saved public-preview output. [Save boundary tests](../tests/OpenNetPdf.Tests.Core/SaveBoundaryTests.cs) and the [SQLite HTTP sample evidence](milestone-3-results.md#report-generation-with-the-public-package) cover further failures and cleanup. |
| Paginate via `PdfParagraphLayout.Plan` / `Emit` and `PdfTableReportLayout.Plan` / `Emit` | Use the documented paragraph and fixed-column table profiles with a registered font. Planning and emission have separate limits. Layout defaults to Letter and 36-point margins. | C08/C09 cover table pagination and row-limit refusal. [C12](../tests/integration/PreviewCompatibility/README.md#stable-contract-cases) independently checks paragraph page breaks and hard lines, plus the planning page limit. [Layout workflow tests](../tests/OpenNetPdf.Tests.Web/R1LayoutWorkflowDemoTests.cs) cover additional paragraph and table recipes. |

## Producer and resource baseline

The package gate exercises a synthetic pypdf PDF 1.4 with a classic xref
table and a synthetic MuPDF PDF 1.7 with xref and object streams. The pypdf
fixture shares the embedded TrueType resource from the MuPDF input.
A separate two-page image fixture exercises a malformed JPEG marker during
validation. ABeeZee is the font used in the table. These examples establish
specific format and resource combinations. See the
[fixture provenance and reproduction commands](../tests/integration/PreviewCompatibility/README.md#fixtures).

## Proposed upgrade policy

- For supported APIs, preserve existing source calls and compiled consumers
  across compatible upgrades. Review parameter names, overload binding,
  defaults, return semantics, and typed failures. Use isolated package
  restores and a compiled consumer replay to cover both upgrade paths.
- Keep supported saved PDFs readable within the documented profile. Verify
  page count, geometry, content, and expected metadata in representative
  outputs. Compare bytes only where the contract explicitly requires byte
  identity.
- Keep source and destination ownership, resource limits, and cancellation
  part of the contract. Review any proposed change to a supported default
  with the same care as a signature change.
- Retain preview classifications for experimental members and the public
  implementation-only exception factories pending explicit disposition.
  Tag any proposed promotion, removal, or relocation with evidence of
  consumer impact and a migration path before release review.
- Treat platform support, accessibility conformance, trimming, and Native
  AOT as separately evidenced claims. This draft uses .NET 10 and the
  existing Windows and Linux release gate as the verification baseline.
  The [forward writer](milestone-3-results.md#forward-writer-decision) remains
  experimental.

## Initial package comparison

The Linux check used SDK 10.0.401 and strict pypdf 7.4.2 for independently
reading the saved PDFs. Each row includes the 19 sync/async variants of
C01–C10. Both alpha.3 runs also loaded the candidate DLLs into the compiled
alpha.1 consumer and repeated the same assertions with its original
dependency manifest and runtime configuration.

| Package source | Assembly source commit | Recompiled consumer | Alpha.1 binary replay |
| --- | --- | ---: | ---: |
| Published `0.1.0-alpha.1` | `026d765` | 19 passed | Baseline binary |
| Archived `0.1.0-alpha.3` from milestone two | `31a0ff3` | 19 passed | 19 passed |
| Worktree build of `0.1.0-alpha.3` at milestone three closeout | `7e82137` | 19 passed | 19 passed |

Both alpha.3 runs reproduced the baseline case verdicts and reopened the
published merge and table PDFs. The API inventory tool checked 4,116 Core
and 665 Layout signatures. These checks cover the exercised APIs, fixture
profiles, and saved PDFs. The full stable contract still requires the
remaining row-level evidence and candidate verification.

The [compatibility runner](../tests/integration/PreviewCompatibility/README.md#binary-upgrade)
records the complete archive, fixture, compiled consumer, replacement DLL
and output hashes. In the milestone worktree, the evidence is under
`artifacts/milestone-4/{published-binary,archived-alpha3,local-alpha3}/`.
The archived package pair comes from
[CI run 52727526375](https://github.com/leonibr/OpenNetPDF/actions/runs/52727526375).

| Package pair | Core archive SHA-256 | Layout archive SHA-256 |
| --- | --- | --- |
| Published alpha.1 | `1425e1e9671f8e4751e044e069fa7e83e555d07af5a0f7efdbf8267a60c4120e` | `d176349b29c7d129d39e2cf45f0fa18e05cf75c0ff49db56789c9ac44fe80cfa` |
| Archived alpha.3 | `f7ef2ff0fc43323f99ef41b42b4a053fca9ec6ba0e3ab017d65afd6a010b4f97` | `e287812f9f215dffd7a96aa498ed6e7ab0326d7c4302efb6baf7ba7aec570255` |
| Locally built alpha.3 | `403059917ea3799dc5d98ab80297d7869e1963906e37384a6cb891ced8f59291` | `aa22d02b32cc704573fb94c2288d689ee17134288918990ba2c0f808a636f01e` |

## Selected-page access and paragraph pagination

The expanded gate adds C11 and C12 in both I/O modes. All 23 cases passed on
published alpha.1. The archived and local alpha.3 pairs each passed all 23
recompiled cases and all 23 binary replay cases, with unchanged test verdicts
against the published baseline. Strict pypdf checked the paragraph geometry
and line order in each output. C10 also reopened the published paragraph
PDFs from both I/O modes. The new reports are in
`artifacts/milestone-4/workflow-coverage/`.
