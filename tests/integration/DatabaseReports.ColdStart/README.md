# Process-cold SQLite streaming, rounds 21–30

This Linux-only benchmark isolates the streaming handler from the multi-library
comparison worker. Both use the same experimental OpenNetPdf assembly, managed
page compressor and SQLite input. The separate executable uses the same
assembly name for access to the experiment internals. Keep its output separate.
It only exposes a loopback download and optional test gate.

## Run

Use the repository SDK, .NET and ASP.NET Core runtimes 10.0.14 for x64 Linux,
the Native AOT build prerequisites (including clang and zlib development files),
Node, Python 3 and procfs. Start at the repository root. Build the comparison
worker first to produce the experiment-only Core DLL. Seed once in a fresh
artifacts/database directory. The script overwrites the cold run logs and PDFs.

```sh
p=tests/integration/DatabaseReports
dotnet build "$p" -c Release -p:RestoreLockedMode=true
npm ci --prefix "$p"
"$p/node_modules/.bin/playwright" install chromium
dotnet "$p/bin/Release/net10.0/DatabaseReports.dll" seed
bash "$p.ColdStart/run.sh"
cat artifacts/database/cold/results.md
```

## Interpretation

Every measurement starts a process. Timing begins just before spawn, includes
template preparation and schema validation, and ends at Chromium save completion.
Chromium is running with a new page before spawn. The machine and its filesystem
caches stay warm. The home page is loaded before the first download. Browser
scheduling, Playwright actionability checks and local disk writes affect timing.
Reversing and rotating the order reduces bias from changes in host load.

The control runs the previous stream-managed worker. Rounds 21–23 compare the
JIT host with slim routing, a minimal routed host and a direct handler. Round 24
disables tiered PGO for the direct handler. Rounds 25–26 publish ReadyToRun for
slim and direct. Rounds 27–29 compile the three hosts with speed-optimized
Native AOT. Round 30 uses size optimization with the direct handler. The runtime
and SDK are pinned separately. The AOT and ReadyToRun restores use dedicated
locks. All builds retain the managed PDF compressor. SQLite uses its native
provider. No HTTP compression or saved report cache participates.

Each variant gets three launches for each input during screening. The control,
26, 28 and 29 then get seven independent launches each per input. Raw records
are in screen.jsonl and confirm.jsonl. The report separates process-wide
allocations during the handler from allocations during report preparation.
Neither covers all host startup allocations. RSS increase measures server
memory from just before click, with browser memory excluded.

Every save must match the original PDF digest, filename, media type, row count,
input size and page count. The script checks the common PDF with the original
verifier. Outside timing, it checks first-page delivery while the reader is
paused, cancellation and SQLite handle cleanup, concurrent requests, malformed
input, chunk boundaries and partial pages on the three final candidate hosts.

## Native AOT allocations and latency, rounds 31–40

The retained Round 37 experiment uses a static comparison to sort the packed
Huffman weights. Each page and the final cross-reference stream use three
trees. This change keeps the sort order and the original per-page HTTP writes.
It needs no CPU-specific publish flags.

For a paired comparison, preserve the original Round 29 speed-published host
with its SQLite library under artifacts/database/cold/aot before rebuilding.
The earlier run.sh replaces that directory. To recreate the control in a
separate copy, use the Round 29 default `queue[..count].Sort();` in
ManagedReportDeflater.Tree and publish the speed build there. Use the same
database, prepared by the seed step above. From the worktree root run

```sh
export DOTNET_PROCESSOR_COUNT=4
p=tests/integration/DatabaseReports
n=artifacts/database/cold/next
dotnet build "$p" -c Release -p:RestoreLockedMode=true
dotnet "$p/bin/Release/net10.0/DatabaseReports.dll" check-codec
dotnet publish "$p.ColdStart" -c Release -r linux-x64 -p:RestoreLockedMode=true \
  -p:PublishAot=true -p:OptimizationPreference=Speed -o "$n/final"
bash "$p.ColdStart/verify-aot.sh"
cat "$n/final.md"
```

The paired run alternates process order across 15 launches per host and input.
It measures from launch through the first browser save. Managed allocation
counts apply to the report handler after the home page has loaded. A client
that goes straight to /report can incur additional initialization costs.

The separate screening snapshots and data are under artifacts/database/cold/next.
Rounds 31–36 examined the HTTP pipe with immediate writes, explicit flushes
and thresholds from 4–32 KiB. Round 37 cached the comparison. Round 38 tested
an in-place Shell sort. Round 39 added host-specific instructions, and Round
40 batched small writes into 4 KiB after the first page. The screening and
seven-launch confirmation tables are in results.md. The direct HTTP check in
direct.py runs against the saved trial workers without browser navigation.
