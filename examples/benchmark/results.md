# OpenNetPDF performance

OpenNetPDF 0.1.0-alpha.1 · .NET 10.0.14 · Linux x64

## Summary

### Shipped NuGet package

Provisional page geometry took 0.266 ms for the vector PDF and 0.527 ms for the image PDF. Content validation is deferred.

Full open took 7.811 ms (vector) and 39.997 ms (image). OpenNetPDF ranked 8 of 8 on vector opens and 8 of 8 on image opens. Vector creation ranked 5 of 7.

### Streaming experiments

Two-page Native AOT streaming led both scenarios at 73.61 / 66.67 ms from click to save.

At 1,000 pages, Native AOT streaming led both scenarios at 143.57 / 140.66 ms from click to save. The managed writer produced 672,967 / 672,967 B PDFs.

For an existing 500 MB PDF, direct SQLite delivery reduced managed allocation from 7,306,328 B to 446,040 B (94% lower) with similar save time.

Paired values show one HTML field first and ordered rows second.

These archived runs cover complete applications with different parsers, font choices and hosts. The specialized streaming writer and Native AOT host are outside the release packages.

Rows follow median time from lowest to highest. Equal values share rank within each column.

Readers defer different amounts of validation. OpenNetPDF uses full open. Managed allocation excludes native heaps, including PDFium’s native work. These small documents do not predict performance on large reports.

Each adapter runs in its own process on one logical CPU. Compact opens and creation use 5 warmups and 31 timed calls. Image opens use 2 warmups and 7 timed calls. The shared host can affect small differences.

CPU Intel(R) Xeon(R) CPU E5-2698 v4 @ 2.20GHz · SDK 10.0.401 · 2026-12-28

## Open a vector PDF

Open the two-page output from OpenNetPDF and read its page count.

Fastest median time: Docnet / PDFium at 0.092 ms.

| Library | Version | Median · ms | Managed · B |
|---|---|---:|---:|
| Docnet / PDFium | 2.6.0 | 0.092 | 216 |
| PDFsharp | 6.2.4 | 0.278 | 39,432 |
| PdfPig | 0.1.16 | 0.297 | 50,424 |
| iText | 9.8.2 | 0.604 | 29,776 |
| GemBox.Pdf | 2026.12.103 | 0.821 | 887,376 |
| Spire.PDF | 12.12.17 | 1.092 | 513,640 |
| Aspose.PDF.Drawing | 26.12.0 | 4.200 | 2,255,344 |
| OpenNetPDF | 0.1.0-alpha.1 | 7.811 | 69,432 |

Readers defer different amounts of validation. OpenNetPDF uses full open. Managed allocation excludes native heaps, including PDFium’s native work. These small documents do not predict performance on large reports.

## Open an image PDF

Read the page count of a two-page image fixture. No page rendering is timed.

Fastest median time: Docnet / PDFium at 0.102 ms.

| Library | Version | Median · ms | Managed · B |
|---|---|---:|---:|
| Docnet / PDFium | 2.6.0 | 0.102 | 216 |
| PdfPig | 0.1.16 | 0.399 | 52,024 |
| PDFsharp | 6.2.4 | 0.424 | 51,808 |
| iText | 9.8.2 | 0.710 | 32,088 |
| GemBox.Pdf | 2026.12.103 | 1.042 | 890,416 |
| Spire.PDF | 12.12.17 | 1.350 | 697,520 |
| Aspose.PDF.Drawing | 26.12.0 | 4.410 | 2,258,816 |
| OpenNetPDF | 0.1.0-alpha.1 | 39.997 | 142,872 |

Readers defer different amounts of validation. OpenNetPDF uses full open. Managed allocation excludes native heaps, including PDFium’s native work. These small documents do not predict performance on large reports.

## Create a vector PDF

Write two US Letter pages to memory. Each contains 100 outlined rectangles.

Fastest median time: PdfPig at 0.931 ms.

| Library | Version | Median · ms | Managed · B | PDF · B |
|---|---|---:|---:|---:|
| PdfPig | 0.1.16 | 0.931 | 66,792 | 1,826 |
| PDFsharp | 6.2.4 | 1.143 | 161,168 | 3,323 |
| iText | 9.8.2 | 1.864 | 596,864 | 1,706 |
| GemBox.Pdf | 2026.12.103 | 2.579 | 1,096,224 | 1,476 |
| OpenNetPDF | 0.1.0-alpha.1 | 7.219 | 893,000 | 9,277 |
| Spire.PDF | 12.12.17 | 8.534 | 4,034,288 | 2,587 |
| Aspose.PDF.Drawing | 26.12.0 | 87.602 | 3,332,848 | 30,656 |

PdfPig independently checks two pages and 100 subpaths per page on a warmup output. Writer defaults, metadata and evaluation marks affect size. PDFium participated only in reading.

## OpenNetPDF · Deferred validation

Preview reads the page tree and geometry. Content errors can surface later. Preview + validate includes the initial preview and a full second pass on the same stream.

| Input | Workflow | Median · ms | Managed · B |
| --- | --- | ---: | ---: |
| Vector | Full open | 7.811 | 69,432 |
| Vector | Preview | 0.266 | 17,928 |
| Vector | Preview + validate | 8.313 | 85,296 |
| Image | Full open | 39.997 | 142,872 |
| Image | Preview | 0.527 | 19,952 |
| Image | Preview + validate | 32.892 | 160,760 |

Use preview for page counts and layout. Open directly when you already need a full document. Each row is an independent measurement.

## Archived experiment · SQLite to browser · Two pages

One HTML field / ordered rows. Two pages put all participating writers on the same report size, including free-mode GemBox.

| Implementation | Click to save · ms | Launch to save · ms | Managed · B | RSS gain · MiB | PDF · B |
| --- | --- | --- | --- | --- | --- |
| OpenNetPDF streaming AOT | 73.61 / 66.67 | 131.51 / 130.23 | 33,976 / 33,976 | 0.32 / 0.19 | 28,881 / 28,881 |
| OpenNetPDF streaming JIT | 104.46 / 98.83 | 681.62 / 727.28 | 34,520 / 37,168 | 0.75 / 0.76 | 28,881 / 28,881 |
| OpenNetPDF managed writer | 432.74 / 557.23 | 953.69 / 998.07 | 1,637,680 / 1,633,664 | 15.09 / 15.12 | 28,881 / 28,881 |
| PDFsharp | 445.75 / 443.62 | 883.89 / 864.73 | 1,640,664 / 1,630,784 | 27.40 / 27.58 | 12,569 / 12,569 |
| iText | 647.16 / 652.80 | 1,068.25 / 1,074.11 | 7,785,288 / 7,725,432 | 43.24 / 43.03 | 2,469 / 2,469 |
| Spire | 678.13 / 647.97 | 1,099.53 / 1,056.00 | 23,027,464 / 23,014,992 | 58.70 / 58.59 | 3,369 / 3,371 |
| OpenNetPDF original builder | 680.53 / 560.63 | 1,160.31 / 998.05 | 1,206,344 / 1,190,328 | 31.57 / 31.54 | 77,390 / 77,390 |
| iText embedded ABeeZee | 691.19 / 705.21 | 1,118.45 / 1,169.73 | 7,336,032 / 7,328,616 | 45.68 / 45.77 | 10,664 / 10,664 |
| PdfPig | 990.89 / 938.38 | 1,403.56 / 1,349.62 | 43,665,832 / 43,652,864 | 58.16 / 58.53 | 3,351 / 3,351 |
| GemBox | 1,455.49 / 1,431.27 | 1,865.91 / 1,855.92 | 19,548,856 / 19,560,920 | 61.88 / 61.89 | 15,126 / 15,126 |
| Aspose | 2,756.99 / 2,609.36 | 3,164.41 / 3,114.65 | 36,550,448 / 36,556,376 | 133.14 / 133.16 | 31,429 / 31,429 |

Paired values show one HTML field first and ordered rows second. Highlighted click times are lowest in both scenarios. Three verified saves per scenario. Managed bytes measure the handler. RSS growth is the increase in server resident memory. Fonts, trial marks and compression affect output sizes.

These archived runs cover complete applications with different parsers, font choices and hosts. The specialized streaming writer and Native AOT host are outside the release packages.

## Archived experiment · SQLite to browser · 1,000 pages

One HTML field / 500 ordered rows. The large report contains 40,000 records. Only implementations that completed this workload appear here.

| Implementation | Click to save · ms | Launch to save · ms | Managed · B | RSS gain · MiB | PDF · B |
| --- | --- | --- | --- | --- | --- |
| OpenNetPDF streaming AOT | 143.57 / 140.66 | 200.64 / 198.38 | 35,664 / 33,984 | 0.20 / 0.25 | 672,967 / 672,967 |
| OpenNetPDF streaming JIT | 235.77 / 240.41 | 798.20 / 827.34 | 34,504 / 34,544 | 3.62 / 4.24 | 672,967 / 672,967 |
| OpenNetPDF managed writer | 965.11 / 972.19 | 1,459.46 / 1,407.94 | 62,239,288 / 62,261,224 | 74.01 / 44.19 | 672,967 / 672,967 |
| iText | 2,250.73 / 2,143.70 | 2,682.95 / 2,547.49 | 385,639,080 / 381,710,080 | 113.98 / 71.88 | 900,559 / 900,559 |
| OpenNetPDF original builder | 2,429.74 / 2,342.87 | 2,871.41 / 2,756.70 | 113,511,512 / 110,075,776 | 133.26 / 84.71 | 14,067,801 / 14,067,801 |
| iText embedded ABeeZee | 2,565.75 / 2,021.20 | 3,001.04 / 2,441.80 | 385,167,992 / 381,374,128 | 118.43 / 78.41 | 908,761 / 908,761 |
| PDFsharp | 2,668.38 / 2,381.61 | 3,141.93 / 2,905.22 | 238,230,456 / 229,194,008 | 105.41 / 68.91 | 870,835 / 870,835 |
| PdfPig | 10,182.47 / 9,379.03 | 10,837.95 / 9,795.50 | 4,021,804,728 / 4,012,301,376 | 168.34 / 135.58 | 1,589,278 / 1,589,278 |

Paired values show one HTML field first and ordered rows second. Highlighted click times are lowest in both scenarios. Three verified saves per scenario. Managed bytes measure the handler. RSS growth is the increase in server resident memory. Fonts, trial marks and compression affect output sizes.

These archived runs cover complete applications with different parsers, font choices and hosts. The specialized streaming writer and Native AOT host are outside the release packages.

## Archived experiment · Deliver an existing 500 MB PDF

Same SQLite BLOB and SHA-256. This transport test uses three downloads per path. The server reads an existing PDF and sends it to Chromium.

| Transport | Save ms | Managed B | RSS growth MiB |
| --- | --- | --- | --- |
| framework | 2,460.90 | 7,306,328 | 8.31 |
| direct | 2,468.22 | 446,040 | 1.68 |

The download test measures HTTP transport. It does not run a PDF writer.

SQLite browser sample transport.

Archived source SHA-256: `f49fb4742724da372c6ff4abae397f12f668d83f7a416136d8ac70c3c54e609b` (`combined/results.md`).

## SHA-256

~~~
4eda7d4b7b8b26b8caa2b751711f4f7bb224e3535d8a13accaeaf2098de91cf8  OpenNetPdf.0.1.0-alpha.1.nupkg
3c7a1e5642f0a7fd2f2bb03bbca174ba35e162d0de57880658561401b60e486c  artifacts/preview-benchmark/npdf-create.pdf
aa0289470de545b7dbf7876ddeb99fd8822f6a9e9c8ded6e58c465235cf67fd7  tests/fixtures/I08/mupdf-default-images.pdf
~~~
