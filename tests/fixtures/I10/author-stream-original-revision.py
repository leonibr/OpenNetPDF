"""Independent original xref stream plus sparse classic Info update."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent


def atomic(path, data):
    temporary = path.with_suffix(path.suffix + ".candidate")
    temporary.write_bytes(data)
    assert temporary.read_bytes() == data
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
decoded = b"\x00\x00\x00\x00\x00\xff\xff"
for number in range(1, 6):
    offset = old_xref if number == 5 else offsets[number]
    decoded += b"\x01" + offset.to_bytes(4, "big") + b"\x00\x00"
assert len(decoded) == 42
original += b"5 0 obj\n" + f"<< /Type /XRef /Size 6 /Root 1 0 R /Info 4 0 R /W [1 4 2] /Length {len(decoded)} >>\nstream\n".encode()
encoded_begin = len(original)
original += decoded + b"\nendstream\nendobj\n"
old_tail = len(original)
original += f"startxref\n{old_xref}\n%%EOF\n".encode()
replacement = len(original)
updated = bytes(original) + b"4 0 obj\n" + title("Latest revision") + b"\nendobj\n"
latest_xref = len(updated)
updated += b"xref\n4 1\n" + f"{replacement:010d} 00000 n\r\n".encode()
updated += f"trailer\n<< /Size 6 /Root 1 0 R /Info 4 0 R /Prev {old_xref} >>\nstartxref\n{latest_xref}\n%%EOF\n".encode()
atomic(root / "stream-original-info-revision.pdf", updated)
atomic(root / "stream-info-original.pdf", bytes(original))
receipt = {
    "bytes": len(updated), "sha256": hashlib.sha256(updated).hexdigest().upper(),
    "originalBytes": len(original), "originalOffsets": offsets,
    "originalXref": old_xref, "originalStartxref": old_tail,
    "encodedBegin": encoded_begin, "C": 42, "D": 42, "indexHex": decoded.hex().upper(),
    "replacementInfo": replacement, "latestXref": latest_xref,
    "physicalRows": 7, "effectiveKeys": 6, "latestSize": 6,
    "oldTitle": "Original revision", "latestTitle": "Latest revision", "box": [0, 0, 120, 140],
}
atomic(root / "stream-original-info-revision.provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())
print(json.dumps(receipt))
post = bytearray(b"%PDF-1.7\n")
post_offsets = {}
for number, body in (
    (1, b"<< /Type /Catalog /Pages 2 0 R >>"),
    (2, b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
    (4, title("Original revision")),
):
    post_offsets[number] = len(post)
    post += str(number).encode() + b" 0 obj\n" + body + b"\nendobj\n"
post_xref = len(post)
prefix = b"5 0 obj\n<< /Type /XRef /Size 6 /Root 1 0 R /Info 4 0 R /W [1 4 2] /Length 42 >>\nstream\n"
post_begin = len(post) + len(prefix)
post_offsets[3] = post_begin + 42 + len(b"\nendstream\nendobj\n")
post_decoded = b"\x00\x00\x00\x00\x00\xff\xff"
for number in range(1, 6):
    offset = post_xref if number == 5 else post_offsets[number]
    post_decoded += b"\x01" + offset.to_bytes(4, "big") + b"\x00\x00"
post += prefix + post_decoded + b"\nendstream\nendobj\n"
assert len(post) == post_offsets[3]
post += b"3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 120 140] /Resources << >> >>\nendobj\n"
post_tail = len(post)
post += f"startxref\n{post_xref}\n%%EOF\n".encode()
post_original_length = len(post)
post += b"4 0 obj\n" + title("Latest revision") + b"\nendobj\n"
post_latest = len(post)
post += b"xref\n4 1\n" + f"{post_original_length:010d} 00000 n\r\n".encode()
post += f"trailer\n<< /Size 6 /Root 1 0 R /Info 4 0 R /Prev {post_xref} >>\nstartxref\n{post_latest}\n%%EOF\n".encode()
atomic(root / "stream-post-page-revision.pdf", bytes(post))
post_receipt = {
    "bytes": len(post), "sha256": hashlib.sha256(post).hexdigest().upper(),
    "originalXref": post_xref, "encodedBegin": post_begin, "C": 42, "D": 42,
    "pageAfterStream": post_offsets[3], "originalStartxref": post_tail,
    "originalBytes": post_original_length, "replacementInfo": post_original_length,
    "latestXref": post_latest, "indexHex": post_decoded.hex().upper(),
    "physicalRows": 7, "effectiveKeys": 6, "title": "Latest revision", "box": [0, 0, 120, 140],
}
assert post_xref < post_offsets[3] < post_tail < post_latest
atomic(root / "stream-post-page-revision.provenance.json", (json.dumps(post_receipt, indent=2) + "\n").encode())
print(json.dumps(post_receipt))
