# SQLite browser download test

This standalone Linux test serves a valid 500 MB PDF attachment from a file-backed SQLite database through ASP.NET Core and downloads it in headless Chromium. The PDF is exactly 500,000,000 bytes. It contains one text page and an embedded synthetic file. The API responds with `application/pdf` and the attachment name `sqlite-500mb.pdf`. The server listens on a temporary loopback port.

The seed command uses SQLite's incremental BLOB API and a 256 KiB scratch buffer. The download endpoint keeps a read-only SQLite connection open while ASP.NET Core streams the `SqliteBlob` as a file response. SQLite reads execute synchronously. For unconditional GETs, the default path reads directly into 64 KiB slices of Kestrel’s response writer and awaits each 512 KiB flush. A per-connection SQLite page-cache setting limits native pager memory. HEAD, range and conditional requests use ASP.NET Core’s file result. [Microsoft.Data.Sqlite BLOB I/O](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/blob-io) · [SQLite async limitations](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/async) · [ASP.NET Core stream file results](https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.http.typedresults.file?view=aspnetcore-10.0) · [Kestrel response buffers](https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.server.kestrel.core.kestrelserverlimits.maxresponsebuffersize?view=aspnetcore-10.0) · [ASP.NET Core response writer](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/middleware/request-response) · [SQLite page-cache setting](https://sqlite.org/pragma.html#pragma_cache_size)

## Run from the repository root

Use the .NET SDK pinned by the repository and Node.js 20 or later. Playwright installs the matching Chromium build.

```sh
tool=tests/integration/OpenNetPdf.Tests.SqliteBrowserDownload
out="$PWD/artifacts/sqlite-browser-download"
mkdir -p "$out"
dotnet build "$tool" -c Release -p:RestoreLockedMode=true
npm ci --prefix "$tool"
npm --prefix "$tool" exec -- playwright install chromium

db="$out/payload-pdf.sqlite"
if [ ! -f "$db" ]; then
  dotnet "$tool/bin/Release/net10.0/OpenNetPdf.Tests.SqliteBrowserDownload.dll" seed "$db"
fi
npm --prefix "$tool" test -- "$db" "$out/browser-results.json"
```

Each run clicks the download link three times and waits for Chromium to finish writing to disk. It checks the suggested name, PDF signature, exact size, and SHA-256 for all three files, then removes the temporary browser downloads. The harness also checks the full response headers, compares a 64 KiB partial response to the same byte range in a verified download, and checks a 416 response for an unsatisfiable range. A separate HTTP client pauses reading for a second, then disconnects so the harness can verify that the server releases the request. [Playwright browser downloads](https://playwright.dev/docs/downloads)

The harness fails if a transfer allocates or grows server RSS by 128 MiB, if the server RSS high-water mark reaches the fixture size, or if a request stays active after a client disconnects. These thresholds let the test catch full-file buffering.

Elapsed time includes the click and Chromium's write to local disk. SHA-256 verification runs afterward. The test samples the server process RSS every 10 ms, including anonymous and file-backed memory at the peak. Managed allocation is the process-wide sum of allocations during a download. The SQLite pager measurement is the connection’s approximate page-cache usage before the connection closes. Results describe loopback HTTP on this host, with the seed process excluded.

To compare SQLite page sizes on the same payload, seed a second database at a different path with the optional page size argument. Use the same browser command for each database and alternate the order of complete runs.

```sh
dotnet "$tool/bin/Release/net10.0/OpenNetPdf.Tests.SqliteBrowserDownload.dll" seed "$out/payload-pdf-64k.sqlite" 65536
npm --prefix "$tool" test -- "$out/payload-pdf-64k.sqlite" "$out/browser-64k-results.json"
```

The database and reports go under the repository's Git-ignored `artifacts` directory.

## Compare memory settings

The default uses a 64 KiB SQLite page cache, 64 KiB reads, 512 KiB response batches, and workstation GC for the loopback, single-download workload. Use the command below for the original direct-read baseline. It uses SQLite’s default page cache, the framework’s stream copy, and server GC.

```sh
SQLITE_DOWNLOAD_CACHE_KIB=0 SQLITE_DOWNLOAD_BATCH_KIB=0 DOTNET_gcServer=1 \
  npm --prefix "$tool" test -- "$db" "$out/browser-memory-baseline.json"
npm --prefix "$tool" test -- "$db" "$out/browser-memory-optimized.json"
```

To compare the inherited stream read with direct BLOB reads through the framework’s file result, disable batching in both runs.

```sh
SQLITE_DOWNLOAD_BATCH_KIB=0 npm --prefix "$tool" test -- "$db" "$out/browser-framework-results.json" framework
SQLITE_DOWNLOAD_BATCH_KIB=0 npm --prefix "$tool" test -- "$db" "$out/browser-direct-results.json" direct
```

## Native AOT memory test

On Linux, install the native build prerequisites listed by Microsoft before publishing. The ordinary test still works with a framework-dependent build. The native comparison uses the same SQLite database and Chromium checks. [Native AOT deployment prerequisites](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/#prerequisites)

```sh
dotnet publish "$tool" -c Release -r linux-x64 -p:PublishAot=true \
  -p:NuGetLockFilePath="$out/native-packages.lock.json" -o "$out/native"
DOTNET_PROCESSOR_COUNT=2 SQLITE_DOWNLOAD_BATCH_KIB=256 SQLITE_DOWNLOAD_SLICE_KIB=64 \
  SQLITE_DOWNLOAD_EXECUTABLE="$out/native/SqliteBrowserDownload" \
  npm --prefix "$tool" test -- "$db" "$out/browser-memory-native.json"
```

The measured lower-memory profile uses 64 KiB reads and a 256 KiB flush interval. Compare first-download RSS growth from a fresh server and median managed allocations across complete downloads. Do not count a warmed process as a cold memory improvement. The SQLite pager statistic is an estimate of the connection’s native page-cache memory. It is not a decomposition of process RSS, which also covers runtime, allocator, DLL and transport pages. [SQLite connection status counters](https://sqlite.org/c3ref/c_dbstatus_options.html)

## Compare with a full-buffer control

The opt-in `buffered` mode reads the same SQLite payload into one managed
array before sending response headers. It is a positive control for the
memory probe. The browser runner requires the control to allocate at
least the fixture size. Range and conditional requests use the same
file-result path as in the streamed modes.

Use a fresh server for each run. Keep GC, SQLite page cache, read size,
and CPU affinity fixed. The example runs the configurations forward and
backward to reduce order effects. Choose CPUs available on your host.

```sh
tool=tests/integration/OpenNetPdf.Tests.SqliteBrowserDownload
out="$PWD/artifacts/sqlite-browser-download"
db="$out/payload-pdf.sqlite"
BENCH_CPUS=7-10
export DOTNET_PROCESSOR_COUNT=2 DOTNET_gcServer=0
export SQLITE_DOWNLOAD_CACHE_KIB=64 SQLITE_DOWNLOAD_SLICE_KIB=64
run() {
  local mode=$1 batch=$2 repetition=$3
  SQLITE_DOWNLOAD_BATCH_KIB="$batch" taskset -c "$BENCH_CPUS" \
    node "$tool/browser-test.mjs" "$db" "$out/$mode-$batch-$repetition.json" "$mode"
}
run buffered 0 1
run framework 0 1
run direct 0 1
run direct 512 1
run direct 512 2
run direct 0 2
run framework 0 2
run buffered 0 2
```

The reports include browser download time and a separate loopback HTTP
probe's time to the first response body byte and total transfer time.
The probe hashes the entire stream incrementally without saving it to disk. Managed allocations and process RSS remain separate
measurements. An RSS increment is reported relative to the idle sample
before that download, with first transfers identifiable by iteration.
