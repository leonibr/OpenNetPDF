# Inventory reports from SQLite

This .NET 10 sample reads one synthetic inventory as a large SQLite field
or as 500 ordered rows. Both routes generate and download the same
1,000-page PDF through the public OpenNetPDF Core package. Use it to measure
how much of a report can be delivered with bounded input and transport
buffers and how much memory the document builder still needs.

By default the sample reads incremental SQLite BLOBs in 8 KiB chunks. It accepts only
the synthetic fixture's printable ASCII paragraphs, with a 256-byte
paragraph limit and a 3,240,000-byte input limit. SQLite reads in
Microsoft.Data.Sqlite are synchronous. The sample checks request
cancellation between bounded reads and during PDF building, saving, and
response copying. [SQLite BLOB I/O](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/blob-io) · [SQLite async limitations](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/async)

The public builder retains the authored pages. The default route completes the
PDF in a delete-on-close temporary file before starting the HTTP body.
The 32 MiB output budget applies to the file. The builder has separate
page, text, work, and storage limits. The 256 MiB accounted storage limit is
a sample setting. The measurements exercise one connection at a time, and
the sample has no application-level concurrency cap. The staged file and
response copy use bounded buffers. ASP.NET Core copies the response
asynchronously. [ASP.NET Core best practices](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/best-practices?view=aspnetcore-10.0)

## Run the package-only sample

Use the pinned SDK in [global.json](../../global.json). Set `FEED` to the
directory containing the verified
[merged alpha.3 CI packages](https://github.com/leonibr/OpenNetPDF/actions/runs/52727526375).
The archive comes from milestone 2 commit `31a0ff3` and is identified
by the package lock and the SHA-256 below. Retain a copy of the
`OpenNetPdf.0.1.0-alpha.3.nupkg` archive and its manifest in your local
package feed for replay after CI artifact expiry. Restore into an isolated
cache.

```text
f7ef2ff0fc43323f99ef41b42b4a053fca9ec6ba0e3ab017d65afd6a010b4f97  OpenNetPdf.0.1.0-alpha.3.nupkg
```

The separate DatabaseReports tool creates the synthetic
database and independently verifies the output. The sample does not
reference that project's assemblies.

```sh
sample=samples/OpenNetPdf.Samples.SqliteReports
fixtures=tests/integration/DatabaseReports
out="$PWD/artifacts/milestone-3/package-sample"
mkdir -p "$out"
(cd "$FEED" && sha256sum -c SHA256SUMS)
dotnet restore "$sample" --locked-mode --source "$FEED" \
  --source https://api.nuget.org/v3/index.json --packages "$out/cache"
dotnet build "$sample" -c Release --no-restore
dotnet build "$fixtures" -c Release -p:RestoreLockedMode=true
# Run once in a worktree without artifacts/database/reports.db.
dotnet "$fixtures/bin/Release/net10.0/DatabaseReports.dll" seed
```

Use the checked-in [ABeeZee font](../../tests/fixtures/I11/ABeeZee-Regular.ttf)
under the [Open Font License](../../tests/fixtures/I11/OFL.txt). Start the
server on loopback:

```sh
ASPNETCORE_URLS=http://127.0.0.1:5086 \
  dotnet "$sample/bin/Release/net10.0/OpenNetPdf.Samples.SqliteReports.dll" \
  artifacts/database/reports.db tests/fixtures/I11/ABeeZee-Regular.ttf "$out/staging"
```

Open `http://127.0.0.1:5086/report/single` or
`http://127.0.0.1:5086/report/rows` to download `inventory.pdf`.

## Check the routes

The check starts its own loopback server on an ephemeral port. It verifies
HTTP headers, the PDF signature, byte count and matching SHA-256, then runs
the independent verifier for page count, headers, footers and row order. It
disconnects another client mid-copy and waits for deletion of the staged
file. Run in a new output directory for each check.

```sh
python3 "$sample/check.py" "$sample/bin/Release/net10.0/OpenNetPdf.Samples.SqliteReports.dll" \
  artifacts/database/reports.db tests/fixtures/I11/ABeeZee-Regular.ttf \
  "$fixtures/bin/Release/net10.0/DatabaseReports.dll" "$out/http-check"
```

## Compare input buffering and output destinations

On Linux with procfs and Python 3.10+, use the same database, font, package
build and verifier as above. Pick four available logical CPUs for the client
and server together. Run from the repository root with a new output path.

```sh
DOTNET_PROCESSOR_COUNT=4 taskset -c 20-23 python3 -B "$sample/compare.py" \
  "$sample/bin/Release/net10.0/OpenNetPdf.Samples.SqliteReports.dll" \
  artifacts/database/reports.db tests/fixtures/I11/ABeeZee-Regular.ttf \
  "$fixtures/bin/Release/net10.0/DatabaseReports.dll" "$out/matched-2"
```

The runner supplies an optional fourth server argument. Each mode uses
the same parser, page template, font and public `SaveAsync` call.

| Mode | SQLite input | HTTP output |
| --- | --- | --- |
| `buffered` | Retain all raw fields in order before parsing | Completed temporary file with content length |
| `staged` (default) | Parse each BLOB in chunks | Same completed file and response copy |
| `direct` | Same incremental reads | Save to the response body with HTTP/1.1 chunked transfer |

Staging allows a save failure to return an HTTP error before any PDF
bytes leave the server. Choose direct output only when consumers can
discard incomplete downloads. It removes the server file and can begin
transmission during serialization. Both paths finish reading the database
and retain the authored pages before the first write.

The runner rotates mode order over three rounds per shape. Each of the
18 requests uses a fresh worker and one loopback connection. Every download
must match the archived fixture's 14,067,801 bytes and SHA-256, headers and
framing. PdfPig checks the final identical copy for each shape separately.
Use the per-request values in `results.jsonl` to compare medians and ranges.

- `firstBodyMs` and `downloadMs` measure from the client request including
  connection setup through the first actual body byte and completed download.
  The latter includes client SHA-256 and file writes. Both exclude server
  startup and offline verification. Browser timing is a separate
  [DatabaseReports experiment](../../tests/integration/DatabaseReports/README.md).
- `allocated` counts managed bytes across server threads during the route
  handler, including concurrent runtime work. `rssGrowth` is Linux process
  high-water RSS (`VmHWM`) after the request minus idle `VmRSS` just before
  it, in bytes. The high-water mark includes startup and JIT. These values
  exclude the client and verifier. A single page count cannot establish
  constant memory as reports grow.

Additional workers exercise failures outside the timed series. The runner
disconnects while the database descriptor is open and after the first body byte on the
rows route for each mode. It checks request cancellation, open database
descriptors and the staging directory while the server is still running.
On the single-field route, `staged-limit` and `direct-limit` lower the save
budget to 8 MiB. A staged failure must return an empty 500. A direct failure
must interrupt an already started 200 response before chunked completion.
Logs for these expected failures remain alongside the measurements.
