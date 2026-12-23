# NPDF 0.1.0-alpha.1

This unpublished .NET 10 preview includes Core and optional Layout. See [installation](../../../README.md) and the [consumer guide](r1-guide.md).

## Packages and usage

- `NPdf`: the bounded reader/writer and selected document operations.
- `NPdf.Layout`: optional paragraph/table pagination, depending only on NPdf.

Both packages target portable `net10.0`. Public namespaces remain `PdfLibrary`
and `PdfLibrary.Layout`; package identity does not rename the APIs. Core has no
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
supported inputs, resource limits, ownership and diagnosed refusals.

The portability increment replaces the R1 platform-codec dependency with bounded
managed RFC 1950/1951 decoding and deterministic encoding. 
No new PDF grammar or filter variant is added.

## Known limits

This prerelease does not accept every API shipped in Core. Later-train rendering,
signing, sanitization, tagged-structure and other APIs retain their separate
implementation/verification status. Measurement and tagged structure tests include known skips.

Paused ListNumbering/text-flow Layout authoring has known serialization and
same-builder storage-accounting defects. Discard any builder used through those
affected set/clear APIs before starting a supported R1 workflow. Nested tagged-Form
editing also has a known refusal. See the [attribute limitations](structure-attributes.md)
and [tagged-Form limitations](tagged-form-content-edits.md). These APIs remain
callable; the exclusions are not runtime isolation or a correctness claim.

There is no measured CPU, allocation, peak-memory or low-memory claim. Fuzz/corpus,
independent rendering/oracles, browser execution, trimming and NativeAOT retain
their stated residual/deferred status. A portable assembly is not evidence that
every operating system/architecture has been exercised.
