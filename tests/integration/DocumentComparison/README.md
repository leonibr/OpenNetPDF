# Combined PDF comparison

These integration projects are non-packable. Normal builds preserve strict
open behavior and exclude the experimental report writer. The separate
comparison build enables the internal writer. Both builds use the public
preview API. Use the repository SDK, Linux x64,
Python 3, Node, Chromium and the .NET 10.0.14 Native AOT toolchain.

## Database reports

Start at the repository root with fresh ignored output directories.
Seed once. The full fixture holds 40,000 paragraphs and 1,000 pages, stored
as one value or 500 rows. Smaller inputs use one value or one row per page.
The input text is identical between both storage layouts.

```sh
export DOTNET_PROCESSOR_COUNT=4
p=tests/integration/DatabaseReports
out=artifacts/combined
dotnet build "$p" -c Release -p:RestoreLockedMode=true
npm ci --prefix "$p"
"$p/node_modules/.bin/playwright" install chromium
dotnet "$p/bin/Release/net10.0/DatabaseReports.dll" seed
dotnet "$p/bin/Release/net10.0/DatabaseReports.dll" check-codec
dotnet publish "$p.ColdStart" -c Release -r linux-x64 -p:RestoreLockedMode=true \
  -p:PublishAot=true -p:OptimizationPreference=Speed -o "$out/aot"
bash "$p/run-matched.sh"
export COLD_HOST="$out/aot/DatabaseReports" COLD_MODE=direct
node "$p/probe.mjs" direct
python3 "$p/parallel-downloads.py" direct
python3 "$p/boundaries.py"
```

GemBox free mode participates at two pages, Aspose evaluation at two
and four, and Spire at two and twenty. The Spire configuration failed
at 21 pages in the earlier full run. These are observed working sizes.
Keep trial marks. Use the first three successful verifications per group.
The browser test checks the filename, media type, page count and ordered
content. One verification covers identical PDF hashes within a run.
Direct streaming assumes the constrained [paragraph format](../DatabaseReports/README.md).
Only the buffered pipeline is common to every writer.

## Opening and vector creation

Set BASELINE_RUNNER to the archived strict DotNetPdfBenchmark.dll built
against e0adfec and COMPACT to its 2-page create-npdf.pdf. REPORT is
the original 3-page August PDF, and LARGE is sqlite-500mb.pdf with a
500,000,000-byte total length. EXCERPT can point to a 2-page PDFsharp
import of pages 1 and 2 of August. The original reader rejected the date and
text metadata on this import. The current strict reader accepts the excerpt.
The separate 2-page image
fixture ships in this repository. Specify an available logical CPU.
All input paths and the old executable are local, with no network access
required by the timed workloads.

```sh
b=tests/integration/DocumentComparison
BENCH_CPU=79 bash "$b/run.sh"
python3 "$b/summary.py" >artifacts/combined/results.md
```

To include delivery of a previously stored 500 MB PDF, follow the
[SQLite transport instructions](../OpenNetPdf.Tests.SqliteBrowserDownload/README.md).
Use the same database and save both measurements under artifacts/combined
as framework.json and transport.json, passing framework and direct,
respectively. Rerun summary.py after both complete.

The open comparisons use warmed library calls with page count checks.
A deferred preview can succeed on a document that fails strict validation.
The vector outputs are checked independently for two pages with 100
subpaths each. Each adapter uses its own default compression and metadata.
Managed allocation counters exclude native heap usage. Chromium saves run
against a fresh local worker and include browser scheduling overhead.

## First preview package comparison

For the standalone two-page public-package run, use the [release benchmark instructions](../../../docs/benchmarks/README.md).
The package build restores the locked peer set against a local Core archive. The `npdf` adapter always uses full open. The `preview` adapter measures page count through OpenPreview. The `promote` adapter includes both preview and full validation. Each adapter runs in its own process on the same files. Only the full reader enters the cross-library tables.
