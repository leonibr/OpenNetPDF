# Original attachment inventory inputs

These small PDFs were authored locally by `create-original-fixtures.py` from
literal PDF objects and caller-created text/ZIP bytes. They are original teaching
inputs, without external files, fonts, services or PDF-library generation calls.
Running the script is offline byte authoring, not product verification.

`inventory-native.pdf` has one blank page and five sorted raw tree keys. PDFDoc-
encoded and UTF-16BE `alias-a` keys reference the same actual Filespec and project
to one name. All five raw entries consume the attachment-entry quota.
`alias-a` and `alias-b` reference the same Filespec and embedded text stream.
F retains `../../original.txt`; UF retains `../../pasta/relatório.txt`. Another
Filespec has the valid source name `CON.txt` and an empty embedded file. The final
one has UF `日本語/資料.zip`, F `attachment.bin` and a fixed original ZIP payload.
The ZIP's inner `note.txt` is inert; inventory never expands it. Streams are
unfiltered, with declared Size and the literal date `D:20261018090000Z`.

The negative inputs change one selected structure:

| File | Declared refusal boundary |
| --- | --- |
| `inventory-cycle.pdf` | EmbeddedFiles Kids refers to itself; malformed tree |
| `inventory-unsorted.pdf` | Descending byte keys; malformed tree |
| `inventory-external.pdf` | External URL Filespec; unsupported selected inventory |
| `inventory-alternates.pdf` | F/UF use distinct embedded payloads; named legacy follow-up |
| `inventory-decoded-collision.pdf` | Equal decoded keys refer to distinct Filespec identities with identical contents; unsupported projection |

The web consumer accepts only the expected PDF-023 code/operation tuple. None of
these PDFs was opened, rendered, validated or processed by the library during
authoring. The table describes design intent, not observed errors or acceptance.
