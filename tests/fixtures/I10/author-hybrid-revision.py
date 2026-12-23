"""Independent append-only current table -> supplement -> older-free Info example."""
import hashlib
import json
import sys
from pathlib import Path

root = Path(__file__).resolve().parent
mode = sys.argv[1] if len(sys.argv) > 1 else "compressed-info"
assert mode in ("compressed-info", "older-live", "table-live", "table-free", "table-null-body")
table_has_info = mode.startswith("table-")
data = b"%PDF-1.7\n"
offsets = {}
for number, body in (
    (1, b"<< /Type /Catalog /Pages 2 0 R >>"),
    (2, b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
    (3, b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> >>"),
):
    offsets[number] = len(data)
    data += f"{number} 0 obj\n".encode() + body + b"\nendobj\n"
if mode == "older-live":
    offsets[4] = len(data)
    old_info = b"<< /Title <FEFF" + "Older live Info".encode("utf-16-be").hex().upper().encode() + b"> >>"
    data += b"4 0 obj\n" + old_info + b"\nendobj\n"
old_xref = len(data)
if mode != "older-live":
    assert old_xref == 203
data += b"xref\n0 5\n0000000000 65535 f\r\n"
for number in (1, 2, 3):
    data += f"{offsets[number]:010d} 00000 n\r\n".encode()
data += f"{offsets[4]:010d} 00000 n\r\n".encode() if mode == "older-live" else b"0000000000 65535 f\r\n"
data += f"trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n{old_xref}\n%%EOF\n".encode()
original_size = len(data)
offsets[3] = len(data)
data += b"3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 120 140] /Resources << >> >>\nendobj\n"
if mode in ("table-live", "table-null-body"):
    offsets[4] = len(data)
    current_info = b"<< /Title <FEFF" + "Current table".encode("utf-16-be").hex().upper().encode() + b"> >>" if mode == "table-live" else b"null"
    data += b"4 0 obj\n" + current_info + b"\nendobj\n"
title = b"<< /Title <FEFF" + "Latest revision".encode("utf-16-be").hex().upper().encode() + b"> >>"
decoded = b"4 0 " + title
offsets[6] = len(data)
data += f"6 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length {len(decoded)} >>\nstream\n".encode()
object_begin = len(data)
data += decoded + b"\nendstream\nendobj\n"
offsets[7] = len(data)
rows = [(2, 6, 0), (1, offsets[6], 0), (1, offsets[7], 0)]
payload = b"".join(bytes([kind]) + value.to_bytes(4, "big") + generation.to_bytes(2, "big") for kind, value, generation in rows)
data += b"7 0 obj\n<< /Type /XRef /Size 8 /W [1 4 2] /Index [4 1 6 2] /Length 21 >>\nstream\n"
supplement_begin = len(data)
data += payload + b"\nendstream\nendobj\n"
primary = len(data)
data += (b"xref\n3 2\n" if table_has_info else b"xref\n3 1\n") + f"{offsets[3]:010d} 00000 n\r\n".encode()
if mode == "table-free":
    data += b"0000000000 00000 f\r\n"
elif mode in ("table-live", "table-null-body"):
    data += f"{offsets[4]:010d} 00000 n\r\n".encode()
data += f"6 2\n{offsets[6]:010d} 00000 n\r\n{offsets[7]:010d} 00000 n\r\n".encode()
data += f"trailer\n<< /Size 8 /Root 1 0 R /Info 4 0 R /Prev {old_xref} /XRefStm {offsets[7]} >>\nstartxref\n{primary}\n%%EOF\n".encode()
receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
               originalBytes=original_size, originalXref=old_xref, latestXref=primary,
               updatedPage=offsets[3], objectContainer=offsets[6], N=1, First=4,
               objectBegin=object_begin, objectD=len(decoded), objectPayloadSha256=hashlib.sha256(decoded).hexdigest().upper(),
               supplement=offsets[7], supplementBegin=supplement_begin, C=21, D=21,
               supplementalRows=rows, indexHex=payload.hex().upper(), primaryKeys=[3, 4, 6, 7] if table_has_info else [3, 6, 7],
               previousFreeInfo=None if mode == "older-live" else dict(number=4, generation=65535),
               olderLiveInfo=dict(number=4, offset=offsets[4], generation=0, title="Older live Info") if mode == "older-live" else None,
               currentCompressedInfo=[6, 0], physicalRows=12 if table_has_info else 11,
               effectiveKeys=7, effectiveNumbers=[0, 1, 2, 3, 4, 6, 7],
               expectedTitle="Current table" if mode == "table-live" else None if mode in ("table-free", "table-null-body") else "Latest revision",
               expectedFailure="MalformedInput/PDF-001/Open" if mode == "table-null-body" else None,
               expectedBox=[0, 0, 120, 140], mode=mode,
               qualification="current table first-found priority; freegen0 matchesInfo4gen0; null-body is ordinary4, not an impossible classic null descriptor; negatives have no valid-oracle claim")
name = "hybrid-compressed-info-revision" if mode == "compressed-info" else "hybrid-" + mode
for suffix, content in ((".pdf", data), (".provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())):
    path = root / (name + suffix)
    temporary = path.with_suffix(path.suffix + ".candidate")
    temporary.write_bytes(content)
    assert temporary.read_bytes() == content
    temporary.replace(path)
print(json.dumps(receipt))
