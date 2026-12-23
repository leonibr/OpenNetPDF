"""Independent literal append-only PDF author; does not invoke PdfLibrary."""
import hashlib
import json
from pathlib import Path


def atomic(path, data):
    temporary = path.with_suffix(path.suffix + ".candidate")
    temporary.write_bytes(data)
    assert temporary.read_bytes() == data
    temporary.replace(path)


root = Path(__file__).resolve().parent
data = bytearray(b"%PDF-1.7\n")
offsets = {}
for number, body in (
    (1, b"<< /Type /Catalog /Pages 2 0 R >>"),
    (2, b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
    (3, b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> >>"),
):
    offsets[number] = len(data)
    data += str(number).encode() + b" 0 obj\n" + body + b"\nendobj\n"
original_xref = len(data)
data += b"xref\n0 4\n0000000000 65535 f\r\n"
for number in range(1, 4):
    data += f"{offsets[number]:010d} 00000 n\r\n".encode()
data += f"trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{original_xref}\n%%EOF\n".encode()
original_length = len(data)
replacement = len(data)
data += b"3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 120 140] /Resources << >> >>\nendobj\n"
latest_xref = len(data)
data += b"xref\n3 1\n" + f"{replacement:010d} 00000 n\r\n".encode()
data += f"trailer\n<< /Size 4 /Root 1 0 R /Prev {original_xref} >>\nstartxref\n{latest_xref}\n%%EOF\n".encode()
pdf = bytes(data)
assert pdf[original_xref:original_xref + 4] == b"xref"
assert pdf[latest_xref:latest_xref + 4] == b"xref"
assert pdf[replacement:replacement + 7] == b"3 0 obj"
for row in pdf[original_xref:].split(b"trailer", 1)[0].splitlines(keepends=True)[2:]:
    assert len(row) == 20
atomic(root / "classic-page-revision.pdf", pdf)
atomic(root / "classic-page-original.pdf", pdf[:original_length])
receipt = {
    "author": "independent Python standard-library literal construction",
    "bytes": len(pdf), "sha256": hashlib.sha256(pdf).hexdigest().upper(),
    "originalBytes": original_length, "originalXref": original_xref,
    "originalOffsets": offsets, "replacementPage": replacement, "latestXref": latest_xref,
    "physicalRows": 5, "effectiveKeys": 4, "oldBox": [0, 0, 100, 100],
    "latestBox": [0, 0, 120, 140], "generation": 0,
}
atomic(root / "classic-page-revision.provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())
print(json.dumps(receipt))
outside = pdf[:latest_xref] + b"xref\n3 1\n" + f"{replacement:010d} 00000 n\r\n".encode()
outside += b"5 1\n0000000000 00000 f\r\n"
outside += f"trailer\n<< /Size 4 /Root 1 0 R /Prev {original_xref} >>\nstartxref\n{latest_xref}\n%%EOF\n".encode()
atomic(root / "classic-outside-size.pdf", outside)
outside_receipt = {
    "bytes": len(outside), "sha256": hashlib.sha256(outside).hexdigest().upper(),
    "physicalRows": 6, "effectiveKeys": 4, "latestSize": 4,
    "outsideRow": {"number": 5, "offset": 0, "generation": 0, "kind": "free"},
    "originalXref": original_xref, "replacementPage": replacement, "latestXref": latest_xref,
    "latestBox": [0, 0, 120, 140],
}
atomic(root / "classic-outside-size.provenance.json", (json.dumps(outside_receipt, indent=2) + "\n").encode())
print(json.dumps(outside_receipt))
