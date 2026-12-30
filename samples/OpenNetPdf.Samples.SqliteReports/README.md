# Inventory reports from SQLite

This .NET 10 sample reads one synthetic inventory as a large SQLite field
or as 500 ordered rows. Both routes generate and download the same
1,000-page PDF through the public OpenNetPDF Core package. Use it to measure
how much of a report can be delivered with bounded input and transport
buffers and how much memory the document builder still needs.

The sample reads incremental SQLite BLOBs in 8 KiB chunks. It accepts only
the synthetic fixture's printable ASCII paragraphs, with a 256-byte
paragraph limit and a 3,240,000-byte input limit. SQLite reads in
Microsoft.Data.Sqlite are synchronous. The sample checks request
cancellation between bounded reads and during PDF building, saving, and
response copying. [SQLite BLOB I/O](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/blob-io) · [SQLite async limitations](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/async)

The public builder retains the authored pages. This sample completes the
PDF in a delete-on-close temporary file before starting the HTTP body.
The 32 MiB output budget applies to the file. The builder has separate
page, text, work, and storage limits. The file and destination response
copy have bounded buffers. ASP.NET Core handles the response copy
asynchronously. [ASP.NET Core best practices](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/best-practices?view=aspnetcore-10.0)

## Run the package-only sample

Use the pinned SDK in [global.json](../../global.json). Set `FEED` to the
directory containing the verified
[merged alpha.3 CI packages](https://github.com/leonibr/OpenNetPDF/actions/runs/52727526375).
The package lock identifies the exact Core archive used. Restore into an
isolated cache. The separate DatabaseReports tool creates the synthetic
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

The check records elapsed time to first body byte and to end of transfer
on loopback. Fixture verification and client hashing occur outside the
server's work. Treat this as a route check. The matched resource and
latency comparison belongs to the
[milestone experiment](../../docs/milestone-3-plan.md).
