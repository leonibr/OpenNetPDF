# Independent inheritance fixture

inheritance-three-pages.pdf is self-authored ASCII PDF1.7 syntax, independent of
the Core writer and distinct from the Core test fixture ordering. Internal sample
use only; the user has not selected a redistribution license. No external PDF
generator, dependency, uploaded document or repair was used. Mechanical stdlib
ASCII length counting supplies offsets; public Core plus pinned independent PdfPig
in the hosted sample test corroborate the literal page count and geometry.

Length631 bytes; SHA256:
`4364EEAAC73409F0F0216F146C6D6F4595903DDBEF50E6597974B24E91E03511`.

| Object | Offset | Explicit structure |
| ---: | ---: | --- |
|1|9|Catalog selects Pages2|
|2|58|Root Pages: Kids3,4; Count3; box612×792; empty Resources|
|3|162|Page Parent2, inherits root box/resources|
|4|209|Pages Parent2; Kids5,6; Count2; box300×400|
|5|310|Page Parent4, inherits middle box/root resources|
|6|357|Page Parent4, explicit box200×250/root resources|

Classic xref begins428, subsection0 7, free zero plus six generation-zero live
records. Each record20bytes. Trailer Size7/Root1 0 R; startxref428, final EOF.
Expected zero-origin boxes in traversal order are612×792,300×400,200×250.
Explicit parent backreferences and descendant counts agree. No page content,
Info, stream, revision or encryption is present. See the adjacent provenance JSON
for machine-readable bytes/hash/offsets. The fixed named resource is embedded in
the sample assembly; HTTP requests cannot select another path or document.
