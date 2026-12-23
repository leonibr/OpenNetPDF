# Selected OpenType fonts and collection faces

Implemented against the I27 contract; **verification deferred**.
The shared web route is `/features/PDF-013/opentype`, alongside the existing TrueType samples.
`OpenTypeFontSample.cs` uses only the settled public registration, drawing, stamp, optional paragraph,
Save/Open, text extraction and page-import boundaries. There is no native font execution or rasterization.

Choose `cff-regular` or `cff-bold` for unchanged standalone Source Sans 3 OTF candidates;
`glyf-regular`/`glyf-italic` explicitly select collection face 0/1, with `glyf-v2` and
`glyf-shared` exercising container alternatives. `cff-collection-regular` and
`cff-collection-bold` select CFF faces; `cff-shared` requests an exact shared table.
`bounds`, `rights`, `dsig`, `repertoire` and `cff-subset` expose fixed refusal recipes.
Set `asynchronous=false` for sync, `subset=true` for eligible glyf Subset, and
`download=true` for a bounded detached PDF instead of JSON. Unexpected faults propagate;
only named preset error classes become safe 422 responses, without paths or raw font diagnostics.

Each ordinary recipe registers a selected face, closes its registration source,
then draws it twice through the same handle,
adds a text stamp and an optional Layout paragraph, saves twice, opens/extracts,
imports `[0,1,0]`, disposes the reader, saves and opens the combined document, extracts,
then imports all three pages into a final owner and saves. A typed incremental
rotation revision follows, with a final reopen, version facts and text extraction;
the downloadable PDF contains this appended revision. Repeated-use structure is
an authored recipe, not a measured resource-count, equivalence or interoperability claim.
No glyph IDs or font graphs are exposed through public diagnostics.

## Input profile facts

Input-only metadata inspection of the exact official Source Sans **3.052R** Regular/Bold
files found unitsPerEm=1000, OS/2 version3 and fsType0, post version3, 2478 glyphs,
and **numberOfHMetrics=2477**. The Architect resolved this as standard hmtx trailing-lsb
layout: the final GID uses the last long advance with its own signed bearing. Both
include an eight-byte empty DSIG header; fixture derivatives may remove only that
inspected version1/zero-signature/zero-flags table. Standalone originals remain unchanged.
Input-only CFF/cmap inspection found H at GID9 with a direct local-subroutine call in
both faces; Regular has738 global/648 local subroutines, Bold826/727. The displayed
non-space phrase is `Hamburgefonts 0123 !?`, containing that actual subroutine-dependent
program. This syntactic source fact does not establish product interpreter admission,
all-glyph width agreement or rendering. No request repairs fonts or falls back to glyf.

CFF authoring is horizontal U+0020–U+007E, Full only, Type1 with one-byte codes,
explicit Differences/ToUnicode and FontFile3 OpenType, minimum PDF1.6. Glyf collections
reconstruct a selected standalone face and use existing CIDFontType2/FontFile2 and
eligible Subset behavior. Font rights remain per-face; copyright licensing and OS/2
embedding rights are separate requirements. No automatic shaping/kerning/bidi/CJK,
fallback, variable/CFF2/CID-keyed CFF, WOFF/WOFF2 or color/SVG support is implied.

## Ownership and limits

Fixed assets are embedded resources; font-source acquisition and fixture assembly are
preparation, not a claim that they are asynchronous product IO. Async recipes await
registration, Save, Open, text extraction, imports and reader cleanup. Caller-owned
streams stay open under explicit LeaveOpen until their caller-owned scopes end.
The font registration source closes before drawing, layout or serialization; the
returned font must own its selected program independently. This is a consumer
recipe for the lifetime contract, not executed proof that it holds.
Outputs use fixed 1 MiB slabs, final response copying is bounded, and at most eight
pages are permitted. Per-font input/reconstruction cap is 512 KiB, collection cap
1 MiB/two faces, glyph cap4096, table cap32, CFF INDEX cap8192, glyph-name cap127,
and per-glyph step cap1,000,000. Builder/reader owners allow64 MiB logical storage,
100M operation work/500M lifetime work and30s deadlines; the complete recipe has180s
linked cancellation and honors RequestAborted. Optional Layout has separate1 MiB
logical storage/1M work/20s caps. Sample buffer planning allowance16 MiB accounts for
fixed assets, collection preparation, four overlapping output slabs and detached copy;
owner graphs/decoder/interpreter allocations are separately capped. These are logical
planning envelopes, not measured CPU/allocation/peak/native-process guarantees.

The CFF path validates every glyph program. Reader font loading and eager import
can repeat that validation under their own operation and lifetime budgets; no
hidden shared validation cache is assumed. Repeated public consumer steps may
therefore exhaust a finite sample work/deadline limit. Neither the licensed asset
metadata nor these authored recipes prove successful font admission or measured
registration/import cost. Keep work, allocation and repeated-use measurements in
the deferred evidence rather than treating logical caps as performance results.

Deferred evidence includes independent all-glyph/GID/Unicode/width/subroutine oracles; malformed INDEX,
DICT, mask, arithmetic, bounds and cycles; source faults, cancellation and rollback;
face-sensitive rights/sharing/DSIG and all sync/async Save/read/import/reimport,
stamp/layout/revision consumers; HTTP, trusted-positive rendering and performance.
No tests, build, product output validation, browser, renderer, benchmark or hash checks ran.
