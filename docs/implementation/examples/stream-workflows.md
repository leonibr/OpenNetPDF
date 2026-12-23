# Complete stream workflow recipes

Seat: Implementer. I21-WEB-WORKFLOW-01 is **implemented — verification deferred**
under the current I21 contract.
This is one composed consumer workflow, not proof of whole-library async parity.
Authorized build/public-API test results are in the R1 ledger.
Broader output validation, rendering and measurements remain deferred.

Use `/features/PDF-081/workflows` in the same Web app. The helper is
`PageImportSample.Workflow.cs`; `Workflows.cshtml` and its handler expose fixed
Download/Describe routes. Choose `workflow=sync|async|scratch`,
`embedding=full|subset` and `compressed=true|false`. Unknown presets return 400;
cancellation and unexpected errors propagate. There are no uploaded documents,
caller text/operators, external fonts or native renderers in these requests.

| Path | Source operations | Destination and ownership |
| --- | --- | --- |
| sync | Open, GetPageText, ImportPages on the fixed seekable source | Source uses Dispose before two Save calls; results use sync Open/GetPageText/Dispose |
| async | Awaited OpenAsync, GetPageTextAsync, ImportPagesAsync | Source uses DisposeAsync before two SaveAsync calls; results use awaited Open/extract/disposal |
| scratch | Nonseekable input plus explicit private async memory lease factory, then the async path | Reader-owned lease and original input both close before destination SaveAsync; no factory/default filesystem policy is added |

Every path uses the same generated three-page source with transformed vectors,
fixed text, a licensed Full/Subset TrueType font, JPEG and PNG/mask resources.
Source fixture preparation is shared and uses sync Save independently of the
consumer being shown. Detached source geometry/text is read, then [2,0,2] imports
ordered duplicates. Sources end before either Save. First and second outputs are
reopened for detached descriptions; the download publishes the second PDF only
after the complete recipe and builder disposal. Descriptions retain page boxes,
rotation, text, glyph counts and output lengths, without reader/glyph collections.
No byte-equality assertion, independent mode comparison, visibility, resource-sharing
measurement or rendered-output claim is made.

Compression selects applicable authored source/output content and image streams.
Copied admitted encodings are retained; it does not recompress every stream.
Page-info access uses detached admitted metadata, not an invented async wrapper.
Scratch positioning uses normal Stream properties/Seek, while caller source byte
reads use the approved awaited paths. The nonseekable wrapper refuses sync reads.

Generated input caps at 262,144 bytes; scratch mode further caps input/grant at
65,536 bytes. The private factory's array/bookkeeping policy caps at 67,648 logical
bytes per lease. Each Save has its own nonexpanding 1 MiB slab; the first scope
ends before the second allocation. The second detaches into at most another 1 MiB.
The sample's conservative 8 MiB buffer/description envelope includes both Save
slabs, generated input, lease and retained text (at most three groups of four pages
times 8,192 code units, plus records). Core states and transient extraction results
have separate finite owner limits; two 64 MiB owner caps can overlap. These are
planning limits, not actual allocation, peak-memory or process/host ceilings.
Runtime/provider overhead and delayed garbage collection can add physical memory.

Builder caps are four pages/fonts/images, 128 indirect objects, 256 commands/page,
state depth 16, 128 KiB stream content, 4 MiB lifetime content, 1,024 code units/run,
8,192 lifetime text, 128 KiB lifetime decoded images, 64 MiB accounted storage,
32 million operation/128 million lifetime work and 30 seconds. Readers use four
pages/128 objects, direct/reference depth 32, token bytes 4,096, collection entries
4,096, operators/page 1,024, graphics depth 16, four image/mask resources, image
encoded bytes 65,536, dimension 64/pixels 4,096/decoded bytes 16,384, four filters,
predictor rows 65,536 and finite matching content/storage/work/deadline limits.
Import caps at three selected pages, 1 MiB copied payload, 128 closure objects,
reference depth 32 and 30 seconds. Extraction caps at 8,192 code units/glyphs per
page. The approved aggregate-import limits are an additional tighter boundary;
their Core integration is implemented with verification deferred, not supplied
by the demo itself. See [import budgets](import-budgets.md) for exact fixed caps
and owner-versus-shared admission.

For exact individual refusals see the same app's
[page import](page-import.md) page/decoded-image/copied-payload/scratch examples.
Full/Subset font, JPEG/PNG, paragraph/invoice and stamp recipes remain in
their feature sections. Their existence does not establish every variant's async
compatibility. No large input is allocated merely to force a shared hard ceiling.

Responses use no-store/nosniff, fixed filenames and RequestAborted. Unsupported
document/resource/signature relationships retain current explicit refusal policy;
there is no redaction or signature-preservation claim. The existing ABeeZee/OFL
and original image notices remain applicable. R1 codec portability follows the
[managed codec contract](codec-hosts.md). Remaining checks cover exhaustive API integration,
async-only and short IO, held-await overlap, failure/cancellation/cleanup, exact
limits/priority, repeated Save/parity, source ownership, output/HTTP/rendering,
interoperability and representative allocation/CPU/live-scratch/process evidence.
