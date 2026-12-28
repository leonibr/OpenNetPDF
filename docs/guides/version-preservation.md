# Versions, compatibility sections and Unicode Info

**Implemented — verification deferred.** I26-01/02/03 share
`/features/PDF-006/versions` in the existing web sample. These are public consumer
recipes, not conformance, preservation, interoperability or performance evidence.
The separate I26-04 PDF2 output envelope remains required future work; no target
flag or PDF2 writer is simulated here.

## Version declarations and actual supported content

`PdfDocument.InspectVersion` / `InspectVersionAsync` return detached
`PdfVersionInfo`: typed `HeaderVersion`, optional `CatalogVersion` and
`EffectiveVersion`, `CatalogInspected`, nullable `HasExtensions`, and
`EditionProfileImplemented`. `GetVersionInfo` returns those facts from an opened
reader. Versions compare lexicographically by integer major/minor. An uninspected
Catalog leaves effective edition unknown; a declaration is not semantic admission.

The fixed PDF1.4, 1.5, 1.6 and 1.7 sources contain real licensed ABeeZee text
(`H A!`) and a supported filled polygon. Additional sources contain PDF1.5 xref
streams and compressed page objects, a PDF1.4 RGB image with a separate gray soft
mask, and a TIFF predictor using 16-bit samples that reconstruct actual content.
There are incompatible PDF1.4 xref/predictor and PDF1.3 soft-mask recipes.
Catalog upgrade 1.4→1.7 and lower Catalog 1.4 under header1.7 demonstrate maximum
declaration semantics. Unknown9.9, below-envelope1.3 and malformed syntax remain
separate cases.

The preserve handler opens/extracts/imports through public APIs, closes the source
reader and optional scratch lease, saves the retained page into a fresh builder
PDF, then reopens it. Default writer output stays PDF1.7; an older supported
source can be upgraded. A separate typed `PdfRevisionWriter` rotation retains
the complete original prefix and reports freshly inspected latest declarations.
Known-only compatibility sections use the same preservation recipe.

```csharp
var facts = await PdfDocument.InspectVersionAsync(source, finiteOptions, token);
// Reset a caller-owned seekable source to zero before the next independent call.
source.Position = 0;
await using var reader = await PdfDocument.OpenAsync(source, finiteOptions, token);
var current = reader.GetVersionInfo(token);
var text = await reader.GetPageTextAsync(0, extractionLimits, token);
```

Source preparation copies exact licensed font objects from the existing embedded
I12 fixture; its existing notices/licenses remain applicable. Other object bodies
and reference graphs are original fixed synthetic recipes. Physical offsets are
measured during fixture authoring. The sample’s compression/packing/preparation
is not an independent decoder oracle or proof of async library behavior.

## Compatibility sections

`compat-known`, `compat-nested`, `compat-split` and `compat-form` exercise admitted
operators inside BX/EX, nested balance, an ordered page-content array and an
independent Form boundary. All contain real supported font text.

`compat-unknown` passes bounded literal/array/name/numeric arguments to an invented
operator inside a section, then draws real text. Its partial interpretation has
one ignored operator. `compat-truncated` has three ignored operators with a
one-location diagnostic limit: the count remains three and locations are marked
truncated. Reports contain `IgnoredOperatorCount`, `MaximumDepth`, read-only
nullable physical `SourceOffsets`, and `LocationsTruncated`. Null report means no
sections, not complete semantic interpretation of arbitrary PDF constructs.

Unknown semantics never become editable by retaining the prefix. The refusal
handler attempts ordinary import or a typed revision and accepts only the exact
expected public error. Revision destination remains empty. Known-only sections
are preserved through import/rewrite/revision. The sample also exposes structural
signature policy refusal (no signature authentication) and repaired-source import
refusal (the existing named I24 repair, no new recovery case).

Depth and pending-operand quota controls intentionally exceed their configured
limits. Other fixtures refuse unknown operators outside a section, unmatched EX,
unclosed BX, a child Form closing its parent, invalid known arguments, known
unsupported rectangle operators and inline images. Ignoring an invented operator
does not authorize ignoring malformed lexical or known semantic behavior.

## Narrow PDF2.0 Info inspection

`InspectDocumentInfo` / `InspectDocumentInfoAsync` return detached
`PdfDocumentInfoInspection.Version`, `DocumentInfo` and `HasMetadataStream`.
They inspect six text fields and the two optional PDF dates without interpreting page content.
Ordinary PDF2 Open/import/rewrite/revision remain outside this selected surface.

The `info-bare` preset demonstrates ordinary PDFDocEncoding text. The UTF-8 source independently specifies Title `Hello 😀`, Author `AM`, empty
Subject, Keywords `漢`, Creator `Sample`, and Producer `Library`. It uses both
literal octal bytes and hexadecimal framing, each with UTF-8 BOM. A separate
`info-utf8-literal` recipe places both the supplementary title and BOM-only empty
subject in literal framing, while the first recipe uses hex framing. The title has
eight UTF-16 code units. A UTF-16BE fixture uses the surrogate pair D83D DE00 for
the same supplementary scalar. A separate Metadata stream is reported present
without reading XML/XMP or deciding precedence. Returned facts are consumed only
after the static operation, source and scratch ownership have ended.

Exact refusal recipes cover overlong, surrogate, truncated and >U+10FFFF UTF-8;
language escape controls in UTF-8 and UTF-16BE; undefined PDFDocEncoding bytes and UTF-16LE;
UTF-8 under PDF1.7; unsupported Info fields; and unknown developer extensions.
No replacement characters, implicit promotion, stripping or general PDF2 writer.

## Bounds and deferred evidence

All handlers accept fixed preset names and sync/async/scratch only, propagate
RequestAborted and set no-store/nosniff. Exact expected library failures return
sanitized422 JSON; unrelated exceptions and cancellation are not swallowed.
No arbitrary PDF upload, edition expression, font, codec, network or filesystem
default is introduced. Async byte adapters reject sync fallback; synchronous
position/length/seek metadata remains supported. The explicit existing scratch
factory supplies a bounded64KiB memory lease only for these small fixed sources.

Sources cap at64KiB, outputs at1MiB, pages at8, tokens at8192 bytes, Info at4096
bytes, compatibility depth8/operands32/locations8 (smaller intentional controls),
and library accounted storage32MiB per owner. Operations cap at20seconds and
recipes120seconds. The sample’s8MiB logical buffer allowance is not measured peak
memory or a general process guarantee. Larger rewritten/revised outputs reopen
through seekable async adapters rather than the smaller source-spool grant.

Builds, tests, output/browser/render checks, quota/cancellation probes, async-I/O
instrumentation and CPU/allocation/peak-memory measurements have not run. Core
matching/integration remains pending. Independent edition/minimum-feature,
compatibility balance/preservation/report, Unicode, ownership, offset and HTTP
evidence is still needed when verification is authorized.
