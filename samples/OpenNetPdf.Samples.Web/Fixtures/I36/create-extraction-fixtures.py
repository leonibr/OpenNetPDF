"""Author original fixed extraction PDFs; no library calls or verification."""
from hashlib import md5
from io import BytesIO
from pathlib import Path
import zipfile
import zlib


ROOT = Path(__file__).resolve().parent
TEXT = "Attachment extraction — ação, 東京.\n".encode("utf-8")
BINARY = bytes(range(256))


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


def author(name, decoded, media, *, compressed=False, declared_size=None,
           checksum=None):
    encoded = zlib.compress(decoded, level=9) if compressed else decoded
    size = len(decoded) if declared_size is None else declared_size
    parameters = (b" /Size " + str(size).encode("ascii")
                  + b" /CreationDate (D:20261018090000Z)"
                  + b" /ModDate (D:20261018093000Z)")
    if checksum is not None:
        parameters += b" /CheckSum <" + checksum.hex().upper().encode("ascii") + b">"
    payload = (b"<< /Type /EmbeddedFile /Subtype /" + media
               + b" /Params <<" + parameters + b" >> /Length "
               + str(len(encoded)).encode("ascii")
               + (b" /Filter /FlateDecode" if compressed else b"")
               + b" >>\nstream\n" + encoded + b"\nendstream")
    objects = [
        b"<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles 4 0 R >> >>",
        b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Resources << >> >>",
        b"<< /Names [(file) 5 0 R] /Limits [(file) (file)] >>",
        b"<< /Type /Filespec /F (payload.bin) /UF (payload.bin)"
        b" /Desc (Original fixed extraction teaching input) /EF << /F 6 0 R /UF 6 0 R >> >>",
        payload,
    ]
    candidate = pdf(objects)
    target = ROOT / name
    temporary = target.with_suffix(".pdf.am-tmp")
    temporary.write_bytes(candidate)
    temporary.replace(target)


archive = BytesIO()
with zipfile.ZipFile(archive, "w", compression=zipfile.ZIP_STORED) as container:
    member = zipfile.ZipInfo("note.txt", date_time=(2026, 10, 18, 9, 0, 0))
    member.create_system = 3
    member.external_attr = 0o100644 << 16
    member.compress_type = zipfile.ZIP_STORED
    container.writestr(member, b"ZIP attachment.\n")

author("extraction-text.pdf", TEXT, b"text#2Fplain")
author("extraction-binary.pdf", BINARY, b"application#2Foctet-stream")
author("extraction-empty.pdf", b"", b"application#2Foctet-stream")
author("extraction-zip.pdf", archive.getvalue(), b"application#2Fzip")
# Product CheckSum metadata for the literal decoded payload. This is not a
# workflow digest, provenance manifest, fixture check or integrity assertion.
author("extraction-flate.pdf", TEXT, b"text#2Fplain", compressed=True,
       checksum=md5(TEXT, usedforsecurity=False).digest())
author("extraction-size.pdf", TEXT, b"text#2Fplain", declared_size=43)
author("extraction-checksum.pdf", TEXT, b"text#2Fplain", checksum=b"\x00" * 16)
author("extraction-ratio.pdf", b"A" * 4096, b"application#2Foctet-stream",
       compressed=True)
