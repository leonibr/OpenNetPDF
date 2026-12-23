# Additional filters and declaration inspection

**Core and shared sample integrated; verification deferred.** I25-01–04 have
matching Core/demo/docs delivery recorded in the ledger. Current R2 build/test
results and remaining acceptance work are recorded in the
execution ledger; independent visual and measured-resource
evidence remains separate.

The shared Web route is `/features/PDF-006/stream-features`. No uploads are accepted.
`AdditionalFilterSample` constructs original fixed one-page PDF1.7 sources, with
BOM UTF-16BE Info, direct stream lengths and literal cross-reference positions.

`run` demonstrates literal and repetition runs. `lzw0`/`lzw1` select EarlyChange;
`lzw-special` expands code258 at nextFree after one space, producing three spaces
before real drawing commands. Fixed byte controls `lzw-no-clear`, `lzw-padding`
and `lzw-trailing` exercise selected malformed/unsupported refusals.
`lzw0-widths`/`lzw1-widths` contain 64 real drawing sequences: 2304 ordinary
literal codes cross all three width transitions without saturating the table.
`mixed` orders ASCIIHexDecode, RunLengthDecode, LZWDecode with
aligned parameter slots. `tiff1/2/4/8/16` encode sample deltas high-bit first;
`png10` through `png15` each carry five rows with tags0–4. Reconstructed bytes
execute `q 0 0 m 32 0 l 32 48 l 0 48 l h f Q`, a filled 32 × 48 polygon;
they are not comments. These operators belong to the supported vector profile;
no standalone `re` operator is used. The run preset uses equivalent leading-zero
integer syntax to produce a genuine repeated-byte run.

Use `?handler=Describe&preset=mixed&workflow=async`, or choose `sync`/`scratch`.
The recipe inventories headers, opens and extracts through the public consumer,
imports page0, appends a90-degree rotation revision to the original, then closes
source/lease before saving the imported graph. It inventories both outputs. The
download returns the imported PDF. Reports also reopen the imported and appended
outputs through public APIs and expose actual page geometry, including the
revision's rotation; inventory alone is not geometry evidence.
Writer compression options remain None/Flate;
new managed encodings belong to admitted copied streams, not new authoring APIs.
Empty extracted text does not prove blank output or visual correctness.

The independent specification control included in descriptions is Table7 codes
`256,45,258,258,65,259,66,257`, bytes `80 0B 60 50 22 0C 0C 85 01`, expected
ASCII `-----A---B`. It is documentary, not executed by this drawing recipe. The
literal-only packer follows the Architect's decoder timeline: EarlyChange1 switches
after literal254; EarlyChange0 after literal255. The encoder and sample are not
independent correctness oracles. Width/reset/special-code/full-table, terminal
padding and intermediate/exact limits have dedicated public acceptance coverage;
the ledger records actual execution and remaining consumer gaps. This sample
alone does not establish every consumer or independent codec interoperability.

`?handler=Inventory&preset=unknown` lists an unknown ordinary payload filter without
decoding. `extension` declares direct AM BaseVersion1.7/ExtensionLevel0 and reports
unsupported semantics. `incomplete` sets the trailer Root to compressed Catalog
object6, indexed at member0 of object stream7 with an unknown codec. Its ordinary
stream headers remain inspectable, so `FilterInventoryComplete=true`; the requested
Catalog cannot resolve, so `ExtensionInspectionComplete=false` and the unresolved
object count is one. It cannot claim absent extension declarations. Add
`complete=true` to require both scopes and receive the selected
`UnsupportedFeature/PDF-006` safe422 refusal. Raw name bytes are copied numeric collections.
Only effective indexed ordinary headers and effective Catalog extensions are in
scope. This is not historical, content, registry, authentication or signature coverage.
ParameterPresent reports non-null slots and does not validate their semantics.

`?handler=Refusal&preset=extension&workflow=async` shows ordinary Open refusing the
unknown extension before downstream import/edit can start; no declaration is
stripped. `?handler=RevisionRefusal&workflow=async` separately requests a rotation
append and expects UnsupportedFeature/PDF-006 before any output; prefix preservation
does not authorize unknown extension changes. `unknown`, `run-trailing`, and `run-truncated` demonstrate actual ordinary
consumer refusal. Only the fixed expected error context is converted to422;
unexpected errors, cancellation and I/O retain ordinary handling. The incomplete
inventory refusal uses the Inventory handler, not ordinary Open assumptions.

Source capacity is64KiB and output capacity1MiB, one page, finite32MiB owner limits,
10million operation work, 40million lifetime work, 20second library deadlines and
a90second linked complete recipe deadline. Inspection caps32streams,8extensions,
32KiB detached result. Scratch is explicitly the existing64KiB private memory
provider; no default disk/provider policy. Async wrappers await source/output bytes
and refuse sync fallbacks; Seek/Position metadata is allowed. A logical8MiB sample
buffer/report allowance is a planning bound, not measured peak memory or a speed claim.

CCITT/JBIG2/JPX/Crypt/vendor execution, general JPEG pixel decoding, inline images,
PDF editions beyond1.7, arbitrary extension semantics and full release evidence
remain future scope. This sample is not the complete cross-reference/object/font/
image/Form consumer matrix. Dedicated tests cover selected public consumers;
the ledger retains their actual scope and results. Independent output/render
checks, benchmarks and fuzzing remain deferred; no publication is implied.
