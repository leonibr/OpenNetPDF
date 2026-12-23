# Original attachment extraction inputs

Seat: Implementer. These eight PDF 1.7 inputs are authored from literal PDF
objects and original payload bytes by `create-extraction-fixtures.py`. The script
uses only Python's standard library and writes each complete candidate through a
temporary file before replacing its destination. Running it is offline byte
authoring, not a library check or a PDF validation run.

Every file has one blank 200 × 100 page, one EmbeddedFiles key `file`, one
indirect Filespec and one embedded stream. F and UF are both `payload.bin`; both
EF entries alias that same stream. The description is `Original fixed extraction
teaching input`. Params declares CreationDate `D:20261018090000Z` and ModDate
`D:20261018093000Z`. There is no Collection, AF, external file, font or action.

| Fixture | Declared payload intent | Decoded bytes | Declared Size | Filter |
| --- | --- | ---: | ---: | --- |
| `extraction-text.pdf` | Exact UTF-8 text below, without BOM | 42 | 42 | None |
| `extraction-binary.pdf` | Each byte 00 through FF exactly once, in ascending order | 256 | 256 | None |
| `extraction-empty.pdf` | Empty embedded file | 0 | 0 | None |
| `extraction-zip.pdf` | Complete fixed ZIP described below, copied as opaque file bytes | 130 | 130 | None |
| `extraction-flate.pdf` | Same 42 UTF-8 text bytes, with product MD5 CheckSum | 42 | 42 | FlateDecode |
| `extraction-size.pdf` | Same text bytes with deliberately inconsistent Size | 42 | 43 | None |
| `extraction-checksum.pdf` | Same text bytes with deliberately wrong CheckSum | 42 | 42 | None |
| `extraction-ratio.pdf` | 4,096 uppercase ASCII A bytes | 4,096 | 4,096 | FlateDecode |

The exact text literal is `Attachment extraction — ação, 東京.\n`, where `\n`
means one LF byte, not two literal characters. There is no CR and no UTF-8 BOM.
The binary fixture includes NUL, CR, LF, DEL and all high bytes as inert payload.

The ZIP contains one ZIP_STORED member, `note.txt`, with the exact ASCII bytes
`ZIP attachment.\n` (16 bytes including one LF). Its fixed timestamp is
2026-10-18 09:00:00, creator system Unix and external mode 0100644. It has no
archive comment or extra fields. The embedded file is the complete 130-byte ZIP;
Core extraction must not unpack it or treat the member's name as an output path.

Flate inputs use the standard zlib wrapper and compression level 9. Their Length
entries describe actual authored encoded bytes; their Size entries describe the
decoded file bytes. The positive Flate CheckSum is the 16-byte MD5 of the literal
decoded text. Computing this PDF product metadata during authoring is unrelated
to workflow hashes or manifests. The checksum control contains sixteen zero
bytes instead. No checksum is present on the ratio control.

Use `MaxAttachmentCompressionRatio = 2` for the ratio refusal consumer; other
extraction consumers can use the sample's ordinary value 32. Size and checksum
controls are intended to reach MalformedInput/PDF-023 at explicit copy, and the
ratio control ResourceLimitExceeded/PDF-080 naming
`MaxAttachmentCompressionRatio`. Sync/async operation names must be matched
narrowly to `CopyAttachmentTo`/`CopyAttachmentToAsync`. Inventory only inspects
the declared metadata and must not claim these byte-level checks ran.

Partial destination bytes on copy failure or cancellation must be discarded.
Use a constant safe HTTP download filename, never metadata as a header or path.
No fixture was opened, decoded, rendered, measured, tested or validated by the
library during authoring. Payload descriptions and refusal cases above are
declared independent inputs and intended boundaries, not observed outcomes.
