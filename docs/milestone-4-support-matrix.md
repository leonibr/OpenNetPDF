# OpenNetPDF stable support matrix

This matrix proposes the scope of the first stable contract for Core and
Layout on .NET 10. The current preview classifications are in the
[Core](../api-baselines/OpenNetPdf.txt) and [Layout](../api-baselines/OpenNetPdf.Layout.txt)
inventories. Those inventories identify the applicable overloads and option
properties. The [consumer guide](guides/r1-guide.md) lists defaults, units,
and resource limits. The proposed stable scope is the intersection of supported inventory entries
and the workflow profiles below. Broader preview profiles remain available
under the existing preview classifications. See the proposed
[compatibility policy](milestone-4-compatibility-policy.md) for the approval
and change process.

## Workflow and evidence

| Workflow and entry points | Proposed guarantee and supported profile | Evidence and scope limits |
| --- | --- | --- |
| Strict inspection via `PdfDocument.Open` and `OpenAsync`, `GetPageInfo`, and `GetDocumentInfo` | Read selected unencrypted classic-xref and xref/object-stream documents on a readable, seekable stream at position zero. Return page count, inherited page geometry, and admitted Info fields within configured limits. The default is caller ownership. Keep bytes stable through disposal. | [C01–C03](milestone-1-plan.md#compatibility-matrix) cover classic and stream xrefs, geometry, Info, and `MaxPages` refusal. [Reader ownership tests](../tests/OpenNetPdf.Tests.Core/ReaderOwnershipTests.cs) cover the source lifecycle. [Explicit scratch](guides/async-explicit-scratch.md) and hybrid xrefs remain preview profiles for this release decision. |
| Geometry preview via `OpenPreview` and `OpenPreviewAsync`, then `Validate` or `ValidateAsync` | Return provisional count and geometry from a readable, seekable, caller-owned source at position zero with `LeaveOpen = true`. With the default null password, validation runs the strict reader and can refuse deferred content. Keep the source open and stable through disposal of the validated document. | C04 and C05 cover successful validation and a deferred JPEG refusal in both modes. [Preview tests](../tests/OpenNetPdf.Tests.Core/DocumentPreviewTests.cs) also exercise ownership and cancellation. |
| Selected page access via `OpenLazy` and `OpenLazyAsync` | Resolve geometry and content-order text for documented unencrypted inputs with a readable, seekable, caller-owned source at position zero and `LeaveOpen = true`. Exclude tagged structure and AcroForms from this profile. Match I/O mode to the open call and use the default null password for validation. Keep the source open and stable until the lazy reader is disposed or, after validation succeeds, until the validated document is disposed. | [C11](../tests/integration/PreviewCompatibility/README.md#stable-contract-cases) covers selected geometry and text, cancellation, caller ownership, and strict validation on the MuPDF fixture. [Preview tests](../tests/OpenNetPdf.Tests.Core/DocumentPreviewTests.cs) cover malformed unvisited pages and additional refusal boundaries. |
| Extraction and literal search via `GetPageText`, `GetPageTextAsync`, and `PdfPageText.FindText` | Extract in content order with the admitted static TrueType resources and Unicode mappings exercised by the package fixtures. Default to `AllContent` and match literals ordinally and case-sensitively. | C01/C02 and the package guide check exercise fixture text and a literal match. [Extraction tests](../tests/OpenNetPdf.Tests.Core/TextExtractionTests.cs) and [lifecycle tests](../tests/OpenNetPdf.Tests.Core/TextExtractionLifecycleTests.cs) exercise more mappings and bounds. Broader font, CMap and Form combinations remain in the [preview extraction profiles](guides/r1-guide.md#text-extraction-and-search-matrix). |
| Create and draw via `PdfDocumentBuilder.Create`, `AddPage`, `DrawText`, and the supported path and stroke members | Use page coordinates in points. Draw printable ASCII with a registered static TrueType font. Full embedding is the default. Paths use supported explicit coordinates, width, cap, join and dash controls. | [Text authoring](../tests/OpenNetPdf.Tests.Core/TrueTypeTextWriterTests.cs), [stroke styles](../tests/OpenNetPdf.Tests.Core/LineStyleAuthoringTests.cs), and [image workflows](../tests/OpenNetPdf.Tests.Web/R1FontImageDemoTests.cs) give source-level evidence. C08/C12 cover authored text in Layout output. JPEG and PNG authoring retain their preview scopes pending independent output checks for the proposed image profiles. |
| Assemble via `ImportPages` and `ImportPagesAsync` | Append the requested page occurrences in order, including duplicates, for the tested resource closure of page geometry and static TrueType text. The tested copied-byte quota refusal appends no pages. | C06 checks a two-producer merge with a one-byte copy budget forced between successful imports. An independent reader verifies all five pages, including those that preceded the refusal. The package case exercises one early quota boundary. [Page workflow tests](../tests/OpenNetPdf.Tests.Web/R1PageWorkflowDemoTests.cs) exercise edits and stamps. Page edits, stamps and additional import resource profiles retain their existing preview scope. |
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

## Reviewed candidate evidence

[CI run 52747937672](https://github.com/leonibr/OpenNetPDF/actions/runs/52747937672)
passed on Windows and Linux for candidate
`35015690c3c393a9bd84cdd1f8c86786a2536137`. Each platform reported
2,397 Core and 2,322 Web tests passed, 204 reviewed skips, and zero failures.
The archive job passed all 23 recompiled consumer cases and all 23 original
alpha.1 binary cases, with unchanged verdicts against the published
baseline. This includes the revised C06 import refusal and the C10 checks
of previously saved output. Local replay of the hosted Linux package pair
also passed both sets of 23 cases.

| Verified package | SHA-256 |
| --- | --- |
| `OpenNetPdf.0.1.0-alpha.3.nupkg` | `37aec8b6810bf9bc7de5cb2a3afaa6b0f7a5be80d4caf351f9d6ef6ebd63efce` |
| `OpenNetPdf.Layout.0.1.0-alpha.3.nupkg` | `db0733eb858e4e931dbe2cbf950cfc1f8d3b94cb9e6f408ab173c19e50ab01d4` |

The milestone worktree retains the downloaded archives, manifests, TRX
results, and compatibility results under `artifacts/milestone-4/final/ci/`.
The separate SQLite route recheck in
`artifacts/milestone-4/final/sqlite-http/` used the sample's pinned
alpha.3 package from `31a0ff3`. Both routes matched the independently
verified PDF, and the disconnect check confirmed staged file cleanup.
