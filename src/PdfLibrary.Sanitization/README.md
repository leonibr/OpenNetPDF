# PDF sanitization

PdfLibrary.Sanitization is an optional .NET 10 package layered on PdfLibrary.Core.
It performs a bounded full rewrite under explicitly selected policies. A policy only
covers documented profiles; malformed, ambiguous, unsupported, or over-budget input
fails closed with a diagnostic.

## Policy coverage

| Policy | Supported removal categories | Scope boundary |
| --- | --- | --- |
| DocumentMetadata | Info dictionary values; catalog and page-tree XMP and PieceInfo; supported XMP owners on pages, annotations, form fields, Form and Image XObjects, and ICC profiles | Other private-data owners and unrecognized owner shapes are not inferred or silently removed. |
| AttachmentsAndPortfolio | Supported EmbeddedFiles, portfolio, and associated-file owner profiles, including their validated attachment closures | The library does not extract files to paths or expose attachment contents. Aliases, ownership and closure identities are checked; unsupported relationships refuse. |
| ActionsAndScripts | Supported catalog/open actions, JavaScript name-tree entries, and action owners on pages, annotations, forms and outlines | Action and script data is treated as inert input and is never executed. Unsupported owners or structures refuse. |
| HiddenContent | Supported invisible text, hidden annotations and fields, default-off optional-content text/Form/Image resources, transparent images, and exact bounded zero-alpha/off-page vector profiles | This is a profile-based removal pass, not general visibility analysis. Unrecognized graphics states, content owners and hidden-content mechanisms refuse. |

The policies are flags and must be selected explicitly. Selecting several combines
their supported removal passes; it does not broaden any individual profile.

## Resource limits

PdfOpenOptions bounds source input bytes. Sanitization then applies these defaults;
callers can supply lower or higher positive finite limits for their workload.

| Limit | Default |
| --- | ---: |
| Pages | 4,096 |
| Objects | 100,000 |
| References | 2,000,000 |
| Nesting depth | 64 |
| Attachments | 10,000 |
| Accounted metadata bytes | 16 MiB |
| Decoded bytes | 256 MiB |
| Rewritten bytes | 256 MiB |
| Output bytes | 512 MiB |
| Scratch bytes | 1 GiB |
| Accounted storage bytes | 256 MiB |
| Work units | 200,000,000 |
| Deadline | 60 seconds |

The input-byte default is 256 MiB. Limits are enforced during parsing and rewriting;
a PDF that exceeds a limit fails with a PdfException identifying the operation and
limit. Invalid options fail as argument errors. Cancellation is honored.

## Usage

The stream overload requires PdfOpenOptions and a scratch factory matching the
sync or async call. Scratch leases are owned and disposed by the operation.

~~~csharp
var report = await PdfSanitizer.SanitizeAsync(
    source,
    destination,
    new PdfOpenOptions(),
    new PdfSanitizationOptions
    {
        Policies = PdfSanitizationPolicy.DocumentMetadata
            | PdfSanitizationPolicy.AttachmentsAndPortfolio,
        AsyncScratchFactory = hostScratchFactory,
        LeaveOpen = true
    },
    cancellationToken);
~~~

For synchronous stream calls, provide ScratchFactory. Overloads that accept an
already-open PdfDocument do not take PdfOpenOptions; the caller retains ownership
of that document. The source stream lifetime follows PdfOpenOptions. By default the
destination is disposed after a successful operation; set LeaveOpen to retain it.

A complete candidate rewrite is staged in bounded scratch storage before it is copied
to the destination. A destination I/O failure during that final copy may leave partial
output. The rewrite does not erase source files, backups, prior versions, or copied
bytes outside the library's scratch lease.

## Reports and guarantees

PdfSanitizationReport identifies selected policies and reports safe category counts,
accounted metadata bytes, output bytes, and cleanup status. Counts are emitted after
the applicable candidate audit. They do not establish complete or forensic absence
of sensitive data.

This package does not claim secure erasure, exhaustive discovery of hidden content,
PDF/UA conformance, or preservation of signatures in the rewritten document.
Unsupported or ambiguous profiles fail closed rather than being silently ignored.
See the shared Web sample at /features/PDF-054 for bounded positive journeys and
representative refusals.
