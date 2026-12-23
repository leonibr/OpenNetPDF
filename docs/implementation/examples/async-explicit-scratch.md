# Explicit scratch for nonseekable OpenAsync

Explicit .NET10 consumer; authorized build/public-API test results are in the
R1 ledger. Set AsyncScratchFactory to a caller
provider implementing IPdfAsyncScratchFactory.CreateAsync(request,token), returning
an exclusive IPdfScratchLease with a stable distinct Stream. The fixed grant is
min(MaxInputBytes,MaxScratchBytes); MaximumBytes must exactly match it. Scratch
must be readable/writable/seekable, initially empty at position zero. There is no
default memory/file/cloud provider, implicit temp directory or backend selection.

Seekable OpenAsync invokes neither factory; nonseekable OpenAsync uses only the
async property. Synchronous Open uses only ScratchFactory. Supplying the wrong
property retains nonseekable refusal; both can be supplied without fallback.
Null/options errors are synchronous; operational errors belong to the Task.

Copy uses one1024-byte buffer with awaited source ReadAsync and scratch WriteAsync,
FlushAsync, then metadata rewind. Core never accesses original nonseekable
Position/Length/Seek or synchronous byte methods. At the cap a one-byte read
distinguishes zero EOF from surplus; it never writes the surplus. Input controls
ties; otherwise scratch cap controls. Invalid returned counts are IOException.
Provider/source exception identity is preserved. Creation is awaited once; a
returned distinct identity is acquired before observing post-await cancellation.
Null/throwing identity getters and same-object aliases do not transfer the lease.
Provider owns unpublished resources; hidden backing aliases/exclusivity are host
responsibilities. Core never separately disposes the scratch Stream.

One ReaderBudget/start/token/work/lifetime spans copy and complete async parsing,
not recursive OpenAsync or reset. Physical copy is work, not decoded lifetime.
Full delivered classic/xref/object/revision/filter/resource/text/Form/JPEG grammar
uses the scratch source. Initial preparation9280 = copy5184 + owner2048 + async2048;
after buffer clearing/copy refund, parser20,480 + root4096 overlaps owner2048 and
preparation2048 =28,672 plus actual growth. ReleaseParsingStorage explicitly keeps
preparation2048 until continuation borrows clear, then refunds it. Retained result
uses base4096 + pages/Info/image inventories + scratch owner2048. Provider extent
and actual storage are its explicit policy, not magically included in Core9280.

The returned document owns the lease for every LeaveOpen setting. LeaveOpen=true
borrows original only until copying returns; future parsing uses scratch.
LeaveOpen=false ownership starts after entry validation, including failed open,
and retains original until document disposal. Failure clears parser/decoders
before lease then original DisposeAsync, attempts both even on cleanup faults,
preserves primary diagnostics and only then clears/refunds. No failed publication
returns a partial document. Cancellation does not waive terminal disposal.
Successful document DisposeAsync follows existing guard and lease-then-original
protocol; synchronous Dispose remains synchronous. No secure erase/crash/durability
guarantees or aggregate-import/storage accounting follows from a single lease.

The shared PDF030 explicit-scratch section has a private capped-memory provider,
nonseekable wrapper forwarding real Memory ReadAsync and refusing sync reads,
licensed52,118-byte filtered page/Form/JPEG/text input, exact-N success,
document-owned original, missing-opt-in, scratch and input N+1 refusal recipes.
Finite factory allocation (B(C,1)+2048<=67,648), Core limits, RequestAborted,
no-store/nosniff and detached result cleanup remain the consumer contract.
The ledger records the exercised build/test scope; no renderer or benchmark run
is supplied by those tests. Original gates
and full I14/I21/I00-I79 obligations remain pending. See AsyncScratchSample.cs and
Fixtures/I14/async-scratch-recipe.json for source and pinned asset provenance.
