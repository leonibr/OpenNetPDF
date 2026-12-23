"""Current container descriptors drive inherited compressed Page and Info rows."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
original = (root.parent / "I09" / "object-unfiltered-required.pdf").read_bytes()
assert len(original) == 593 and original.endswith(b"startxref\n412\n%%EOF\n")
title = b"<< /Title <FEFF" + "Latest container".encode("utf-16-be").hex().upper().encode() + b"> >>"
page = b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 120 140] /Resources << >> /Contents 4 0 R >>"
pages = b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>"
header = f"5 0 3 {len(title)+1} 2 {len(title)+1+len(page)+1} ".encode()
decoded = header + title + b"\n" + page + b"\n" + pages
container = f"<< /Type /ObjStm /N 3 /First {len(header)} /Length {len(decoded)} >>\nstream\n".encode() + decoded + b"\nendstream"

for mode in ("replace", "free", "generation", "wrong-type"):
    data = original
    generation = 1 if mode == "generation" else 0
    if mode != "free":
        data += f"6 {generation} obj\n".encode() + (b"42" if mode == "wrong-type" else container) + b"\nendobj\n"
    origin = len(data)
    row = b"0000000000 00000 f\r\n" if mode == "free" else f"0000000593 {generation:05d} n\r\n".encode()
    data += b"xref\n6 1\n" + row
    data += f"trailer\n<< /Size 8 /Root 1 0 R /Info 5 0 R /Prev 412 >>\nstartxref\n{origin}\n%%EOF\n".encode()
    name = "current-container-" + mode
    receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
                   originalBytes=593, originalXref=412, latestXref=origin,
                   latestContainer=dict(kind="Free" if mode == "free" else "Ordinary", offset=0 if mode == "free" else 593, generation=generation),
                   inheritedCompressedRows={"2": [6, 2], "3": [6, 1], "5": [6, 0]},
                   physicalRows=9, effectiveKeys=8,
                   N=3, First=len(header), D=len(decoded), decodedSha256=hashlib.sha256(decoded).hexdigest().upper(),
                   expected="Latest container; box120x140" if mode == "replace" else "MalformedInput/PDF-001/Open",
                   qualification="only replace is a valid positive oracle profile; negatives assert current-container refusal")
    for suffix, content in ((".pdf", data), (".provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())):
        path = root / (name + suffix)
        temporary = path.with_suffix(path.suffix + ".candidate")
        temporary.write_bytes(content)
        assert temporary.read_bytes() == content
        temporary.replace(path)
    print(json.dumps(receipt))

# Make Pages and Page ordinary in the latest map, leaving Info as the only
# required compressed consumer. The container failures now cannot be masked by
# an earlier compressed Pages/Page resolution.
for consumer, mode in ((consumer, mode) for consumer in ("info", "page") for mode in ("free", "generation", "wrong-type")):
    data = original
    offsets = {}
    for number, body in (((2, pages), (3, page)) if consumer == "info" else ((2, pages),)):
        offsets[number] = len(data)
        data += f"{number} 0 obj\n".encode() + body + b"\nendobj\n"
    generation = 1 if mode == "generation" else 0
    container_offset = len(data)
    if mode != "free":
        data += f"6 {generation} obj\n".encode() + (b"42" if mode == "wrong-type" else container) + b"\nendobj\n"
    origin = len(data)
    data += (b"xref\n2 2\n" if consumer == "info" else b"xref\n2 1\n") + b"".join(f"{offsets[number]:010d} 00000 n\r\n".encode() for number in offsets)
    data += b"6 1\n" + (b"0000000000 00000 f\r\n" if mode == "free" else f"{container_offset:010d} {generation:05d} n\r\n".encode())
    info_field = " /Info 5 0 R" if consumer == "info" else ""
    data += f"trailer\n<< /Size 8 /Root 1 0 R{info_field} /Prev 412 >>\nstartxref\n{origin}\n%%EOF\n".encode()
    name = "current-" + consumer + "-container-" + mode
    receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
                   originalBytes=593, originalXref=412, latestXref=origin,
                   ordinaryPages=offsets[2], ordinaryPage=offsets.get(3),
                   compressedInfo=[6, 0] if consumer == "info" else None,
                   compressedPage=[6, 1] if consumer == "page" else None,
                   currentContainer=dict(kind="Free" if mode == "free" else "Ordinary", generation=generation,
                                         offset=0 if mode == "free" else container_offset),
                   physicalRows=11 if consumer == "info" else 10, effectiveKeys=8, expected="MalformedInput/PDF-001/Open",
                   qualification=f"intentional negative; {consumer} is sole resolved compressed consumer, no validity oracle claim")
    for suffix, content in ((".pdf", data), (".provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())):
        path = root / (name + suffix)
        temporary = path.with_suffix(path.suffix + ".candidate")
        temporary.write_bytes(content)
        assert temporary.read_bytes() == content
        temporary.replace(path)
    print(json.dumps(receipt))
