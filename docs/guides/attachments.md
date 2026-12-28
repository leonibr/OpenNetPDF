# Attachments and portable collections

Seat: Implementer. I36-01..05 have selected R2 public-boundary coverage; actual
build/test results and acceptance state are in the status ledger.
Independent interoperability, visual and performance evidence remains deferred.
Later I65 notes below are outside this selected R2 profile.
The approved I36 contract
defines ordinary bounded PDF 1.7 attachments and collections. Inventory, explicit
extraction, authored Add/Remove, selected collection structures and explicit native
attachment import are delivered.
Associated-file, legacy and extended-CI variants retain their named holds/follow-ups.

The existing shared web sample exposes `/attachments` and `/attachments/inspect`.
The fixed inventory recipe offers sync/awaited async JSON and the original PDF
download. It calls `GetAttachments`/`GetAttachmentsAsync` twice, then consumes the
detached snapshots after closing both the document and backing stream. It does
not extract embedded bytes or inspect their recursive contents.

The original PDF demonstrates five raw tree entries projecting to four names:
two encodings of `alias-a` coalesce only because they reference the same actual
Filespec; `alias-b` is a different name sharing that Filespec. It also includes
Unicode and path-looking F/UF names, a Windows reserved basename, an
empty embedded file and an inert ZIP. Reported attachment snapshots are actual
observations when invoked. The separate `declaredFixture` values are independent
authoring literals; there is no in-consumer comparison or verification claim.

`Name` identifies the tree entry. `DisplayName`, `UnicodeFileName`,
`OriginalFileNameBytes` and `SuggestedFileName` have different meanings: original
names remain inert metadata; a suggestion is a bounded convenience without a
uniqueness or extraction guarantee. JSON byte arrays use base64. No document name
is used as a filesystem path or HTTP header. Download uses the constant filename
`attachments-inspect.pdf` and returns the fixed PDF, not an embedded file.

`DeclaredDecodedBytes` reflects optional Params.Size. Inventory does not prove
that payloads match declared size/checksum or fit decoded aggregate limits;
explicit extraction/import will enforce those data boundaries. ZIP payload bytes
are one file, not authority to unpack archive members. MIME/date/description data
is preserved without launching handlers, inferring a current date or resolving URIs.

Five fixed negative consumers cover a cyclic tree, unsorted keys, an external URL
Filespec, distinct F/UF payload alternatives and equal decoded keys referring to
different Filespec identities even with identical metadata/payloads. Only the expected malformed or
unsupported PDF-023 diagnostic with its real Open/GetAttachments operation returns
422. Unexpected success, unrelated errors and cancellation propagate. External-only
and alternative-payload inputs do not authorize network or platform-file access.

The sample limits input to 64KiB, two pages,64 indirect objects,16 entries,64KiB
per encoded payload,256KiB aggregate encoded/decoded bytes,128KiB per decoded
payload,1MiB lifetime decoded bytes, ratio32,8192 text bytes,tree depth8,4 portfolio
fields,16 values,8MiB accounted storage,10M operation/50M lifetime work and30-second
operations inside a120-second request. The fixed original-PDF copy has its own
64KiB application bound. No uploads or arbitrary selectors are accepted.

The separate `/attachments/assembly` demo integrates explicit native attachment
import; inventory alone does not imply assembly or payload integrity.
The same shared sample remains the home for those feature sections, with console
examples later.

The integrated `/attachments/extract` consumer calls
`CopyAttachmentTo`/`CopyAttachmentToAsync` with
the fixed `file` key and an explicit nonseekable 128KiB destination, then closes
the source and document before reporting actual BytesWritten and output bytes.
Fixed original text, binary, empty, ZIP and Flate inputs accompany it. Downloads
use `application/octet-stream` and `attachment-payload.bin`, independently of
source names or MIME declarations; archives remain a single byte payload.

Size/checksum controls match only MalformedInput/PDF-023 at the copy boundary;
the ratio control uses cap2 and matches only ResourceLimitExceeded/PDF-080 with
MaxAttachmentCompressionRatio. The lifetime control copies the same original
42-byte text twice through one document, using separate caller streams and a
63-byte lifetime cap; only MaxLifetimeAttachmentDecodedBytes on the second copy
is its selected refusal. A separate pre-canceled copy demonstrates the
intended cancellation boundary. Unrelated errors and unexpected success propagate.
Failed output is discarded. Source/destination operations and declared metadata
are not a malware or trust assessment. Selected HTTP tests exercise these fixed
consumers and their expected refusals.

```csharp
using var document = PdfDocument.Open(pdfSource, boundedOpenOptions);
// The caller supplies a writable destination and keeps ownership of it.
PdfAttachmentCopyResult result = document.CopyAttachmentTo("file", destination);
// Async alternative: await document.CopyAttachmentToAsync("file", destination, token);
// Discard destination contents if either copy fails or is canceled.
```

Copy decodes and seals the entire selected stream before returning success, and
checks optional declared Size and MD5 against the actual file bytes. A 1024-byte
output slab avoids a Core buffer for the whole decoded file. Ordinary native Flate
retains its existing host-profile restrictions. Ratio/intermediate, generic,
per-file, unique-payload aggregate and cumulative lifetime limits apply. Repeating
a copy or selecting an alias consumes lifetime bytes again; unique payload
high-water usage is retained without counting that payload twice. Failed decode,
integrity, destination and canceled attempts retain their consumed usage, including
successful pending native reads and completed bytes of interrupted predictor rows.
These are implemented contracts whose runtime behavior remains unverified.

The integrated `/attachments/create` consumer uses original caller-created text
starting after a skipped
prefix in a nonseekable stream. Add requests LeaveOpen=false, then the caller
buffer is cleared before builder extraction or Save. Separate keys intentionally
share `relatório.txt`; an empty file is retained. Removal and explicit re-add are
separate operations, rather than inferred overwrite. Inventory snapshots before,
between and after edits accompany builder copy, repeated Save and reopen/copy.
The source, document and builder close before the report is consumed.

Tree keys retain their separate inert identity grammar: `logical/path` names the
empty payload without creating a directory. C0/DEL/C1 controls are excluded from
authored keys, with no stripping, normalization or filename restrictions inferred.
Fixed controls accept only ArgumentException(name) for duplicate/control keys and
ArgumentException(options) for traversal/reserved authored filenames; they report
before/after inventories and candidate-stream ownership without comparisons.
Inputs are original fixed memory data, not uploads. Per-file bytes cap at8192,
aggregate at32768, lifetime at65536, entries at8 and PDF responses at256KiB, with
finite text/storage/work/deadline limits. Downloads use `attachments-created.pdf`.
Current removal does not erase earlier copies or revisions. Selected HTTP tests
exercise this consumer.

The authoring contract used by the shared consumer is:

```csharp
using var builder = PdfDocumentBuilder.Create(boundedBuildOptions);
builder.AddPage(new PdfPageSize(200, 100));
using (var input = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("Caller-owned notes.\n")))
{
    await builder.AddAttachmentAsync("notes", input,
        new PdfAttachmentOptions { FileName = "notes.txt", MediaType = "text/plain" }, token);
}
// Add owns the bytes after success; the original input is no longer needed.
await builder.CopyAttachmentToAsync("notes", callerDestination, token);
await builder.SaveAsync(pdfDestination,
    new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = 262_144 }, token);
// Removing a current entry is explicit; re-adding this key is a separate call.
builder.RemoveAttachment("notes", token);
```

`LeaveOpen` on attachment options controls the input, while Save options control
the PDF destination. Copy always leaves its destination open. Invalid arguments
are admitted before input ownership transfers. Once a valid Add acquires an input
with LeaveOpen=false, failure cleanup also closes it; failed publication leaves
the builder unchanged. Removal after Save does not alter bytes already written
to the PDF destination. Relevant public API and HTTP coverage exercises the
selected ownership and roundtrip behavior; standalone snippets are illustrative.

The integrated `/attachments/portfolio` consumer uses ten schema fields to
cover all eight kinds: custom Text/Date/Number and file-derived FileName,
Description, ModificationDate, CreationDate and Size, plus additional text fields
for prefix-only and empty subitems. Typed JSON projections retain the leaf values
without adding serialization attributes to Core. The authored decimal
`0.1234567890123456789012345678`, source decimal12.5 and PDF date strings remain
exact metadata, with no culture parsing or geometry-number rounding.

The recipe changes caller arrays, saves and reads detached metadata after source
closure, removes the initial member to select the container, then clears Collection
and saves/reopens the remaining attachment. Collection membership is the whole
EmbeddedFiles tree; absent custom values stay absent. View, sort and initial member
are inert hints, without launching or reordering files.

Original source recipes include a missing initial member (permitted container
fallback), an omitted second sort direction (ascending default), and a scalar
sort-field/direction variant. Fixed wrong numeric-value/schema-type controls
accept only MalformedInput/PDF-023 at Open/GetPortfolio; a valid ten-field input
with MaxPortfolioFields=1 accepts only PDF-080 naming that cap. Normal recipes use
16fields/64values, eight attachments,8192 bytes/file,32768 aggregate bytes,65536
lifetime bytes,16384 text bytes,8MiB storage and256KiB input/PDF responses, with
finite work and deadlines. Downloads use `attachments-portfolio.pdf`. Only original
offline byte authoring ran; none of these consumers has been executed.

The selected CI profile refuses bounded, structurally valid source data with no
schema, unknown schema keys or file-derived overrides as UnsupportedFeature/PDF-023.
It never silently drops those entries or calls valid unselected data malformed.
The named I36-CI-extension follow-up retains that scope. MaxPortfolioValues counts
one per CI entry, plus each present data and prefix: direct/D-only2, prefix-only2,
empty1, data+prefix3; a PDF-null absent entry counts0. Actual shared Filespec CI is
counted once across aliases. Authored values use the same units. Schema and sort
structures remain bounded by their relevant field/general limits. Exact numeric
values also have invariant-string projections in reports for consumers that would
otherwise parse JSON numbers as binary floats.

The integrated `/attachments/assembly` consumer demonstrates explicit attachment
import separately from ordinary page import. Selected public API and HTTP tests
exercise these fixed paths; independent interoperability remains deferred.
Literal prefixes `first/`,
`repeat/` and `compressed/` are caller-chosen identities, never filesystem paths.
The files recipe selects native Unicode/path-looking metadata and Filespec aliases,
imports one source twice under different prefixes and adds a separate Flate input.
Original owners close before page reorder/rotation/removal, removal of one alias,
builder extraction, repeated Save, reopen/extract and an Info-only revision.

The portfolio recipe explicitly uses IncludePortfolio=true and selects every
source member into a destination with no collection. Initial/item references are
remapped; the destination's existing local attachment joins the collection with
absent custom values. Default import omits source collection/CI metadata. Colliding
keys are refused rather than overwritten, and equal payload bytes do not imply
deduplication. Source aliases retain actual shared identity within one call;
repeated import calls own independent namespaces.

Import freezes the native encoded graph before draining each distinct retained
payload once. The drain checks ordinary-filter framing, exact EOF, declared Size
and MD5 against those same owned bytes, with source/destination quota and lifetime
accounting active. It does not validate one source read and retain another or
allocate a complete decoded payload. Selected tests cover actual integrity,
accounting and refusal behavior. Explicit authored portfolio edits fork aliased Filespec metadata
when per-name CI diverges, while immutable payload bytes can remain shared.

The public usage shape is:

```csharp
using var builder = PdfDocumentBuilder.Create(boundedBuildOptions);
builder.AddPage(new PdfPageSize(200, 100));
var report = await builder.ImportAttachmentsAsync(source, ["file"],
    new PdfAttachmentImportOptions { NamePrefix = "copied/" }, token);
// After success, retained data belongs to the builder, independently of source.
await source.DisposeAsync();
await builder.CopyAttachmentToAsync("copied/file", callerDestination, token);
```

Fixed argument controls cover duplicate selection, collision, a control-containing
prefix, existing destination collection, partial collection selection and absent
source collection. Two original relocation fixtures require only the specific
UnsupportedFeature/PDF-023 import diagnostic: a missing indirect Collection.D
reference and an unmatched raw source hint `local` that would select the existing
destination key. Import refuses unresolved, unadmitted or stream-valued initial
hint closures instead of dropping metadata or retaining source object numbers.
Safe bounded nonstream values retain their exact typed values with relocated
references. Source inspection's container fallback and untouched preservation are
unchanged; broader relocation remains named I36-D-relocation scope.

Reports show mappings, collection choice and before/after snapshots without
comparisons. Selected per-file encoded/decoded caps are65536/131072 bytes, aggregate
caps262144, lifetime decoded1MiB,32 attachments,16 fields/128 values,16MiB accounted
storage, finite work/deadlines and1MiB PDF responses. Caller copy slabs cap8192
bytes. Downloads use the fixed `attachments-assembly.pdf` name. No filesystem,
archive, viewer or external resource is opened; removal does not erase source
files or older revisions. Selected HTTP tests exercise these journeys and controls.

Selected tests cover name/metadata bytes and suggestions, alias accounting,
async-only/nonseekable transport, malformed graph/variant diagnostics,
source-close independence and quota/cancel/cleanup behavior. The ledger records
the actual build and test scope. Independent interoperability, browser/render
validation and CPU/allocation/peak-memory measurements remain deferred.

For the narrow widgeted single-select Choice sanitizer profile, the associated file may be owned by its sole Widget. The sanitizer preserves the field, Widget, geometry and normal Form appearance, removes the Widget `/AF` key plus the exact catalog closure, and refuses field-level or ambiguous ownership. The Web sample demonstrates the path without exposing choice text or attachment contents; verification is deferred.

I65-412 supports one `/AF` owner on a widgeted single-select Choice field and one on its Widget, each with a distinct FileSpec/catalog alias. Both `/AF` keys and closures are removed together after the retained field/Widget/appearance and retired attachment identities are audited. Field-only and Widget-only profiles remain separate supported cases; verification is deferred.

I65-413 composes two exact widgeted list Choice roots when the first field owns its associated file and the second root Widget owns its file. It preserves both forms and removes both AF keys and their disjoint catalog closures after auditing all retained fields, Widgets and appearances. The shared Web sample includes the positive, baseline and eight refusal controls; sensitive field and attachment data remain private. Verification is deferred.

I65-414 composes two exact widgeted list Choice roots with one associated-file owner on each Widget. The field dictionaries contain no attachment owner; both distinct aliases and closures are retired while both fields, Widgets and appearances remain after the joint audit. The shared Web sample includes the positive, empty-page baseline and eight refusals. Sensitive values and attachment data remain private; verification is deferred.

I65-415 composes two exact widgeted single-select list Choice roots, each with one field-owned and one Widget-owned associated file. All four distinct FileSpec aliases and their disjoint closures are retired while the form objects and appearances remain after the joint owner/retention audit. The Web sample includes two rewrites, an empty-page baseline and eight refusal controls. Values, options, names and payloads remain private; verification is deferred.

I65-416 supports the exact three-root widgeted list Choice, dropdown Combo and editable Combo order with one associated file on each reciprocal Widget. It preserves all three fields and appearances, retires the three distinct one-to-one attachment closures after the joint retained-object audit, and includes an empty-page baseline plus eight refusal controls in the Web sample. Values, names and payloads remain private; verification is deferred.

I65-417 supports one exact three-root mixed Choice ownership map: the first list field owns the associated file, and the dropdown and editable Combo Widgets own theirs. It preserves all fields, Widgets, appearances and geometry while retiring three distinct one-to-one attachment closures after the joint retained-object audit. The Web sample includes two rewrites, an empty-page baseline and eight refusal controls. Values, names and payloads remain private; verification is deferred.

I65-418 adds the remaining five single-owner permutations across the exact three-root Choice profile: WFW, WWF, FFW, FWF and WFF. Every root has one owner, each closure is distinct and maps one-to-one to the catalog, and retained fields/Widgets/appearances are audited separately from retirement. Each Web journey compares two rewrites with an empty-page baseline and has eight refusal controls. Values, attachment names and payloads remain private; verification is deferred.


I65-419 adds `three-root-choice-dual-field-widget-owners-associated-files-removal`: the ordered list Choice, dropdown Combo and editable Combo each have one field-level and one Widget-level `/AF`. Six distinct FileSpecs map to six catalog aliases and pairwise-disjoint closures. Two rewrites preserve form objects and geometry while retiring all six owner keys and closures after the separate retained-object/closure audit; an empty-page baseline removes no owners. Eight refusals cover duplicate names, invalid values, a missing owner slot, broken reciprocity, malformed appearance, shared closure, extra catalog alias and attachment-budget exhaustion. Values, names and payloads remain private; downloads are disabled and verification is deferred.

I65-420 adds `widgeted-choice-two-associated-files-one-owner-removal`: one exact list Choice field owns one `/AF` array with two distinct FileSpecs. Their catalog aliases and pairwise-disjoint closures are retired, while the single owner identity, field, Widget and appearance are audited separately. The shared Web positive compares two rewrites with an empty-page baseline and reports one owner slot removed and two attachments removed. Eight refusals cover malformed array entries, duplicate FileSpec references, missing/extra catalog aliases, shared streams, invalid choice values, malformed Widget/appearance structure and an attachment limit below two. Choice values, names and payloads remain private; downloads are disabled and verification is deferred.

I65-421 adds `widgeted-choice-widget-two-associated-files-one-owner-removal`: one exact list Choice Widget owns one `/AF` array with two distinct FileSpecs. Their catalog aliases and pairwise-disjoint closures are retired, while the single Widget owner identity, field, Widget and appearance are audited separately. The shared Web positive compares two rewrites with an empty-page baseline and reports four removed attachment-owner occurrences and two removed attachments. Eight refusals cover malformed array entries, duplicate FileSpec references, missing aliases, an extra owner, shared closures, invalid choice values, malformed Widget/appearance structure and an attachment limit below two. Choice values, names and payloads remain private; downloads are disabled and verification is deferred.

I65-422 adds `widgeted-choice-dual-owner-three-associated-files-removal`: one exact list Choice field owns a two-FileSpec `/AF` array and its reciprocal Widget owns a one-FileSpec array. The three FileSpecs map one-to-one to catalog aliases and pairwise-disjoint closures. Two rewrites preserve the field, Widget, appearance and geometry while retiring both owner slots and all three attachment closures; the empty-page baseline removes no form or attachment owners. The report records six removed attachment-owner occurrences and three removed files. Eight refusals cover malformed owner entries, duplicate references, a missing alias, an extra owner, shared closure, invalid Choice values, malformed Widget/appearance structure and an attachment budget below three. Values, names and payloads remain private; downloads are disabled and verification is deferred.

I65-423 adds `widgeted-choice-field-one-widget-two-associated-files-removal`: one exact list Choice field owns one `/AF` FileSpec and its reciprocal Widget owns two distinct FileSpecs. The three FileSpecs map one-to-one to catalog aliases and pairwise-disjoint closures. Two rewrites preserve the field, Widget, appearance and geometry while retiring both owner slots and all three attachment closures; the empty-page baseline removes no form or attachment owners. The report records six removed attachment-owner occurrences and three removed files. Eight refusals cover malformed Widget entries, duplicate Widget references, a missing alias, unsupported Widget `/AFRelationship`, shared closure, invalid Choice values, malformed Widget/appearance structure and an attachment budget below three. Values, names and payloads remain private; downloads are disabled and verification is deferred.


I65-424 adds widgeted-choice-two-files-per-owner-removal: one exact list Choice field owns two distinct FileSpecs and its reciprocal Widget owns two other distinct FileSpecs. Four catalog aliases map one-to-one to pairwise-disjoint closures. Two rewrites preserve the field, Widget, appearance and geometry while retiring both owner identities and all four closures; an empty-page baseline removes no form or attachment owners. The report records eight removed attachment-owner occurrences and four removed files. Eight refusals cover malformed owner arrays, duplicate cross-owner references, a missing alias, an unsupported owner key, shared closure/appearance aliasing, invalid Choice data, malformed Widget/appearance structure and an attachment budget below four. Values, names and payloads remain private; downloads are disabled and verification is deferred.

I65-425 extends the one-root widgeted Choice attachment profile across single-select list, non-editable dropdown and editable Combo modes. Each mode supports field-only, Widget-only or dual `/AF` arrays with any positive number of direct FileSpec references within the combined `MaxAttachments` limit. The sample demonstrates three files under either single owner and three plus four across dual owners; the report counts two removed owner occurrences per file. Catalog aliases and payload closures must be distinct and are jointly audited before output. Twelve refusal controls cover empty/malformed arrays, duplicate or shared identities, alias problems, unsupported Choice details and combined quota failure. Values and attachment contents remain private. Verification is deferred.


I65-426 composes independent variable-length field and Widget `/AF` arrays across the exact two-root list and three-root list/dropdown/editable Choice sources. Every root has at least one owner and the combined number of distinct files must fit `MaxAttachments`. Seven Web positives each compare two rewrites with an empty-page baseline; twelve refusal controls cover malformed/empty owner arrays, FileSpec duplication and grammar, alias/closure conflicts, invalid Choice or Widget structure, unowned roots and aggregate quota exhaustion. The report preserves the existing two-owner-occurrences-per-file count and keeps names, values, options, aliases and payloads private. Verification remains deferred.
| Web journey | Root owner/file pairs | Files / owners / report count |
| --- | --- | --- |
| `widgeted-choice-bounded-multi-root-map-1-removal` | `(3,0), (0,4)` | `7 / 2 / 14` |
| `widgeted-choice-bounded-multi-root-map-2-removal` | `(1,2), (3,0)` | `6 / 3 / 12` |
| `widgeted-choice-bounded-multi-root-map-3-removal` | `(0,1), (2,3)` | `6 / 3 / 12` |
| `widgeted-choice-bounded-multi-root-map-4-removal` | `(1,3), (2,1)` | `7 / 4 / 14` |
| `widgeted-choice-bounded-multi-root-map-5-removal` | `(3,0), (0,2), (1,3)` | `9 / 4 / 18` |
| `widgeted-choice-bounded-multi-root-map-6-removal` | `(0,2), (1,3), (0,2)` | `8 / 4 / 16` |
| `widgeted-choice-bounded-multi-root-map-7-removal` | `(1,2), (2,3), (3,1)` | `12 / 6 / 24` |

The twelve shared refusal controls target empty owners, malformed FileSpecs, duplicate files within/across owners, missing/extra catalog aliases, shared attachment or appearance identities, duplicate root names, invalid Choice modes/values, malformed Widget appearance, an unowned root, and whole-document quota overflow. These are sample recipes; verification is deferred.

I65-427 extends those selected widgeted Choice profiles to arbitrary positive direct plain-string `/Opt` arrays, retaining raw order and values. Five Web journeys cover a five-option list (5 files / 2 owners / 10 report occurrences), seven-option dropdown (3 / 1 / 6), three-option editable Combo (3 / 1 / 6), two lists with one and four options (7 / 2 / 14), and mixed three-root list/dropdown/editable Combo with 3/5/7 options (8 / 4 / 16). Every positive compares two rewrites with an empty-page baseline and keeps option text private. Twelve controls refuse empty or indirect options, indirect/non-string entries, nested pairs, later duplicates, unmatched or editable-matching values, unsupported indices, broken Widget appearance and aggregate option/text/attachment budgets. Verification is deferred.

I65-428 extends the same selected widgeted Choice profiles to direct scalar `/Opt` entries mixed with exact direct two-string `[export, display]` pairs. Six Web journeys cover a mixed three-entry list (5 files / 2 owners / 10 report occurrences), three-pair dropdown (3 / 1 / 6), editable Combo whose `/V` equals an export but no display (3 / 1 / 6), two lists with mixed then all-pair options (7 / 2 / 14), mixed three-root modes (8 / 4 / 16), and two distinct displays sharing one export (2 / 2 / 4). Each positive compares two rewrites with an empty-page baseline. List/dropdown witnesses use raw and uniquely decoded displays; editable values differ from every display while exports stay inert. Pair/scalar representation, member order, option order and values remain unchanged. Twelve controls refuse malformed pair arity/types, indirect containers or members, extra nesting, ambiguous displays, export-only selection, editable display matches, empty/unsupported profiles, malformed owner/Widget/AP structure and actual aggregate text/option budget exhaustion. Export/display/value text, names, identities, aliases, payloads and PDF bytes stay private. Verification is deferred.

I65-429 retains an optional direct-string `/DV` on each field in the existing one-, two- and three-root Choice attachment profiles. It remains independent of `/V`. List and non-editable dropdown defaults must identify one raw display and the same unique decoded display; list default-selected indexes must preserve that witness while current selected indexes remain unchanged. Editable Combo defaults retain literal text independently, including values matching only an export or no option. Six shared Web positives perform two rewrites and compare against an empty-page baseline; twelve controls cover indirect/array/non-string defaults, export-only and unmatched witnesses, decoded ambiguity, unsupported owner/profile shapes and actual aggregate text/option limits. The sample withholds all default, value and option text, names, aliases, payloads and PDF bytes. Verification is deferred.

I65-430 preserves explicit current selection metadata on the supported widgeted list Choice profiles. An optional direct `/I [k]` must contain one in-range integer matching the unique raw and decoded display selected by `/V`; it neither creates nor changes `/DV` or the default-selected-index witness. Malformed native arrays retain the parser's PDF-041 classification, unsupported valid forms refuse with PDF-054, and actual option-budget failures retain PDF-080. Five Web journeys cover one list, two lists and the list in a mixed three-root form; each performs two rewrites plus an empty-page baseline. Twelve refusals cover malformed, indirect, conflicting, wrong-owner and over-budget indices. The sample reports typed index preservation without exposing values, options, field names, attachment data or PDF bytes. Verification remains deferred.

I65-431 retains optional direct integer `/TI` only on selected single-select list fields in those same widgeted Attachment profiles. The stored top-row index is preserved independently of current `/V`, optional `/I`, and optional `/DV`; explicit `/TI 0` remains distinct from absence in copied PDF data even though typed `TopIndex` defaults to zero. Combo, Widget, AcroForm, indirect and null owners remain unsupported. Direct malformed or out-of-range values retain PDF-041, valid unsupported shapes use PDF-054, and real work exhaustion remains PDF-080/MaxWork. No selected-visibility, scrolling, layout or AP regeneration behavior is claimed. Verification is deferred.

I65-432 retains optional direct field `/TU` and `/TM` strings independently on the exact one-, two- and three-root widgeted Choice attachment profiles. Five Web journeys cover list, dropdown, editable Combo, repeated names on separate fields and mixed UTF-16BE names; each compares two rewrites with an empty-page baseline. Twelve controls cover unsupported indirection/null/Widget ownership/extra keys, malformed strings, undefined PDFDocEncoding, older PDF editions, and actual `MaxFormTextBytes`/`MaxWork` limits. Typed preservation facts distinguish absent and present-empty names, while every name/value/alias/payload remains private. Verification is deferred.

I65-433 retains optional direct field `/Q` integers 0, 1, or 2 across those same exact Choice attachment profiles. Five journeys preserve left/center/right quadding metadata, including the difference between absent `/Q` and explicit `/Q 0`, alongside the independent value, option, index, label, Widget, appearance and attachment witnesses. Each compares two rewrites with an empty-page baseline. Twelve controls preserve PDF-041 malformed-value, PDF-054 unsupported-owner/profile and PDF-080 actual-work-limit diagnostics. Reports expose booleans and safe counts only; preserving an appearance stream does not realign its pixels. Verification is deferred.

I65-434 also permits the field ReadOnly bit on the selected single-select list, dropdown and editable Combo profiles, including the existing two-list and mixed three-root forms. Five journeys compare two rewrites with an empty-page baseline and retain native `/Ff` presence/value and typed `Flags` alongside all existing value, option, index, label, Widget and appearance witnesses. Twelve controls distinguish malformed direct flags (PDF-041), unsupported valid flag/owner shapes (PDF-054), and actual MaxWork exhaustion (PDF-080). ReadOnly remains a field property: it is not transferred to Widget `/F`, sibling flags are not changed, and the sanitization operation does not authorize later Fill or Reset; the existing Fill ReadOnly holds remain in force. DA/DR/style/font-owner closure is excluded. Downloads are disabled and verification is deferred.

I65-435 admits exactly the common field flag bits 0–2, combined with the already supported list, dropdown and editable Combo mode words, across the existing one-, two- and three-root Choice attachment profiles. It preserves native `/Ff` and typed `Flags`; Required remains an interaction constraint, and NoExport remains in the sanitized PDF. Five positives compare two rewrites with an empty-page baseline, then use the existing explicit FDF export API with every root selected. The private bounded export witness reports only selected, written and omitted counts plus whether all omissions were NoExport; it does not disclose field names or FDF bytes. Twelve controls distinguish malformed PDF-041 flags, valid unsupported PDF-054 values/owners, and actual PDF-080 work exhaustion. ReadOnly Fill holds remain binding. DA/DR/style/font-owner closure is not included. Verification is deferred.

I65-436 extends those exact Choice attachment profiles with one direct AcroForm `/DA` and `/DR` resource: F0 resolves to one distinct Helvetica Type1 WinAnsi font dictionary, and selected fields may carry direct-string overrides. The existing tokenizer validates the narrow `/F0 size Tf gray g` state and actual resource binding; the semantic copier preserves the shared font role, effective size and gray when aliases are renamed or inherited DA is materialized. Source-font closure is retained and audited separately from field/Widget/AP retention and retired attachment closures. The font is inert DA data; no ordinary content-font relaxation, glyph-coverage or AP-regeneration promise is added. Five positives each compare two rewrites with an empty-page baseline; twelve refusal control groups cover malformed bindings/state, unsupported font/state owners, and actual appearance/work limits. The DA-type group privately asserts direct Number(42) => PDF-041 and explicit-null/indirect AcroForm DA => PDF-054 without adding control IDs. Reports expose only safe counts and preservation booleans; DA bytes, field values/names, aliases and attachment contents remain private. Verification is deferred.

I65-437 extends this bounded Choice `/DA` profile with one nonstroking DeviceGray `g`, DeviceRGB `rg`, or DeviceCMYK `k` operation after F0 `Tf`. Every component is a finite decimal in `[0,1]`; copying preserves the exact model and values through permitted font alias changes and inherited-state materialization. Five positives compare two rewrites with an empty-page baseline; twelve controls cover malformed arity/components/bindings, unsupported stroking/mixed state and resource categories, plus actual appearance/work limits. The profile adds no color resources, conversion, ordinary page-color admission, rendering or AP-pixel claim. Reports remain value-safe and downloads are disabled. Verification is deferred.

I65-438 extends the same inert DA-only font resource to the closed Standard14 Type1 family already supported by the form semantic copier. The twelve Latin faces permit absent Encoding or a direct WinAnsi, MacRoman, or Standard encoding; Symbol and ZapfDingbats require absent Encoding. The direct Type, Subtype, and BaseFont names, F0 binding, one-entry Font map, and exact DA state remain bounded; extra entries, custom/indirect encodings and subset-prefixed names refuse. Five shared-Web positives preserve the selected face and Encoding presence/value across two rewrites and an empty-page baseline; twelve controls distinguish malformed PDF-041 input, valid unsupported PDF-054 roles, and actual PDF-080 appearance/work limits. No font fetching, host lookup, glyph coverage, renderability, or AP regeneration is implied. Values, names, DA bytes, attachment contents and PDF bytes remain private. Verification is deferred.

I65-439 retains optional character spacing `Tc` and word spacing `Tw` in the exact selected Choice `/DA` subset. The grammar is `/F0 size Tf [charSpace Tc] [wordSpace Tw] colorOperands colorOperator`, where the optional spacing operators appear at most once and in that order before the final supported nonstroking color operator. Each operand is a finite PDF decimal in `[-1,000,000, 1,000,000]`. Copying preserves operator presence, order and value, including the difference between absence and zero. A field `/DA` remains a complete-program override; omitted spacing does not inherit individually from the AcroForm program. Five Web positives compare two rewrites with an empty-page baseline, and twelve controls distinguish malformed PDF-041 arity/types, unsupported PDF-054 range/order/state, and real PDF-080 appearance/work exhaustion. Spacing is retained DA data only; it is not applied to text layout, glyph advances, appearances or rendering. The demo keeps values, names, DA bytes and PDFs private, and verification is deferred.

I65-440 extends that Choice `/DA` sequence to optional horizontal scale `Tz`, leading `TL`, and rise `Ts`, in that order after optional `Tc`/`Tw` and before one final device-color operation. `Tz` must be a finite decimal in `(0, 1000]`; `TL` and `Ts` must be finite decimals in `[-1,000,000, 1,000,000]`. The native scalar tokens and operator absence remain distinct from explicit `Tz 100`, `TL 0`, and `Ts 0`. A field `/DA` is still a whole-program override, so omitted state never inherits individual operators from AcroForm `/DA`. The five shared-Web positives cover inherited and overridden state, explicit defaults, and single-, two-, and three-root Choice forms; twelve controls distinguish malformed PDF-041 input, valid unselected PDF-054 state, and actual PDF-080 appearance/work limits. This is retention only: no text metrics, baseline/layout changes, appearance regeneration, rendering or ordinary content/page precision changes. Values, DA bytes, attachment content and PDFs remain private; verification is deferred.

I65-441 adds one optional `Tr` rendering-mode number (integral 0–7) after any present `Tc`/`Tw`/`Tz`/`TL`/`Ts` operators and before the final `g`, `rg`, or `k`. Five shared-Web journeys cover all eight mode values, preserving exact operator representation/order, absent versus explicit zero, and whole-program field overrides; twelve controls cover malformed PDF-041 operands, valid unsupported PDF-054 order/state, and actual PDF-080 appearance/work exhaustion. The operation retains this state without applying painting or clipping, rewriting APs, classifying hidden content, or claiming that a rendering mode proves removal. Values, DA bytes and PDFs remain private; verification is deferred.
I65-442 adds one optional six-component `Tm` after every present `Tc`/`Tw`/`Tz`/`TL`/`Ts`/`Tr` and before the final nonstroking device-color operator in the admitted Choice `/DA` subset. Components must be finite and within `[-1,000,000, 1,000,000]`; their values and order are retained without normalization, and absence remains distinct from explicit identity. Five shared-Web journeys each run two rewrites and an empty-page baseline to cover identity, translation, reflection/shear, singular and mixed matrices, including whole-program field overrides. Twelve controls cover malformed arity/type, valid unsupported range/order/state, and actual appearance/work exhaustion with PDF-041/PDF-054/PDF-080 distinctions. No geometry, clipping, rendering, appearance regeneration or HiddenContent behavior is inferred. Values, DA bytes and PDFs remain private; verification is deferred.
I65-443 adds one optional `w` after all present text-state operators and `Tm`, before final `g`/`rg`/`k`, with finite width in `[0, 1,000,000]`. Exact presence and value survive semantic copying: absent, explicit `1`, and explicit `0` stay distinct, and a field `/DA` replaces the inherited program as a whole. Five shared-Web journeys each perform two rewrites plus an empty-page baseline; twelve controls preserve PDF-041 malformed/negative input, PDF-054 unsupported range/order/state, and actual PDF-080 appearance/work-limit distinctions. Width is inert retained metadata: it is not applied to strokes or geometry and zero is not evidence of invisibility or removal. No rendering or HiddenContent claim is made. Values, DA bytes and PDFs remain private; verification is deferred.

I65-444 adds optional `J` line-cap and `j` line-join scalars after every present earlier text-state, `Tm`, and `w` entry, before final `g`/`rg`/`k`. Each accepts an integral numeric value in `{0, 1, 2}` and preserves order and independent absence versus explicit default `0`; a field `/DA` remains a whole-program override. Five shared-Web journeys each perform two rewrites plus an empty-page baseline. Twelve controls retain PDF-041 for malformed operands/fractional or out-of-domain enums, PDF-054 for valid unsupported order/state, and PDF-080 for actual appearance/work exhaustion. Cap/join values are inert metadata: no stroke geometry, rendering, or HiddenContent conclusion follows. Values, DA bytes and PDFs remain private; verification is deferred.
