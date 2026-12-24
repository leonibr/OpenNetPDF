# NPdf R1 consumer guide

This guide defines the supported preview profiles and their limits. Performance verification deferred. Compatibility is limited to the profiles below.

## Start with a bounded document

Install NPdf from the [local feed](../../../README.md). NPdf.Layout is optional. Public namespaces are `NPdf` and `NPdf.Layout`.

This example creates one Letter page, saves into a nonexpanding caller-owned
buffer, reopens it and returns detached page information and completed bytes:

```csharp
using NPdf;

static (byte[] Pdf, PdfPageInfo Page) CreateAndInspect(CancellationToken cancellationToken)
{
    using var output = new MemoryStream(new byte[4096], writable: true);
    output.SetLength(0);
    using (var builder = PdfDocumentBuilder.Create())
    {
        builder.AddPage(new PdfPageSize(612, 792));
        builder.Save(output, new PdfSaveOptions
        {
            LeaveOpen = true,
            MaxOutputBytes = 4096,
            Deadline = TimeSpan.FromSeconds(5)
        }, cancellationToken);
    }
    output.Position = 0;
    PdfPageInfo page;
    using (var document = PdfDocument.Open(output, new PdfOpenOptions
    {
        LeaveOpen = true,
        MaxInputBytes = 4096,
        MaxPages = 1,
        Deadline = TimeSpan.FromSeconds(5)
    }, cancellationToken))
        page = document.GetPageInfo(0, cancellationToken);

    cancellationToken.ThrowIfCancellationRequested();
    return (output.ToArray(), page); // Publish only this completed result.
}
```

Cancellation propagates as `OperationCanceledException`; an expected unsupported
profile or exhausted PDF quota raises `PdfException` with its code, operation,
feature and applicable limit name. Invalid arguments and disposed/overlapping
owner usage retain their normal usage exceptions. I/O errors propagate. Handle
the particular failure your application expects; do not convert every exception
to an apparently successful document. Save is nontransactional: a failed Save
can leave partial bytes in its destination. Discard those bytes. The example's
buffer remains private until both Save and inspection succeed.

The shared `/features/PDF-003?handler=Download` and `?handler=Limit` routes show
the existing bounded writer and output refusal. `/features/PDF-001` shows source
inspection, malformed input and the input quota. These fixed recipes accept no
arbitrary uploaded PDF. Demonstrating a refusal is not evidence that arbitrary
uploads are safe.

## Capability and limitation matrix

| R1 row | Selected public behavior / obligation | Shared Web journey and details | Principal boundary |
| --- | --- | --- | --- |
| 1 | `PdfDocument.Open`/`OpenAsync`, page count/info, inherited page boxes/resources, disposal and limits | `/features/PDF-001`; [Core contracts](../../../src/PdfLibrary.Core/README.md) | Selected PDF 1.4 through 1.7 profiles. Keep the input stable until disposal. |
| 2 | `PdfDocumentBuilder.Create`, blank/multipage classic-xref Save/SaveAsync to a separate stream | `/features/PDF-003`; [Core contracts](../../../src/PdfLibrary.Core/README.md) | Full output, not an in-place source rewrite; output publication belongs to the caller. |
| 3 | Raw/Flate, bounded ordered ASCIIHex/ASCII85/Flate chains and selected TIFF/PNG predictors | `/features/PDF-002`, `/features/PDF-006/stream-features`; [filters](additional-filters.md) | Unsupported chains/predictor parameters refuse; R1 uses managed RFC 1950/1951 without a library-imposed host/patch gate. |
| 4 | Xref streams, object streams and latest-revision inspection | `/features/PDF-006/stream-features`, `/features/PDF-004/revisions`; [Core reader](../../../src/PdfLibrary.Core/README.md) | Selected strict classic/stream/hybrid revision structures; incremental saving is a later-train surface. |
| 5 | Fixed-position paths, fills/strokes, transforms, clipping and saved graphics state | `/features/PDF-010`; [Core writer](../../../src/PdfLibrary.Core/README.md) | Explicit page coordinates; no inferred layout or arbitrary rendered-output guarantee. |
| 6 | Static TrueType embedding with ToUnicode, explicit per-font Full/Subset | `/features/PDF-012`; [font subsetting](font-subsetting.md) | Full by default; scoped printable-ASCII authoring, bounded composite closure and embedding rights. No silent Full fallback on a refused Subset. |
| 7 | `GetPageText`/`GetPageTextAsync`, detached glyph metrics and literal search | `/features/PDF-030`; [async extraction](async-text-extraction.md) and matrix below | Declared text/encoding matrix only; no OCR, inferred reading order, Unicode normalization or visible-ink guarantee. |
| 8 | Baseline Gray/RGB JPEG and selected PNG insertion with alpha masks | `/features/PDF-010#jpeg-registration`, `/features/PDF-014/png`; [JPEG](jpeg-images.md), [PNG](png-images.md) | PNG: selected 8-bit noninterlaced Gray/RGB/indexed/Gray-alpha/RGBA and tRNS. Adam7, ICC/APNG and other depths refuse. JPEG admission is not entropy sanitization. |
| 9 | `ImportPages`/`ImportPagesAsync`, ordered merge and separate-document split | `/features/PDF-020`; [page import](page-import.md) | Atomic supported closure import; not arbitrary document-relationship preservation. |
| 10 | Reorder, remove, rotate, crop and resize pages | `/features/PDF-020/edits`; [page editing](page-editing.md) | Reorder is an exact permutation; crop retains hidden content; resize does not resample image pixels. |
| 11 | Text stamps, overlays and underlays | `/features/PDF-021`; [text stamps](text-stamps.md) | Opaque text layers, underlays then original content then overlays; occluded text can remain extractable. |
| 12 | Read/write Document Info metadata | `/features/PDF-022`; [Core contracts](../../../src/PdfLibrary.Core/README.md) | Six trailer Info text fields with UTF-16BE and a byte-order mark. The page reader tolerates a producer-only inline catalog `/Info` marker. |
| 13 | Measured paragraph and table pagination, fixed invoice report | `/features/PDF-011`, `/features/PDF-011/invoices`; [paragraphs](paragraph-layout.md), [tables](table-reports.md) | Optional Layout; finite planning/overflow limits and selected font repertoire. Invoice amounts are illustrative, not billing logic. |
| 14 | Delivered sync/async stream workflows and caller-selected spooling | `/features/PDF-081/workflows`; [stream workflows](stream-workflows.md), [explicit scratch](async-explicit-scratch.md) | Real awaited I/O for delivered paths; no claim of every API variant's async parity or default scratch provider. |
| 15 | Composed invoice â†’ import/merge/split â†’ stamp â†’ save/reopen | `/features/PDF-003/product-workflow`; [composed workflow](product-workflow.md) | Fixed selected pages/resources and bounded recipes; observations are not independent rendering/interoperability evidence. |
| 16 | Documented hostile-input defaults and failure behavior | [Defaults below](#hostile-input-defaults); existing input/output/import limit controls | Declared limits are unmeasured; no process-memory, security-certification or arbitrary-upload guarantee. |
| 17 | This quickstart, matrix and usage/limitations map | `/release/distribution?handler=Guide` | Documentation delivery alone does not establish row acceptance. |
| 18 | Dependency and licence inventory; zero Core package references | `/release/distribution`; [distribution inventory](distribution.md) | Bundled material retains third-party terms; local package checks cover complete notices, dependency graph and sample-font exclusion. |

### Test baseline limitation

The automated suites exclude known measurement and tagged structure cases. Skips do not count as passes. See [contributing](../../../CONTRIBUTING.md).

### Text extraction and search matrix

R1's declared baseline is simple TrueType with one-byte character codes and Type0
`Identity-H`/`CIDFontType2` with two-byte codes. Simple fonts need `FirstChar`,
`LastChar`, matching `Widths`, descriptor metrics and indirect `ToUnicode`.
Declarative CMap type 2 admits absent/zero `WMode`, `codespacerange`, `bfchar` and
`bfrange`, with 1â€“100 entries per block and the aggregate quotas below. There is no
`usecmap`, vertical writing, arbitrary PostScript CMap execution or guessed
named-encoding fallback. Extraction uses supplied Unicode mappings; the printable
ASCII authoring scope does not mean every extracted Unicode mapping is ASCII.

Declared text operators are `BT ET Tf Tm Tr Tc Tw Tz Ts TL Td TD T* Tj TJ ' "`.
`q Q cm` and the admitted path/paint/resource operations preserve graphics and
text placement context; selected FormType1 invocations are bounded by count/depth
and resource scope. This does not admit every operator in later-train source.
See the [extraction guide](async-text-extraction.md) and the same page's fixed
operators, transforms, Forms, spacing and Unicode recipes for exact limitations.

Search is ordinal, case-sensitive UTF-16 and includes overlapping literal matches.
It can cross source-stream boundaries in detached text; it does not infer line
breaks/separators, normalize text or run OCR. Metric quadrilaterals use declared
PDF metrics; they are not tight glyph-ink bounds, reading order or a visibility
filter. Clipped, occluded and underlaid text may still be extractable.

## Hostile-input defaults

These are existing public option defaults, inspected in source. They are
**unmeasured** for CPU, allocations, peak memory and hostile-input effectiveness.
Counts use the named object's or operation's scope; bytes are decimal integers,
not an aggregate heap estimate. UTF-16 code units differ from Unicode scalars.
Defaults can be too permissive for a host's concurrency budget: callers should
choose tighter limits for their workflows, as the shared sample does. No value
here is a measured safe upload size or a host-wide containment boundary.

### Reader owner: `PdfOpenOptions`

Authoritative declarations: [PdfOpenOptions.cs](../../../src/PdfLibrary.Core/PdfOpenOptions.cs).
Only R1-relevant fields are listed; later-train options in the type do not expand
the supported input matrix.

| Property | Default | Unit / scope |
| --- | --- | --- |
| `MaxInputBytes` | 268,435,456 | Source bytes |
| `MaxIndirectObjects` / `MaxPages` | 250,000 / 10,000 | Reader objects / pages |
| `MaxDirectNesting` / `MaxReferenceTraversalDepth` | 64 / 128 | Direct container / reference traversal depth |
| `MaxTokenBytes` / `MaxCollectionEntries` | 1,048,576 / 100,000 | Token bytes / collection entries |
| `MaxContentOperatorsPerPage` / `MaxGraphicsStateDepth` | 100,000 / 64 | Operators per page / graphics stack depth |
| `MaxContentBytesPerStream` / `MaxLifetimeContentBytes` | 67,108,864 / 536,870,912 | Decoded content bytes per stream / reader lifetime |
| `MaxFilterChainLength` / `MaxPredictorRowBytes` | 4 / 1,048,576 | Filters per chain / predictor row bytes |
| `MaxDocumentInfoBytes` | 65,536 | Info byte budget |
| `MaxImageEncodedBytes` / `MaxImageDecodedBytes` | 16,777,216 / 67,108,864 | Image encoded / decoded bytes |
| `MaxImageDimension` / `MaxImagePixels` / `MaxImageMarkers` | 16,384 / 16,777,216 / 1,024 | Dimension / pixel / JPEG marker bounds |
| `MaxImageResources` / `MaxImageMaskResources` | 64 / 64 | Image / mask resources |
| `MaxAccountedStorageBytes` | 134,217,728 | Logically accounted owner storage bytes |
| `MaxWorkPerOperation` / `MaxLifetimeWork` | 10,000,000 / 100,000,000 | Work units per operation / owner lifetime |
| `Deadline` | 30 seconds | Operation deadline |
| `LeaveOpen` | `true` | Caller retains original stream ownership |
| `ScratchFactory` / `AsyncScratchFactory` | `null` / `null` | Explicit sync / async opt-in required |
| `MaxScratchBytes` | 536,870,912 | Scratch capacity ceiling, not implicit allocation |

### Builder owner and Save

Authoritative declarations: [PdfBuildOptions and PdfSaveOptions](../../../src/PdfLibrary.Core/PdfOptions.cs).

| `PdfBuildOptions` property | Default | Unit / scope |
| --- | --- | --- |
| `MaxPages` / `MaxIndirectObjects` | 10,000 / 250,000 | Builder pages / objects |
| `MaxFonts` / `MaxImages` / `MaxStampsPerPage` | 16 / 64 / 1,024 | Fonts / images / stamps per page |
| `MaxTextCodeUnitsPerRun` / `MaxLifetimeTextCodeUnits` | 4,096 / 1,048,576 | UTF-16 units per run / builder lifetime |
| `MaxContentCommandsPerPage` / `MaxGraphicsStateDepth` | 100,000 / 64 | Commands per page / graphics stack depth |
| `MaxContentBytesPerStream` / `MaxLifetimeContentBytes` | 67,108,864 / 536,870,912 | Content bytes per stream / lifetime |
| `MaxLifetimeImageDecodedBytes` | 536,870,912 | Lifetime decoded-image byte budget |
| `MaxDocumentInfoBytes` | 65,536 | Info byte budget |
| `MaxAccountedStorageBytes` | 134,217,728 | Logically accounted builder storage bytes |
| `MaxWorkPerOperation` / `MaxLifetimeWork` | 10,000,000 / 100,000,000 | Work units per operation / lifetime |
| `Deadline` | 30 seconds | Operation deadline |

`PdfSaveOptions.MaxOutputBytes` defaults to **536,870,912 bytes**,
`LeaveOpen` to `true` and `Deadline` to 30 seconds. `ContentCompression` and
`ImageCompression` default to `None`; explicit `Flate` selects applicable authored
streams, not recompression of every copied stream. Optional later-train
linearization/encryption/optimization settings remain null for ordinary output.
Save does not promise rollback of caller-owned external output.

### Font and image registration

Authoritative declarations: [PdfFontOptions](../../../src/PdfLibrary.Core/PdfFont.cs)
and [PdfPngOptions/PdfJpegOptions](../../../src/PdfLibrary.Core/PdfImage.cs).

| Owner / property | Default | Unit / scope |
| --- | --- | --- |
| Font `LeaveOpen` / `EmbeddingMode` | `true` / `Full` | Input ownership / per-font mode |
| Font `MaxInputBytes` / `MaxTables` / `MaxGlyphs` | 4,194,304 / 256 / 65,535 | Program bytes / table count / glyph count |
| Font `MaxSubsetBytes` / `MaxSubsetDepth` / `MaxSubsetEdges` | 4,194,304 / 64 / 1,000,000 | Candidate bytes / composite depth / graph edges |
| PNG/JPEG `LeaveOpen` / `MaxInputBytes` | `true` / 16,777,216 | Input ownership / bytes per registration |
| PNG/JPEG `MaxDimension` / `MaxPixels` | 16,384 / 16,777,216 | Dimension / pixel bound |
| PNG `MaxChunks` / `MaxDecodedBytes` / `MaxInflatedBytes` | 4,096 / 67,108,864 / 83,886,080 | Chunk count / decoded / inflated bytes |
| JPEG `MaxMarkers` | 1,024 | Marker bound |

Successful registration copies admitted program/image state into its builder;
later Save does not borrow the original registration stream. Rights, malformed
data and unsupported profiles can refuse before a numeric quota is reached.

### Extraction, detached search, import and stamps

Authoritative declarations: [text options](../../../src/PdfLibrary.Core/PdfPageText.cs),
[import options](../../../src/PdfLibrary.Core/PdfImportOptions.cs),
[stamp options](../../../src/PdfLibrary.Core/PdfTextStampOptions.cs).

| Owner / property | Default | Unit / scope |
| --- | --- | --- |
| Extraction `MaxTextCodeUnits` / `MaxGlyphs` | 1,048,576 / 100,000 | Result UTF-16 units / glyph records |
| Extraction `MaxCMapEntries` / `MaxCMapCodeUnits` | 65,536 / 1,048,576 | CMap entries / mapped UTF-16 units |
| Extraction `MaxFormInvocations` / `MaxFormDepth` | 10,000 / 64 | Invocations / nesting depth |
| Extraction `Deadline` / `OptionalContentMode` | 30 seconds / `AllContent` | Operation deadline / no visible-only default |
| Search `MaxQueryCodeUnits` / `MaxMatches` | 65,536 / 10,000 | Query UTF-16 units / result count |
| Search `MaxWork` / `MaxAccountedStorageBytes` / `Deadline` | 10,000,000 / 16,777,216 / 30 seconds | Work units / bytes / deadline |
| Import `MaxPagesPerImport` / `MaxCopiedBytes` | 256 / 67,108,864 | Selected pages / copied payload bytes |
| Import `MaxClosureObjects` / `MaxReferenceDepth` / `Deadline` | 100,000 / 128 / 30 seconds | Closure objects / traversal depth / deadline |

Import has additional **fixed, nonraiseable aggregate ceilings** across source and
destination. The single authoritative table and precedence rules are in
[import budgets](import-budgets.md). Tighter owner limits still apply. Already
retained source/destination storage and the full live scratch grant participate;
logical storage, decoded-stage bytes and scratch capacity are separate categories.
Owner options do not raise these shared ceilings.

Successful import owns independent copied state; the source can be disposed before
destination Save. A failed import installs none of that call's candidate, while
already consumed work is not refunded. Detached page/text/search results survive
reader disposal; owner-bound handles do not. Removing pages invalidates removed
page handles. Crop, rotation and resize retain their documented structural meaning.

Stamps default to overlay, baseline `(0,0)`, 12-point size, zero rotation and RGB
black. Stamps consume builder text/content/storage/work limits and
`MaxStampsPerPage`; there is no separate unbounded stamp owner. They isolate
graphics state and retain successful call order within underlays/overlays.

### Optional Layout planning

Authoritative declarations: [paragraph options](../../../src/PdfLibrary.Layout/PdfParagraph.cs)
and [table options](../../../src/PdfLibrary.Layout/PdfTableReport.cs).

| Option type / property | Default | Unit / scope |
| --- | --- | --- |
| Both `PageSize`; `MarginLeft/Right/Top/Bottom` | 612 Ã— 792; 36 each | Page points / margins in points |
| Both `MaxInputCodeUnits` / `MaxLines` / `MaxPages` | 1,048,576 / 100,000 / 1,000 | Input UTF-16 units / lines / planned pages |
| Both `MaxLayoutAttempts` / `MaxWork` | 200,000 / 10,000,000 | Planning attempts / work units |
| Both `MaxAccountedStorageBytes` / `Deadline` | 67,108,864 / 30 seconds | Plan storage bytes / operation deadline |
| Paragraph `MaxParagraphs` | 10,000 | Paragraphs |
| Table `MaxRows` / `MaxColumns` / `MaxCells` | 10,000 / 32 / 200,000 | Rows / columns / cells |
| Paragraph style `FontSize` / `LineHeight` | 12 / 16 | Points; font must be supplied |
| Table `PaddingLeft/Right/Top/Bottom` | 4 each | Points |
| Table `DrawBorders` / `BorderWidth` / `PageNumberBandHeight` | `true` / 0.5 / 20 | Enabled / points / points |

Layout planning and Core emission have separate limits and ownership. A plan
fitting its own quota does not waive the builder's limits. Unsupported text,
overflow and planning exhaustion retain the documented Layout diagnostics.

### Streams, failure and host boundaries

Seekable input must start at position zero and remain stable while its reader
uses it. By default stream-taking options keep the caller's stream open. Explicit
`LeaveOpen=false` transfers the corresponding disposal responsibility described by
that API. Nonseekable Open requires the appropriate explicit sync or async scratch
factory. There is no implicit filesystem location, production memory provider,
network fetch or process policy. The requested scratch grant is bounded by
`min(MaxInputBytes, MaxScratchBytes)`; the document always owns its granted lease.
See [explicit scratch](async-explicit-scratch.md) for original-source versus lease
ownership and cleanup on each failure path.

Pass caller cancellation through every relevant operation. Deadlines and work
checks are cooperative boundaries, not OS isolation. Async argument/usage checks
are synchronous; operational I/O, parse, quota, cancellation and deadline failures
fault the returned operation. Await cleanup and disposal. See
[async extraction](async-text-extraction.md) and [stream workflows](stream-workflows.md)
for the delivered parity matrix; async does not mean a synchronous implementation
wrapped in a Task or universal concurrency on the same owner.

Quota refusals use `ResourceLimitExceeded` with the applicable limit name;
unsupported inputs retain explicit feature refusal. No partial extraction result
or success-shaped fallback is promised. Host applications own request concurrency,
external effects, storage policy and when completed bytes become visible. Logical
owner accounting does not bound framework/runtime/native overhead, delayed garbage
collection or multiple concurrent requests. It is not secure erasure.

Sample recipes deliberately override these defaults with tighter fixed inputs,
outputs and owner caps. The composed workflow's limits and overlap allowances live
in [its guide](product-workflow.md); they are sample policy, not library defaults
or allocation measurements.

The selected R1 Flate/PNG codec is managed RFC 1950/1951 and has no library-imposed
operating-system, architecture, RID or exact-runtime-patch gate on .NET 10. Both
packages target `net10.0`; the initial series is `0.1.0-*`, starting with
`0.1.0-alpha.1`. See [codec portability](codec-hosts.md) for format, resource and
legacy later-train boundaries. Compressed bytes/lengths can differ from the earlier
platform codec; None output and existing syntax/limits remain independent.
See [PNG limits](png-images.md) and [stream workflow restrictions](stream-workflows.md).
Other platforms, trimming, NativeAOT and measured performance remain unqualified.
