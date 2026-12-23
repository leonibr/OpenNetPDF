# Import owner and aggregate budgets

Seat: Implementer. The Architect contract
defines I21-AGGREGATE-IMPORT-01. **Core integration is implemented — verification deferred.** The current state is recorded in status.md.
This guide explains the contract, not executed limit or performance evidence.

ImportPages and ImportPagesAsync copy supported selected pages into an existing
builder in one atomic operation. Each owner keeps its configured limits. The
import also has fixed shared ceilings across its source and destination:

| Dimension | Shared ceiling | Resource-limit name |
| --- | --- | --- |
| Controlled work visits | 10,000,000 | AggregateWork |
| Accepted decoded stream-stage output | 536,870,912 bytes | AggregateDecodedBytes |
| Expanded image pixels | 100,000,000 | AggregateDecodedPixels |
| Simultaneous logically accounted library storage | 134,217,728 bytes | AggregateAccountedStorageBytes |
| Simultaneous full scratch capacity grants | 536,870,912 bytes | AggregateScratchBytes |
| Whole-call elapsed time | Minimum of 30 seconds, both owner deadlines and import deadline | Deadline |

These shared ceilings cannot be raised through owner options. A tighter configured
owner limit still applies. For the same requested debit, cancellation/deadline and
necessary input/state checks precede quota admission; owner quota refusal precedes
shared quota refusal. Code must not rely on a later limit hiding an earlier failure.

```csharp
// source is an open, caller-owned PdfDocument; target is a caller-owned builder.
await target.ImportPagesAsync(source, new[] { 2, 0, 2 }, new PdfImportOptions
{
    MaxPagesPerImport = 3,
    MaxCopiedBytes = 1_048_576,
    MaxClosureObjects = 128,
    MaxReferenceDepth = 32,
    Deadline = TimeSpan.FromSeconds(10)
}, cancellationToken);
// Successful import owns independent copied values/bytes. The source can end
// before target.Save/SaveAsync; unsuccessful import installs none of this call.
```

The source reader's already retained storage and the destination's existing graph
participate at entry. New buffers, maps, copied values, font validation, old/new
inventory overlap and decoder state participate before allocation. Logical releases
follow actual category lifetimes; a configured maximum or process-memory reading
does not replace this accounting. Removing the operation's observation does not
free the caller's source graph or lease. Cleanup remains owned by the appropriate
reader/builder even when a call fails.

Decoded-byte accounting counts each accepted filter/predictor/materialization
stage actually processed during the call, including xref/object/content/font/map/
image paths. Re-decoding counts again. Copying admitted encoded bytes is not a
second decode. JPEG pass-through/header inspection is not pixel decoding. Actual
PNG plane processing charges width × height, with independently processed mask
planes counted separately. Source Open work completed before import is not charged
again as import work; its owner lifetime costs remain consumed.

A reader opened with explicit scratch contributes its full still-live fixed grant,
even if its current PDF length is smaller. The import does not acquire another
lease or select a production provider. Scratch capacity is distinct from library
managed storage and decoded bytes. Provider-owned costs remain subject to the
caller's provider policy; a capacity grant is not physical memory, file extent,
secure deletion, host-wide containment or a calibrated performance guarantee.

Shared refusals use ResourceLimitExceeded/PDF-080 with the actual ImportPages or
ImportPagesAsync operation and the exhausted limit name above. Existing owner,
input/rights/feature, I/O and cancellation errors retain their meaning. Failed work
already performed is not refunded; unperformed rejected work is not fabricated.
The source and destination guards cover async work and terminal cleanup. Imported
state has no source/context alias, and later Save needs no lazy source guard.

The same app's [complete stream workflow](stream-workflows.md) exercises a normal
bounded caller through sync, async and explicit-scratch paths. The
[product workflow](product-workflow.md) composes invoice generation and editing;
its current integration state is in the ledger. Do not allocate a large request
solely to force these fixed shared ceilings. Exact exhaustion/precedence, decoder
quarantine, repeats, live-category resets, scratch grant entry, cancellation,
rollback, cleanup and async parity remain deferred verification, along with
compilation/output/HTTP/rendering and representative memory/CPU measurements.
