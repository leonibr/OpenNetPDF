"""Literal Info revisions; independent of the product writer and parser."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent


def atomic(path, content):
    temporary = path.with_suffix(path.suffix + ".candidate")
    temporary.write_bytes(content)
    assert temporary.read_bytes() == content
    temporary.replace(path)


def title(value):
    return b"<< /Title <FEFF" + value.encode("utf-16-be").hex().upper().encode() + b"> >>"


original = bytearray(b"%PDF-1.7\n")
offsets = {}
for number, body in (
    (1, b"<< /Type /Catalog /Pages 2 0 R >>"),
    (2, b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
    (3, b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 120 140] /Resources << >> >>"),
    (4, title("Original revision")),
):
    offsets[number] = len(original)
    original += str(number).encode() + b" 0 obj\n" + body + b"\nendobj\n"
old_xref = len(original)
original += b"xref\n0 5\n0000000000 65535 f\r\n"
for number in range(1, 5):
    original += f"{offsets[number]:010d} 00000 n\r\n".encode()
original += f"trailer\n<< /Size 5 /Root 1 0 R /Info 4 0 R >>\nstartxref\n{old_xref}\n%%EOF\n".encode()
replacement = len(original)
updated = bytes(original) + b"4 0 obj\n" + title("Latest revision") + b"\nendobj\n"
latest_xref = len(updated)
classic = updated + b"xref\n4 1\n" + f"{replacement:010d} 00000 n\r\n".encode()
classic += f"trailer\n<< /Size 5 /Root 1 0 R /Info 4 0 R /Prev {old_xref} >>\nstartxref\n{latest_xref}\n%%EOF\n".encode()
assert len(classic) == 681
assert hashlib.sha256(classic).hexdigest().upper() == "90D4B42B8E04A1600D8B5F3675A08332194ED1EEF88879AC511081A826B5A943"
for name, content in (("classic-info-original", bytes(original)), ("classic-info-revision", classic)):
    atomic(root / (name + ".pdf"), content)
receipt = {
    "bytes": len(classic), "sha256": hashlib.sha256(classic).hexdigest().upper(),
    "originalBytes": len(original), "originalOffsets": offsets, "originalXref": old_xref,
    "replacementInfo": replacement, "latestXref": latest_xref, "physicalRows": 6,
    "effectiveKeys": 5, "oldTitle": "Original revision", "latestTitle": "Latest revision",
    "box": [0, 0, 120, 140], "generation": 0,
}
atomic(root / "classic-info-revision.provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())
print(json.dumps(receipt))
decoded = b"".join(b"\x01" + offset.to_bytes(4, "big") + b"\x00\x00"
                   for offset in (replacement, latest_xref))
assert len(decoded) == 14
stream = updated + b"5 0 obj\n" + (
    f"<< /Type /XRef /Size 6 /Root 1 0 R /Info 4 0 R /Prev {old_xref} "
    f"/W [1 4 2] /Index [4 2] /Length {len(decoded)} >>\nstream\n").encode()
encoded_begin = len(stream)
stream += decoded + b"\nendstream\nendobj\n" + f"startxref\n{latest_xref}\n%%EOF\n".encode()
atomic(root / "stream-info-revision.pdf", stream)
stream_receipt = {
    "bytes": len(stream), "sha256": hashlib.sha256(stream).hexdigest().upper(),
    "originalBytes": len(original), "originalXref": old_xref, "replacementInfo": replacement,
    "latestXref": latest_xref, "encodedBegin": encoded_begin, "C": 14, "D": 14,
    "indexHex": decoded.hex().upper(), "physicalRows": 7, "effectiveKeys": 6,
    "latestSize": 6, "oldTitle": "Original revision", "latestTitle": "Latest revision",
    "box": [0, 0, 120, 140], "self": {"number": 5, "generation": 0},
}
atomic(root / "stream-info-revision.provenance.json", (json.dumps(stream_receipt, indent=2) + "\n").encode())
print(json.dumps(stream_receipt))
