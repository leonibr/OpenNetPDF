# Permanent literal text redaction

Status: **integration pending — verification deferred**. I63-02 adds literal text
selection to the shared redaction operation. The same-Web page is
`/redaction/text`, with **14 journeys and 21 controls**. No source/font generation,
redaction, Save, extraction, reopening, HTTP request or automated check was run
during implementation. Parent integration must promote this status only after
the actual Core/package slice is connected.

```csharp
var report = await PdfRedactor.RedactAsync(source, destination,
    new PdfRedactionOptions
    {
        TextMatches = ["approved exact literal"],
        AsyncScratchFactory = ownedAsyncScratchFactory,
        LeaveOpen = true,
        Deadline = TimeSpan.FromSeconds(30),
        Limits = new PdfRedactionLimits
        {
            MaxRequests = 4, MaxTextCodeUnits = 8192, MaxGlyphs = 4096,
            MaxFontBytes = 262144, MaxOutputBytes = 131072,
            MaxScratchBytes = 131072, MaxWork = 100000000,
            MaxAccountedStorageBytes = 33554432
        }
    }, cancellationToken);
```

The application supplies the bounded matching async scratch factory; synchronous
`Redact` uses `ScratchFactory`. Source ownership and destination LeaveOpen are
independent. Redaction never disposes or edits the caller's source document.
Use the returned `RequestedTextMatches`, `MatchedTextOccurrences`,
`RemovedTextShows`, `RetiredFonts` and other bounded report facts. Reports do not
echo literal text or emit hashes of short secrets.

Each request is a nonempty strict UTF-16 ordinal literal. There is no regex,
normalization, case folding or fabricated space. Matching covers approved content
programs document-wide, including invisible content. Consecutive Tj/TJ shows can
contribute only where their logical order is proven. The complete contributing
shows retire; a prefix/suffix in the same show can therefore be overremoved.
Selected supported direct Span ActualText replacement units retire with their
associated shows. Quote operators retain needed independent positioning/state.
The operation does not hide original bytes with empty strings, clipping, Tr3,
overlays or ordinary RemoveText edits.

The sources are original binary PDF producers with explicit object numbers,
stream lengths and xrefs. They embed the repository's licensed ABeeZee regular
and italic TrueType programs, each with its own descriptor, widths and ASCII
ToUnicode stream. They do not rely on unsupported bare Base14 fonts. Declared PDF
widths are authoritative for placement; this literal-only example makes no
outline/region-geometry claim. Source font/map/program buffers and temporary
producer backing are owned and retired. The source PDF bytes remain owned by the
sample until its reader and scratch close.

The fourteen journeys cover Tj, TJ, adjacent shows, both quote operators, a match
inside a larger whole show, invisible text, direct ActualText, shared and
independently duplicated root programs, zero matches, a literal containing a
space absent from the original logical text, LeaveOpen and nonseekable source/
destination transport. Every journey invokes two independent actual redactions
on the same live source, observes that source again, closes it, then independently
opens both resulting artifacts. The shared root's selected units are removed
across its actual uses; independent duplicate programs are independently selected
by the document-wide literal. No byte equality oracle substitutes for the API.

Public GetPageText/GetPageAssets observations cover every page, using AllContent
and real font/asset inventories. JSON includes only text/glyph counts, geometry,
bounded resource identities, font type/embedding facts and occurrence transforms.
It excludes extracted text, character-code sequences, metadata byte strings,
font payloads and source-bound asset handles. These observations complement the
redactor's mandatory final typed inventory audit; they do not establish independent
security acceptance or forensic absence.

The affected font may retire only when its complete program/maps/descriptor
closure can retire. A retained use of the same font deliberately triggers
`UnsupportedFeature`, PDF-053, `I63-font-closure`. There is no substitution or
ordinary-subset fallback. Distinct public-survivor font ownership makes complete
retirement possible in the positive sources. RefuseShared observes
`I63-shared-content`; text clipping observes `I63-clip-dependency`.

The 21 controls cover those three refusals; MaxTextCodeUnits, MaxGlyphs,
MaxFontBytes, MaxRequests, MaxDecodedBytes, MaxRewrittenBytes, MaxOutputBytes,
MaxScratchBytes and MaxWork; missing/wrong-mode/nonempty scratch; empty or invalid
UTF-16/no requests; pre-cancellation; final destination prefix failure and
destination-only disposal failure. Catches require the exact Redact/RedactAsync
operation and limit or PDF-053 reason. Invalid request/mode catches require
`options`; an invalid lease requires `ScratchFactory`. Setup and unrelated errors
propagate. Pre-output refusal is not a successful partial redaction. Final I/O can
leave a prefix of an already audited candidate; complete output with
CleanupFailed is explicitly reported.

The source, each candidate output and each private scratch grant have 128 KiB
ceilings; the two genuine font resources each have a 48 KiB input ceiling. No
compressed-size assumption is required. Decode/rewrite ceilings are 512 KiB,
font accounting 256 KiB, storage 32 MiB, per-operation work 100 million and source
lifetime work 600 million. Other graph/page/program/text limits are explicit in
the sample. Each operation has a cooperative 30-second deadline, with a
180-second linked request deadline. These are bounds, not measurements.

The page reuses the released strict source/scratch/destination transports and
disposable read-only result owner. The source survives both redactions and closes
before return; async byte I/O/disposal is awaited. Downloads await response writes
before result-owned output is cleared. Only allowlisted fixed names are accepted,
with shared immediate admission/429, no queue, no-store and nosniff. There are no
uploads, arbitrary query literals, host paths or URL dispatch.

This selected clear, untagged profile does not complete broader Form/AP/tiling/
optional-content or tagged semantic closure, region text geometry, canonical
shared-font rewriting, image removal or I65 sanitization. Unsupported affected
closure refuses. Signed/encrypted origins retain their explicit refusal boundary.
Original files, caller-owned buffers, backups, prior downloads and external
storage are outside the new-artifact guarantee. A zero-match rewrite makes no
document-wide secret-absence claim. See [path redaction](path-redaction.md) for
the earlier geometry surface.
