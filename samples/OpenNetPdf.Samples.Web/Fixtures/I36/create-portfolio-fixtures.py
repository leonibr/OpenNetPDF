"""Author original fixed PDF 1.7 collection bytes; no parsing or verification."""
from pathlib import Path


ROOT = Path(__file__).resolve().parent
PAYLOAD = b"Original portable collection payload.\n"


def text(value):
    return b"<" + (b"\xfe\xff" + value.encode("utf-16-be")).hex().upper().encode("ascii") + b">"


def pdf(objects):
    result = bytearray(b"%PDF-1.7\n%\xe2\xe3\xcf\xd3\n")
    offsets = [0]
    for number, body in enumerate(objects, 1):
        offsets.append(len(result))
        result.extend(f"{number} 0 obj\n".encode("ascii") + body + b"\nendobj\n")
    start = len(result)
    result.extend(f"xref\n0 {len(offsets)}\n0000000000 65535 f \n".encode("ascii"))
    for offset in offsets[1:]:
        result.extend(f"{offset:010d} 00000 n \n".encode("ascii"))
    result.extend(f"trailer\n<< /Size {len(offsets)} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n".encode("ascii"))
    return bytes(result)


def write(name, objects):
    data = pdf(objects)
    target = ROOT / name
    temporary = target.with_suffix(".pdf.am-tmp")
    temporary.write_bytes(data)
    temporary.replace(target)


schema = b"""<< /Type /CollectionSchema
 /Title << /Type /CollectionField /Subtype /S /N (Title) /O 9 /V false /E true >>
 /EventDate << /Type /CollectionField /Subtype /D /N (Event date) >>
 /Amount << /Type /CollectionField /Subtype /N /N (Amount) /O -2 >>
 /FileName << /Type /CollectionField /Subtype /F /N (File name) >>
 /Description << /Type /CollectionField /Subtype /Desc /N (Description) >>
 /Modified << /Type /CollectionField /Subtype /ModDate /N (Modified) >>
 /Created << /Type /CollectionField /Subtype /CreationDate /N (Created) >>
 /ByteSize << /Type /CollectionField /Subtype /Size /N (Bytes) >>
 /PrefixOnly << /Type /CollectionField /Subtype /S /N (Prefix only) >>
 /Empty << /Type /CollectionField /Subtype /S /N (Empty subitem) >> >>"""

item = (b"<< /Type /CollectionItem /Title << /Type /CollectionSubitem /D "
        + text("Original collection title — ação") + b" /P (Label: ) >>"
        + b" /EventDate (D:20261018090000Z) /Amount 12.5"
        + b" /PrefixOnly << /Type /CollectionSubitem /P (Pending: ) >>"
        + b" /Empty << /Type /CollectionSubitem >> >>")

collection = (b"<< /Type /Collection /Schema 7 0 R /D (missing-member) /View /D"
              + b" /Sort << /Type /CollectionSort /S [/Title /Amount] /A [false] >> >>")

base = [
    b"<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles 4 0 R >> /Collection 8 0 R >>",
    b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
    b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Resources << >> >>",
    b"<< /Names [(file) 5 0 R] /Limits [(file) (file)] >>",
    b"<< /Type /Filespec /F (payload.bin) /UF " + text("payload.bin")
    + b" /Desc (Original portable collection file) /EF << /F 6 0 R /UF 6 0 R >> /CI 9 0 R >>",
    b"<< /Type /EmbeddedFile /Subtype /application#2Foctet-stream /Length "
    + str(len(PAYLOAD)).encode("ascii") + b" /Params << /Size "
    + str(len(PAYLOAD)).encode("ascii")
    + b" /CreationDate (D:20261018090000Z) /ModDate (D:20261018103000+01'30') >> >>\nstream\n"
    + PAYLOAD + b"\nendstream",
    schema,
    collection,
    item,
]

write("portfolio-native.pdf", base)

scalar = list(base)
scalar[7] = (b"<< /Type /Collection /Schema 7 0 R /D (file) /View /T"
             + b" /Sort << /Type /CollectionSort /S /Title /A false >> >>")
write("portfolio-scalar-sort.pdf", scalar)

wrong_value = list(base)
wrong_value[8] = item.replace(b"/Amount 12.5", b"/Amount false")
write("portfolio-type.pdf", wrong_value)

wrong_schema = list(base)
wrong_schema[6] = schema.replace(b"/Subtype /N", b"/Subtype false")
write("portfolio-schema.pdf", wrong_schema)

# The refusal is selected by the consumer's MaxPortfolioFields=1, not bad bytes.
write("portfolio-budget.pdf", base)
