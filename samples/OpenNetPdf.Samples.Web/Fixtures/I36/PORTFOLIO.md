# Original portable collection inputs

These PDF 1.7 inputs are authored locally by `create-portfolio-fixtures.py`, using
only Python's standard library and literal original content. The generator writes
complete encoded candidates before replacing each destination. It does not open
PDFs, invoke the library, render, validate, test, or generate hashes. Running it is
fixture authoring only. Verification and interoperability remain deferred.

Every file has one blank 200 × 100 point page, one EmbeddedFiles key `file`, and
one indirect Filespec. Its F and UF names are both `payload.bin`; EF.F and EF.UF
reference the same unfiltered EmbeddedFile stream. No external access, actions,
associated-file metadata or recursive content are requested. The exact payload is
ASCII `Original portable collection payload.` followed by one LF byte. The MIME
name is `application/octet-stream`; Size is the literal payload's byte length.
Description is `Original portable collection file`. CreationDate is
`D:20261018090000Z`; ModDate is `D:20261018103000+01'30'`.

| Input | Original structure and intended consumer behavior |
| --- | --- |
| `portfolio-native.pdf` | Details view, ten schema fields, partial sort directions, and Collection.D `missing-member`. Missing initial membership is the permitted container fallback; semantic initial name is null. |
| `portfolio-scalar-sort.pdf` | Same schema/items, Tiles view, initial `file`, scalar Sort.S `Title` and scalar Sort.A false. |
| `portfolio-type.pdf` | Only CI.Amount changes from number `12.5` to boolean false. Intended malformed numeric value refusal, PDF-023. |
| `portfolio-schema.pdf` | Only Amount's required Subtype name changes to boolean false. Intended malformed schema type refusal, PDF-023. |
| `portfolio-budget.pdf` | Identical authored structure to native. The consumer chooses MaxPortfolioFields=1, below the ten actual fields: resource-limit refusal PDF-080 naming MaxPortfolioFields. The PDF itself is not deliberately malformed. |

The native sort sequence is `Title` descending, then `Amount` ascending. Its A
array contains only `[false]`; the omitted second direction defaults to true.
Sort metadata does not change the attachment inventory order or execute sorting.

| Schema key | Title | PDF subtype | Semantic kind | Explicit field metadata |
| --- | --- | --- | --- | --- |
| Title | Title | S | Text | Order 9, Visible false, Editable true |
| EventDate | Event date | D | Date | Defaults |
| Amount | Amount | N | Number | Order -2; other defaults |
| FileName | File name | F | FileName | Defaults |
| Description | Description | Desc | Description | Defaults |
| Modified | Modified | ModDate | ModificationDate | Defaults |
| Created | Created | CreationDate | CreationDate | Defaults |
| ByteSize | Bytes | Size | Size | Defaults |
| PrefixOnly | Prefix only | S | Text | Defaults |
| Empty | Empty subitem | S | Text | Defaults |

Defaults mean Order 0, Visible true, Editable false. Each field includes the
optional valid Type CollectionField discriminator; Schema, Item, Subitem, Sort
and Collection include their corresponding Type discriminators.

The single item's five explicit CI entries are:

- Title: subitem D `Original collection title — ação`, P `Label: ` (trailing space).
- EventDate: direct date string `D:20261018090000Z`.
- Amount: direct number `12.5`.
- PrefixOnly: subitem with no D and P `Pending: ` (trailing space).
- Empty: subitem with neither D nor P, retaining an empty value rather than
  fabricating text.

The five derived fields have no CI overrides. They refer to actual Filespec and
EmbeddedFile parameters; the sample may list those descriptors separately. This
is a collection data example, not an embedded viewer or a particular viewer's UI.
The independent literal expectations above express input intent, not observed
library outcomes or a claim that any deferred check passed.
