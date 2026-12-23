# Explicit linearization sample

Status: **implemented — verification deferred** for I54-01's selected clear
page/path/font/image/Info layout. Core, shared navigation and usage docs are
integrated, including the I54-02 catalog and I54-03 protected composition extensions below. Source construction,
Save/Open/import, rendering, HTTP requests and checks have not run. This is not
Annex F validation, progressive viewing, range access or release acceptance.

The shared Web route is `/optimization/linearization`, with fixed allowlisted
Report/Download/Control handlers. `asynchronous=false` selects sync APIs.
Downloads choose `variant=baseline|first|second|restored`; every download regenerates
its actual bounded four-output journey and returns one detached result. Headers
are no-store/nosniff with fixed names. The existing single-operation admission
gate returns429 without queuing. No uploads, paths, arbitrary URLs or network
resources are accepted.

```csharp
var report = await builder.SaveAsync(destination, new PdfSaveOptions {
    Linearization = new PdfLinearizationOptions {
        Limits = new PdfLinearizationLimits {
            MaxLinearizationPages = 6,
            MaxLinearizationObjects = 4096,
            MaxLinearizationScratchBytes = 1048576,
            MaxLinearizationAccountedStorageBytes = 33554432,
            MaxLinearizationWork = 100000000
        }
    }
}, token);
PdfLinearizationReport? layout = report.Linearization;
```

Null Linearization retains ordinary output. The selected profile uses PDF1.7,
two classic xrefs, first logical page0 and actual page/shared/Info hints. It is a
full rewrite and preserves existing source/security/edition/action holds.
Default staging is owned segmented memory. Supplied IPdfScratchFactory or
IPdfAsyncScratchFactory returns an exclusive IPdfScratchLease whose Stream is
fresh, empty, readable/writable/seekable and has the requested MaximumBytes.
Async Save uses only the async factory; a sync-only external factory is an
options error before callbacks. No filesystem/network spool is implicit.

There are **12 journeys**: blank, paths, text, image, mixed-info,
shared-resources, native-content-array, native-shared-only, reordered-pages,
repeated-pages, external-scratch and seekable-output. Original paths and native
programs accompany existing licensed ABeeZee/JPEG assets, retaining their notices.
Native source pages share a real stream/image; page0 uses an actual Contents
array and another page has only the shared content stream. Selection [2,0,1]
and [1,1,0] supply actual reordered/repeated imports, not renamed snapshots.
Every imported source closes before Save. No native writer or product execution
was run while authoring these consumers.

Each journey performs ordinary baseline, first linearized, second linearized and
ordinary restored saves of the same graph. Text/image/shared consumers reuse an
original registered handle afterward. All outputs open/import through public
APIs into fresh inspection builders; opened sources close before content facts
are read. Actual snapshots show text/image/path metadata, without rendering.
Four downloadable byte lengths are separate from the library layout report.

The detached report exposes Profile, FileLength, FirstPageIndex,
FirstPageObjectNumber/EndOffset/XrefOffset, MainXrefOffset/MainXrefEntryOffset,
PrimaryHintOffset/Length, HintDataBytes/HintTables, StagingPasses,
BaselineLayoutPasses, DestinationWritePasses, ScratchBytesWritten/Read,
ScratchSeekCount, DestinationSeekCount and UsedExternalScratch. Main xref keyword
and entry offsets have different meanings; the primary hint extent is the whole
object. These are actual writer facts, not independent confirmation of layout,
hints, decoding, performance or accelerated reading.

There are **36 original control names**:34 initial-stage consumers and two
catalog-stage positive consumers delivered by I54-02 below. The nine linearization quota controls are pages-cap,
objects-cap, references-cap, depth-cap, shared-cap, hints-cap, scratch-cap,
storage-cap and work-cap. Output-cap, pre-cancel, invalid-limit and null-limits
cover parent output/cancellation and option snapshot validation.

External scratch controls are async-factory-required, factory-failure,
nonempty-scratch, nonseekable-scratch, unreadable-scratch, unwritable-scratch,
zero-grant, scratch-read-failure, scratch-write-failure, scratch-seek-failure,
scratch-flush-failure, scratch-dispose-failure, scratch-primary-cleanup and
scratch-cancel. They instantiate the real public contracts, enforce bounded
memory, record actual factory/lease/I/O events and clear their private backing.
The sync-only factory control also performs the valid sync Save journey; its
async counterpart expects refusal before callbacks. Scratch-primary-cleanup
raises the original writer error plus a cleanup error, without replacing the
primary. Scratch-cancel cancels the actual token during a successful private
write. No arbitrary synchronous fallback or Task.Run is used.

Destination-open/close/dispose and destination-prefix cover failed writes,
LeaveOpen, completed-output cleanup reporting and nonempty seekable output
arguments. Seekable-output has empty seekable storage but refuses every seek,
so any attempt to patch caller output becomes its original I/O failure.
The reported initial prefix is separate from bytes added by Save. Original
failure identities and destination ownership are captured before sample cleanup;
successful ordinary retries expose subsequent graph usability and actual reopens.
Scratch cleanup failure has no successful report; destination-only cleanup failure
may return CleanupFailed after completed output. Clearing is not secure erasure.

Annotations-profile/optional-profile retain their original names and now select
positive Save/reopen observations under the separate catalog extension below.
Optimization-profile/lossy-profile/encryption-profile now consume successful
combined Save/reopen paths under the separate I54-03 composition status below.
The encrypted reopen supplies the teaching User credential. These clear-origin
builders retry ordinary output with the combination options omitted; this does
not authorize plaintext output for a restricted encrypted-origin builder.

Each source is64KiB and output slab1MiB (four slabs). Builder caps are six pages,
eight images/four fonts,4,096 indirect objects,8,192 commands/page,1MiB content
stream,32MiB lifetime content,128MiB accounted storage,300million work/operation
and2billion lifetime work. Library operations use60-second deadlines; a linked
90-second token bounds the full request. Linearization additionally caps pages6,
objects4,096, references/shared references32,768, depth64, hints64KiB,
scratch1MiB, storage32MiB and work100million. Each quota control lowers only
its named ceiling to1; output-cap uses16 bytes. Parent ceilings remain binding.

Default staging's physical capacity remains constrained by its accounted storage,
not just scratch bytes. The explicit external provider is memory-backed, not a
disk provider; its one1MiB maximum lease per call stays owned until disposal.
Async scratch returns at most43 bytes per read and rejects synchronous payload
I/O/disposal. Async memory input returns at most37 bytes per read and rejects
synchronous reads/disposal; seek operations touch only owned memory. Nonseekable
destinations reject sync writes/flush/disposal in async mode. HTTP body writes
complete before response buffers are cleared.

Profile/planning/staging and the bounded actual scratch seek/read probe precede
destination writes. Later final-copy scratch seek/read, destination I/O,
aggregate work, deadline or cancellation may leave a prefix; no destination
transaction/seek/rollback guarantee is invented. Deferred checks remain required:
independent Annex F object order/xref/parameter/hint validation, blank/shared/
array/reordered/repeated page fidelity, reader-pair/incremental/security behavior,
exact quota/ownership/cancellation/cleanup diagnostics, range access fixtures,
ordinary and independent interoperability, CPU/allocations/peak memory. None ran.

## Catalog and advanced resource extension

I54-02 status: **implemented — verification deferred**. This subsection
and `LinearizationSample.CatalogStatus` remain separate from I54-01's status.
There are **21 new journeys and4 new controls**, bringing authored totals to
**33 journeys/40 controls**. The original12 journeys/36 control names remain;
annotations-profile/optional-profile now consume actual catalog output instead
of retaining obsolete refusals. No added source construction, output, check or
review execution accompanies these consumers.

New journeys: catalog-authored-resources, catalog-authored-form,
catalog-navigation, catalog-optional, catalog-structure, catalog-attachments,
catalog-portfolio, catalog-icc-metadata, catalog-native-ap,
catalog-native-hidden-ap, catalog-native-form, catalog-native-attributes,
catalog-native-objr, catalog-form-domains, catalog-ap-domains, catalog-ap-states,
catalog-reordered, catalog-repeated, catalog-native-pattern,
catalog-native-color and catalog-native-metadata.

Direct authoring uses real CalGray sampled color/alpha planes, sampled and
exponential/stitching functions, axial shading/pattern, tiling and transparency
groups shared across two pages. Other direct journeys create a text field/AP,
destinations/bookmarks/links/labels with actual page reordering, OC markers,
marked text and independent annotation OBJR, attachments/portfolio and a fixed
original ICC profile/output intent with Info/XMP. Existing license/asset notices
remain applicable; no binary asset, dependency or independent implementation of
PDF semantics is introduced. Source definitions and output-intent declarations
are neither color conversion nor standards/conformance evidence.

Native sources reuse existing bounded producers: current all-state/hidden APs,
choice form, full attribute/ClassMap/A/C/R metadata, mixed image/annotation OBJR,
sparse Form domains, all-slot and inactive AP domains, structured reordered and
repeated selection, nested-image tiling, native ICC/output-intent and XMP cases.
Those source producers run only inside an explicit requested sample invocation;
they have not executed during delivery. Generated source bytes are consumed by
actual Open/Import APIs, not treated as proof of valid linearization.

Catalog source cap is1MiB; original narrow source/assets keep64KiB. Import selects
all bounded source pages through ImportPagesWithNavigation with a destination
prefix; admitted form/structure/OC/resources retain their real import contracts.
Info/XMP and attachments/portfolio are transferred explicitly before source close.
No arbitrary source admission is loosened. Catalog-reordered and catalog-repeated
consume the existing structured assembly producer's actual page order and
multiplicity, not renamed snapshots or fabricated target mappings.

Each journey retains the four-save lifecycle. Reports now show detached builder
catalog facts before/after old-handle reuse and actual reopened catalog facts:
navigation labels/targets/bookmarks/links, form values/AP metadata, OC graphs,
ClassMap/attribute bindings and stored/effective values, structure MCID stream/
appearance/state/owner domains, annotation OBJR, attachments/portfolio and Info/
XMP presence/length. Every reopened attachment is copied to a bounded owned
destination; actual decoded byte counts remain distinct from source Size
declarations and from byte equality. Public snapshots retain identity indices,
not output-number assumptions. AP-state presence does not imply viewer activation.

The fresh inspection builder repeats real navigation/metadata/attachment/portfolio
transfers before closing each reopened source. Reimported form/structure/OC
snapshots are actual results; imported Info/XMP transfer facts are separate.
There is no invented public ICC/output-intent inspection getter. Actual typed
admission/import and content facts observe those resources within available APIs;
independent resource/profile preservation remains eventual verification.

HintTables comes directly from PdfLinearizationReport, together with the exact
hint object/data extent, front/main/entry offsets and pass/spool counters. The
sample does not synthesize successful table coverage from its recipe name.
Annex F page/shared tables remain mandatory; current present catalog families
need their actual Info/outlines/destination/forms/structure/labels/embedded-file
tables under the selected writer. ICC/XMP and other resource groups retain their
actual object closures. No semantic family or inactive AP is dropped to create
an easier interval. Table validity and interoperability remain unverified.

The four new controls are catalog-hints-cap, catalog-scratch-cap,
catalog-pre-cancel and catalog-external-scratch. They use a real AP owner-domain
source; the final control consumes successful external staging, while the first
three lower a finite ceiling or cancel before Save. Existing scratch factories,
async-only transport, admission gate, destinations and response lifetime remain
shared. Annotation/OC positive controls use CatalogStatus until root integrates
the current catalog delivery. The encryption/I52/I53 controls still require
their explicit later-profile holds; I54-02 does not declare those combinations
delivered.

Additional explicit family caps apply to both builder and reader:256 structure
elements,65,536 nodes, depth32,1,024 content items,262,144 structure text bytes,
2,048 ParentTree entries;128 annotations/page,65,536 annotation nodes and1MiB AP
bytes;64 form fields/128 widgets/32,768 nodes/1MiB form AP bytes;8 attachments,
65,536 encoded/decoded bytes each and262,144 aggregate bytes,1MiB lifetime decoded;
XMP16KiB/2,048 nodes/256 attributes;32 patterns/32 shadings/64 functions,
4,096 samples,256KiB pattern data,128 mesh records;8 ICC profiles/8KiB each,
64 tags/4,096 curve samples/16,384 table entries. Existing parent storage/work/
deadline/output and linearization limits remain binding; no renewed allowance.

Deferred verification includes every catalog table and closure, all AP slots and
inactive state owners, structure classes/attributes/IDs/OBJR/Form/AP domains,
attachments/portfolio/ICC/XMP, shared authored/native resources, reordered/repeated
selection/source closure/reimport/restore/handle use, quotas/async/cancel/factory/
primary-cleanup behavior and representative fidelity/bytes/CPU/memory. None ran.


## I54-03 protected composition extension

Status: **implemented — verification deferred**. `CompositionStatus` is
independent of the implemented I54-01 `Status` and I54-02 `CatalogStatus`.
Core03 selected integration is connected. These are authored real consumers;
source construction and product execution remain deferred. The original
`encryption-profile`, `optimization-profile` and `lossy-profile` controls now
consume successful Save/reopen paths, with the teaching User credential supplied
only for encrypted reopen. Their clear-origin builders retry ordinary output.
They share the composition implementation status; no execution is implied.

The declared total is **71 journeys / 52 controls**: the earlier33/40 plus38
journeys and12 controls. Twenty-one `protected-catalog-*` journeys repeat each
catalog family using its existing actual producer. Fifteen
`protected-options-1` through `protected-options-15` select all nonempty subsets
of bit1 deduplicate, bit2 remove unused, bit4 recompress streams and bit8 reduce
opaque images to8x8. Two more journeys are `protected-origin-user` and
`protected-origin-owner`. Recipes remain a fixed allowlist in the existing
single-operation Web handler; no source, path or URL is caller supplied.

The combination source is a fixed extension of the original three-page native
program. Distinct `/Im` and `/Twin` objects contain equal opaque32x32 Gray sample
payloads and both are painted. `/Unused` is a separate unpainted native image
binding retained by ordinary import. A third page's uncompressed content stream
contains256 repeated path programs, independent of the reducible images. This
provides actual witnesses for deduplication, unused removal, content recompression
and image reduction; no runtime outcome is asserted from the requests. A separate
original embedded-font page supplies an old handle reused after all four saves.
The original native journeys retain their previous source bytes and behavior.

All four variants request R6: ordinary baseline, first linearized, second
linearized, restored ordinary. Only the middle two request the selected
optimization subset. Ordinary restoration removes linearization and optimization
options while retaining encryption; it is not plaintext fallback. Fixed teaching
User password is `linearization-teaching-user`. The Owner-origin journey alone
selects explicit teaching Owner `linearization-teaching-owner`; other journeys
leave Owner private/generated and never attempt an Owner reopen. Neither fixed
credentials nor generated secrets enter JSON, URL parameters or filenames.
Mutable per-request User buffers clear after output/reopen work.

Protected-origin journeys import the existing protected reader fixture through
its actual User or Owner credentials, read public security information, import
and close its source before saving. Builder authorization is observed before and
after saves. Actual output `EncryptedSecurity` reports show inherited declared
and effective permissions, encrypted-origin history and whether Owner was
generated. All four output readers authenticate as User, report actual security,
read existing public catalog inventories and reimport pages/navigation/metadata/
attachments before closing the source. No new permission bypass is added.

Full detached `PdfSaveReport` values include `EncryptedSecurity`, `Optimization`,
`LossyImages` and `Linearization`. Optimization/lossy baseline and output encoded
stream byte counts are reported as supplied by the product, alongside actual file
bytes, layout/hint facts and reopened image dimensions. They are a physical
protected census, not a comparison of randomized ciphertext. File sizes include
layout/xref/hint overhead. In combined reports, held/WithinBounds/NotSmaller image
reasons and dimensions stay unchanged while final encoded bytes can reflect I52
recompression and R6 expansion. No size gain, fidelity or same-ciphertext claim
is inferred. Retained report decisions remain authoritative.

The combined optimization baseline uses the pre-optimization graph with the same
linearization and encryption profile as the selected output. A count-only pass
through the shared prepared emitter plans its own objects and hints before any
optional pass changes the graph. It retains no output payload and invokes no
scratch provider, cipher or random generator. Actual baseline processing still
consumes the operation's work, storage and optimization input allowances; its
hypothetical lengths do not consume final ciphertext-value admissions or caller
output bytes. Final emitted values retain their actual limits. An unsupported
baseline offset profile refuses rather than reporting invented totals.

HintDataBytes describes decoded hint bytes; PrimaryHintLength covers the whole
physical hint object, including its protected payload when R6 is selected. Final
hint ciphertext is created once, retained in owned storage for copying and wiped
on retirement. BaselineLayoutPasses records the count-only layout separately from
actual staging and destination passes. Scratch byte/seek counters describe actual
I/O, without adding virtual baseline positions. These facts remain unverified.

The12 new controls are `composition-encrypted-bytes-cap`,
`composition-optimization-work-cap`, `composition-lossy-decoded-cap`,
`composition-pre-cancel`, `composition-destination-open`,
`composition-destination-close`, `composition-destination-cleanup`,
`composition-scratch-cleanup`, `composition-missing-password`,
`composition-wrong-password`, `composition-restricted-widen` and
`composition-restricted-known-owner`. Valid setup precedes narrow Save/Open error
catches. Authentication controls first perform a real protected selected save;
restricted controls use an actual restricted User-origin import. Every retry is
an ordinary protected save of the same retained builder. Ownership, prefix bytes,
original host failure identity, cleanup and authorization facts are returned.
No refusal is synthesized from an unsupported profile exception.

The existing deadlines, admission gate, strict async input/output/scratch I/O,
four1MiB output slabs and source closure rules remain. New composition options
set optimization objects4096/edges32768/depth64, compared/decoded/encoded16MiB,
stream4MiB/storage32MiB/work50million/diagnostics128; I52/I53 share per-ceiling
minima. R6 limits are values16384/string256KiB/stream1MiB/aggregate4MiB/random256KiB,
accounted encryption storage16MiB/work200million. Open additionally limits
decrypted bytes to64MiB per operation/256MiB lifetime. Requests remain bounded by
the60-second library deadline and90-second request cancellation, so expensive
protected workflows can refuse or cancel without any promised timing result.
No source construction, encryption, Save/Open/import, output, rendering, HTTP,
performance or verification execution ran while authoring this extension.
