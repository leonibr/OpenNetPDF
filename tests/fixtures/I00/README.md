# I00 static syntax fixtures

Prepared 2026-10-10, implementer seat. These files are independently composed
literal ASCII examples, not output of the future library or copied vendor fixtures.
No confidential content, fonts, images, scripts or external resources occur.
Repository/product license remains undecided. No license grant or redistribution
permission is asserted by this preparation; fixture licensing requires G01 review
and distribution requires G02. The imported TDD skill's MIT license does not apply.

| File | Bytes | Intended expectation | SHA-256 |
| --- | ---: | --- | --- |
| [blank-letter.pdf](blank-letter.pdf) | 346 | Structurally valid candidate: PDF 1.7, one blank 612 by 792 point page | `7DAF58905C774F187DC00774D1BBA81282B2F1C48CA1AABBEE8AAB1E9B8D459E` |
| [wrong-startxref.pdf](wrong-startxref.pdf) | 346 | Deliberately malformed: startxref 204 points inside xref keyword; strict reader must reject without repair | `921401C0BC3DC5AAB947677B1101010CD9EA3AE920595E403C42421F192CBCF3` |
| [truncated-trailer.pdf](truncated-trailer.pdf) | 300 | Deliberately malformed: ends just after trailer newline, missing dictionary, startxref and EOF | `F8467C9609DF3A3614091793CB80F82C9FF158B6E5C367D6427E655C6394F291` |

All bytes are ASCII with LF line endings and no BOM. Preserve bytes when copying.
The valid candidate has object starts 9, 58 and 115; xref starts 203; trailer starts
292; startxref starts 326. The classic xref subsection has four 20-byte entries
including mandatory free object zero. Root 1 references Pages 2; Kids contains Page 3;
Count is 1; Resources is empty; Contents is omitted for an empty page.

Derivation: manually specified header (9 bytes), catalog object (49), pages object
(57), page object (88), giving xref offset 203. Xref keyword/subsection use 9 bytes
plus 80 entry bytes, giving trailer 292. Trailer keyword and dictionary use 34
bytes, giving startxref 326. The wrong-offset variant changes only final 203 to 204;
the truncated variant retains the first 300 bytes. Expectations originate from this
worked example and specification, not a product writer's output.

Relevant [ISO 32000-1:2008, Adobe publication](https://opensource.adobe.com/dc-acrobat-sdk-docs/standards/pdfstandards/pdf/PDF32000_2008.pdf)
sections: 7.5.2 header, 7.5.3 body, 7.5.4 cross-reference table, 7.5.5 trailer,
7.7.2 catalog and 7.7.3 page tree (Tables 29/30). Normative material is linked,
not copied into the repository. An executable ticket must pin applicable errata.

Byte/hash checks are preparation evidence only. No independent PDF reader,
validator or renderer has run. A tolerant oracle may repair malformed examples;
it is unsuitable as the strict rejection oracle. The future strict public reader
requires its own specification-based rejection tests at I02.
