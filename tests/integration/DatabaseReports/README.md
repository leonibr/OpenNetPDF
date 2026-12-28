# SQLite report generation baseline

For the combined limited-edition and full-size runs see the [matched comparison](../DocumentComparison/README.md).

This isolated experiment compares two inputs to the same 1,000-page report.
Each case reads 40,000 paragraphs of synthetic HTML from SQLite. One uses a
single 3,240,000-character field. The other uses 500 ordered rows of 6,480
characters, each spanning two pages. Each page has a header and a numbered
footer. The input fits a simple 40-line template. AngleSharp parses the HTML
and the same layout code supplies text to each writer. This measures paragraph
layout and writing, excluding arbitrary HTML and CSS rendering.

A fresh Kestrel worker serves each request to local Chromium. The reader
materializes one field and its DOM at a time. SQLite's provider can execute
database operations synchronously. Cancellation is checked between pages.
The output goes to a delete-on-close file and then through an asynchronous
copy to the HTTP response. A writer can still retain all pages, and the
PdfPig adapter builds a byte array. This baseline has no overlap between
database reads and HTTP body writes. It makes no bounded-memory guarantee.

## Reproduction

Use the pinned SDK, Node with npm, Python 3 and Linux procfs. Run from the
repository root with a fresh ignored artifacts/database directory. The seed
command creates the tables once. Results append to results.jsonl and the PDF
files from the latest run remain available for inspection.

```sh
p=tests/integration/DatabaseReports
dotnet build "$p" -c Release -p:RestoreLockedMode=true
npm ci --prefix "$p"
"$p/node_modules/.bin/playwright" install chromium
dotnet "$p/bin/Release/net10.0/DatabaseReports.dll" seed
export DOTNET_PROCESSOR_COUNT=4
node "$p/browser-test.mjs"
for run in 2 3; do
    node "$p/browser-test.mjs" opennetpdf itext pdfsharp pdfpig
done
python3 "$p/report.py" > artifacts/database/results.md
```

The harness checks the filename, content type and file size, then uses PdfPig
in a separate process to check page count and expected text in order after
removing whitespace. It records individual errors so one evaluation limit
doesn't discard the other measurements. Check the number of successful runs
in the summary. The Docnet/PDFium adapter from the opening benchmark is
read-only. Trial and free editions can reject long documents. Third-party
packages are confined to this experiment and use their respective licenses.

The browser download event approximates time to first byte. The first layout
time covers submission of a page to the PDF writer. Data on the wire begins
only after the temporary file is ready. Managed allocations cover all server
threads during the request. RSS is sampled every 10 ms above the idle server
and excludes Chromium and verification. Shared host load, JIT, font selection
and compression influence the results.

## Experimental streaming path

The `stream` adapter selects row identifiers in order. A read-only
`SqliteBlob` reads the existing TEXT field in chunks of up to 8 KiB. SQLite
performs each native chunk read synchronously. The parser keeps one paragraph
of up to 256 bytes including its tags. It accepts consecutive lowercase
`<p>...</p>` elements containing nonempty printable ASCII with no nested
markup or HTML entities. Each paragraph is one line in the fixed layout.
It does not wrap long lines. The synthetic report uses 40 lines per page,
a header and a numbered footer. Row boundaries may cross page boundaries.

The project reference enables `DatabaseReportExperiment` in a separate
non-packable build of Core. The internal `PdfDocumentBuilder.ForwardText`
uses the library's TrueType font admission, font object serializer, work
accounting, offset and trailer formatting. A validated static catalog and
font prefix is prepared once before the web host accepts connections.
Requests keep a 128 KiB output buffer and an offset array bounded by the
10,000-page limit. The writer emits each page before reading the next.
The page tree and cross-reference table are written last. There is no
intermediate PDF file on the server. The browser saves its own download.

An error after output begins aborts the response. A partially transferred
document must be discarded. The response has no precomputed content length.
The caller owns the output stream. A canceled client stops the writer and
releases the statement, blob and database connection.

Run after the buffered baseline above from the repository root. Use a fresh
stream.jsonl for a new series. The Python checks require the saved baseline
files and use the standard library. Offline validation can hold the downloaded
files in memory and is outside the server measurements.

```sh
export DOTNET_PROCESSOR_COUNT=4
p=tests/integration/DatabaseReports
for i in 1 2 3; do
    node "$p/browser-test.mjs" stream >"artifacts/database/forward-$i.log" 2>&1
done
node "$p/probe.mjs"
python3 "$p/slow-client.py"
python3 "$p/boundaries.py"
python3 "$p/stream-results.py" >artifacts/database/stream-results.md
```

The probe pauses the server after its first completed page and uses a
separate browser request to acknowledge receipt. This gate exists only in
probe mode. The slow-client check runs without it and stalls the TCP receive
window. Boundary checks cover split paragraphs, page breaks within and
between rows, an incomplete final page and invalid input. The summary verifies
cross-reference offsets and compares all text commands with the original
OpenNetPDF output. It checks the median limits of 250 ms to download start,
21 MiB managed allocations and 27 MiB or 17 MiB server RSS increase.

### Retained candidates

The matched workload uses `stream-managed` for the managed DEFLATE writer
with the shared ABeeZee template and one reusable SQLite buffer. The
`stream-aot` option selects its separately published Native AOT host.
`managed-file` runs the writer through the same buffered parser and HTTP copy
as third-party writers, including font preparation inside each request.
These adapters accept the fixed paragraph fixture. Arbitrary HTML, CSS and
general-purpose document authoring remain outside this comparison.

See [the combined comparison](../DocumentComparison/README.md) for the
two-page GemBox fixture and larger matched trials. The [cold start
harness](../DatabaseReports.ColdStart/README.md) measures process launch
through save separately.

## Ranked comparison PDF

After the complete [matched comparison](../DocumentComparison/README.md)
including the PDFsharp excerpt and SQLite transport, run from the repository
root with the same Playwright installation.

```sh
node tests/integration/DatabaseReports/comparison.mjs
```

Append the optional path to the native package lab
results.md to include its separate comparison. The generator reads
artifacts/combined/results.md and writes artifacts/combined/comparison.pdf.
Each table sorts by its first metric. Rank uses the displayed precision and
counts strictly lower results in that column. Missing and rejected cells
have no rank. Browser checks verify the displayed ranks, highlights and
page bounds before printing.
