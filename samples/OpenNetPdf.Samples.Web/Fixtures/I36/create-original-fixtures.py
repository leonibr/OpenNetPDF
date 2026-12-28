"""Original fixed I36 inputs. Byte authoring only; no PDF library or verifier."""
from io import BytesIO
from pathlib import Path
import zipfile

ROOT = Path(__file__).resolve().parent


def text(value):
    return b"<" + (b"\xfe\xff" + value.encode("utf-16-be")).hex().upper().encode("ascii") + b">"


def literal(value):
    return b"(" + value.replace(b"\\", b"\\\\").replace(b"(", b"\\(").replace(b")", b"\\)") + b")"


def stream(payload, media):
    return (b"<< /Type /EmbeddedFile /Subtype /" + media + b" /Params << /Size "
            + str(len(payload)).encode("ascii")
            + b" /CreationDate (D:20261018090000Z) >> /Length "
            + str(len(payload)).encode("ascii") + b" >>\nstream\n" + payload + b"\nendstream")


def pdf(objects):
    result = bytearray(b"%PDF-1.7\n%\xe2\xe3\xcf\xd3\n")
    offsets = [0]
    for index, body in enumerate(objects, 1):
        offsets.append(len(result))
        result.extend(f"{index} 0 obj\n".encode("ascii") + body + b"\nendobj\n")
    start = len(result)
    result.extend(f"xref\n0 {len(offsets)}\n0000000000 65535 f \n".encode("ascii"))
    for offset in offsets[1:]:
        result.extend(f"{offset:010d} 00000 n \n".encode("ascii"))
    result.extend(f"trailer\n<< /Size {len(offsets)} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n".encode("ascii"))
    return bytes(result)


def commit(name, objects):
    data = pdf(objects)
    target = ROOT / name
    temporary = target.with_suffix(".pdf.am-tmp")
    temporary.write_bytes(data)
    temporary.replace(target)


archive = BytesIO()
with zipfile.ZipFile(archive, "w", compression=zipfile.ZIP_STORED) as container:
    entry = zipfile.ZipInfo("note.txt", date_time=(2026, 10, 18, 9, 0, 0))
    container.writestr(entry, b"Fixed original archive member; never expanded by inventory.\n")

keys = ["alias-a", "alias-b", "reserved", "unicode-資料"]
# ASCII PDFDocEncoding alias-a sorts before the UTF-16BE keys. Both distinct
# encodings resolve to the same name AND actual Filespec, so projection coalesces.
encoded_keys = [literal(b"alias-a"), *(text(key) for key in keys)]
references = [b"5 0 R", b"5 0 R", b"5 0 R", b"7 0 R", b"9 0 R"]
tree = b"<< /Names [ " + b" ".join(key + b" " + reference for key, reference in zip(
    encoded_keys, references)) + b" ] /Limits [ " + encoded_keys[0] + b" " + encoded_keys[-1] + b" ] >>"
base = [
    b"<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles 4 0 R >> >>",
    b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
    b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Resources << >> >>",
    tree,
    b"<< /Type /Filespec /F " + literal(b"../../original.txt") + b" /UF " + text("../../pasta/relatório.txt")
    + b" /Desc " + text("Original inert path-looking name; two keys alias this Filespec")
    + b" /EF << /F 6 0 R /UF 6 0 R >> >>",
    stream("Original UTF-8 text — ação, 東京.\n".encode("utf-8"), b"text#2Fplain"),
    b"<< /Type /Filespec /F (CON.txt) /Desc (Original reserved basename; empty payload) /EF << /F 8 0 R >> >>",
    stream(b"", b"application#2Foctet-stream"),
    b"<< /Type /Filespec /F (attachment.bin) /UF " + text("日本語/資料.zip") + b" /EF << /F 10 0 R /UF 10 0 R >> >>",
    stream(archive.getvalue(), b"application#2Fzip"),
]
commit("inventory-native.pdf", base)

cycle = list(base)
cycle[3] = b"<< /Kids [4 0 R] >>"
commit("inventory-cycle.pdf", cycle)

unsorted = list(base)
unsorted[3] = b"<< /Names [ " + text("z") + b" 5 0 R " + text("a") + b" 7 0 R ] >>"
commit("inventory-unsorted.pdf", unsorted)

external = list(base)
external[4] = b"<< /Type /Filespec /FS /URL /F (https://example.invalid/never-fetch) >>"
commit("inventory-external.pdf", external)

alternates = list(base)
alternates[4] = b"<< /Type /Filespec /F (one.txt) /UF " + text("one.txt") + b" /EF << /F 6 0 R /UF 8 0 R >> >>"
commit("inventory-alternates.pdf", alternates)

collision = list(base)
# Identical Filespec contents and payload identity still do not establish the
# same Filespec identity for semantic key coalescing.
collision.append(base[4])
collision[3] = tree.replace(literal(b"alias-a") + b" 5 0 R", literal(b"alias-a") + b" 11 0 R", 1)
commit("inventory-decoded-collision.pdf", collision)
