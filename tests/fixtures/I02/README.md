# Internal I02 decoded-name fixtures

Self-authored ASCII/LF fixtures, 2026-10-10. Derived from the independently composed
I00 blank Letter syntax, not product serialization. Internal test use is authorized
by G01/I02; distribution license remains undecided. No vendor content or license grant.

| File | Syntax and expected result | Object offsets / xref | Bytes / SHA256 |
| --- | --- | --- | --- |
| escaped-type.pdf | Catalog `/T#79pe` decodes to `/Type`; one Letter page | 9/60/117 /205 | 348 /9C56F4953E36829F3F19DC3BEB49DFABD85D3BDDDC74638F3BC1BC4267814286 |
| duplicate-type-alias.pdf | `/Type` and `/T#79pe` duplicate the same decoded key; MalformedInput | 9/75/132 /220 | 363 /EC7E2423B5004835443AC87E6A2F12B6297CCD5CB4708C36CC851409161A1A4D |

Worked offsets: header9, Catalog51 or66, Pages57, Page88; xref89 and trailer34.
Catalog escape adds2 bytes; duplicate alias adds17. Exact dictionary lines and
startxref pins appear in bounded ticket.
Each file has no BOM/CR and ends with LF after %%EOF. Standard xref entries retain
20-byte widths and declare the listed offsets. Standalone Python verified actual
object/xref positions, sizes and SHA256 against those prior independent literals.

ISO32000-1:2008 7.3.5/7.3.7 establish decoded byte-name equality and unique dictionary
keys; source edition is pinned in I02-00 specification evidence. PdfPig0.1.14 independently
accepts the valid file as one page with box(0,0,612,792). No external validator rejection
claim for the deliberate duplicate; expected rejection comes from the contract/spec.

## I02-02c syntax/layout fixtures

Nine further self-authored internal variants are specified byte-for-byte in
I02-02c ticket, including hashes,
object/xref positions, selected line endings and exact dictionary/token spellings.
Three legal layouts combine LF/CR/CRLF, comments, space/tab/form-feed/NUL separators
and reordered keys. The fourth legal fixture has box(-0.5,0.25,612,792) spelled
`[-.5 +.25 612. 792.0]`. Five deliberately malformed variants contain dot-only,
double-dot, omitted array/dictionary closing token or signed64-bit Count overflow.
Offsets are recalculated independently so malformed syntax is not stale-xref damage.

Materialized one case at a time, each file's prior length/position/hash pin was verified
by standalone ASCII arithmetic before its public test ran. Classic entries remain20
bytes: CRLF status directly precedes CRLF; LF/CR have an extra trailing space.
Raw page-dictionary numeric tokens from PdfPig independently confirm all four legal
source boxes. Its display MediaBox origin differs on decimal-forms; no display-box
equality or PdfPig defect is claimed. No external malformed rejection oracle used.
The same internal-only authorization and undecided distribution license apply.

## I02-02d name/quota fixtures

I02-02d ticket pins four additional
literal ASCII/LF assets, sizes, object/xref positions and SHA256 before creation.
invalid-name-hex and decoded-name-zero replace the required catalog name with
`/T#GGype` and `/T#00ype`: malformed hex/forbidden decoded zero. token-thirteen uses
exact13-byte `0000000000612` as MediaBox right coordinate. leaf-five-entries adds
allowed `/Rotate 0` for five leaf keys. Original I00 remains unchanged for depth2
containers. Other tokens/containers stay below the respective tested boundaries.

Standalone fixture arithmetic verified all four against prior pins; no product
serialization used. Valid quota controls independently match PdfPig's raw box
(0,0,612,792). Boundary refusals follow public options: token13/12, depth2/1,
collection5/4; external readers are not rejection oracles. No new licensing grant.

## I02-03a classic-index fixtures

I02-03a ticket pins sparse383-byte
control: identities1/2,7/3,11/4 at byte9/58/116; xref205; separate subsections0–1/7/11/31;
free0 generation65535 links31, free31 generation1 links0; highest declared free31
requires Size32. PdfPig independently confirms one page/raw box(0,0,612,792).
Free first fields are next-free object numbers; in-use first fields are byte offsets.

Eight new single-logical-defect variants and unchanged I00 wrong-startxref supply
nine malformed public cases. Byte pins and exact mutations are in ticket, checked
against independent prior hashes before each test. Deleted Pages maintains coherent
free chain0→7→31→0, incremented deletion generation4, and unchanged stale body7/3.
Negative/end startxref cases preserve correct actual table; unsafe source requests
are prohibited independently of error diagnostics. No recovery/rejection oracle.
All internal-only permissions and undecided distribution license remain unchanged.

## I02-03b table/final-boundary fixtures

I02-03b ticket independently pins
nine further malformed variants and unchanged I00 truncated-trailer reuse. Defects:
overlapping subsection, signed64-bit range overflow, TAB in mandatory classic-space
field, incomplete subsection, Size31/33 versus highest-free31, missing Root, missing
required Pages dictionary/endobj, missing final EOF. Each fixture's prior SHA256/
length matched before its public test. Unrelated bytes/positions were preserved;
required-body omission explicitly reoffsets leaf106/xref195. Static fixture arithmetic
never calls Core. No tolerant-reader rejection oracle or new licensing grant.

## I02-04a graph/geometry fixtures

I02-04a ticket pins eight new
independent ASCII/LF variants: missing/wrong Parent, Count/Kids contradictions,
root-as-own-Kid, wrong leaf Type, zero-width box and positive box beyond14400.
Each prior length/offset/SHA256 pin matched before its public case. Direct empty
Resources and unaffected identities/generations stay within approved initial subset.
Accepted I00 positive Parent backreference evidence is reused without duplicate fixture.
Classification assertions follow the current reviewed handoff, not universal rectangle
validity claims. PdfPig raw tokens independently confirm out-of-subset box(0,0,14401,792).
No tolerant-reader malformed rejection oracle or distribution-license grant.

The reviewed geometry refusal correction
adds independently authored `reversed-box.pdf`, literal MediaBox[612 0 0 792],
objects9/58/115,xref203,length346,SHA256
51FF9046FE42BDAC32E266708B8EE448E7093D1DDAD02DBA86635A658669B7D1.
Its pin matched before the public case. Equal/reversed finite boxes are refused as
UnsupportedFeature by this subset, without normalization; original zero-width
Malformed characterization is historical. PDF7.9.5 supplies the opposite-corner
ordering proof, not a universal zero-area validity claim. The same internal-only
fixture permission and undecided distribution license apply to this ninth asset.

## I02-04b unsupported declaration fixtures

Ticket pins eight independently
authored ASCII/LF layouts, offsets/lengths and hashes: zero-length Contents stream,
indirect empty Resources, nonempty ProcSet Resources, Rotate90, inherited MediaBox,
two distinct leaves, incremental revision and xref stream. No Core writer/parser
produced their bytes or expectations. Each prior pin matched before materialization.
PdfPig0.1.14 independently reads the scoped page count and literal Letter geometry;
inherited geometry uses its public inherited MediaBox because raw leaf dictionary
intentionally lacks that key. This is bounded corroboration, not full conformance.

`generate-encrypted-fixture.py` constructs only a fresh fixed document through the
reviewed pypdf6.10.0 public writer APIs. Actual owned subprocess completed within its
30-second timeout; output772bytes, below64KiB. `encrypted-rc4.pdf` SHA256:
76F9418EA752BFFD2EC27D3470EE579CF87D833AE51224E72D583800F1D861EF.
No imported PDFs, installation, private mutation or post-generation byte edits.
Public passwords fixture-user/fixture-owner are fixed internal test literals, not
credentials. Legacy RC4 is a refusal asset, not a product encryption choice.
Generator fresh runs are not promised byte-identical; retained output is hash-pinned.

That first raw output is retained as `encrypted-rc4-raw.pdf`. The subsequently
reviewed permission-spelling correction
canonicalizes only bytes253..262 of object5 from unsigned decimal to `-4` plus eight
spaces. All other bytes, length772, object/index offsets and permission bits remain
identical. Canonical `encrypted-rc4.pdf` SHA256:
A50BBC30E0080AD4AF3DEA5D623036521E5C5A1C791A61D6B74438C002594FC8.
Fresh generator produces raw spelling, so regeneration requires the same reviewed
separate correction; it is not an automatic accepted-fixture refresh workflow.

Actual field inventory/tool provenance and specification caveats are in the
worker receipt. PdfPig
independently decrypts one Letter page; pypdf decrypt is separately labeled self-check.
Trailer ID and Encrypt preclude an Encrypt-only claim; corrected P spelling does
not establish complete-format validity. The exact permitted same-width preparation
change is recorded openly, not used to manufacture production branch coverage.
All nine assets are authorized internal evidence only; distribution/product license
undecided. Tool BSD-3-Clause license does not select fixture redistribution terms.
