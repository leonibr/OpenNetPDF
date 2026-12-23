"""Independent literal fixture; no library writer/parser imports."""
from pathlib import Path
import hashlib
import json

prefix = (b"%PDF-1.7\n"
          b"1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n"
          b"2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n"
          b"3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>\nendobj\n")
assert len(prefix) == 203
# Literal five big-endian W[1 2 2] rows: free0, then offsets9/58/115/203.
rows = bytes.fromhex("00 0000 FFFF 01 0009 0000 01 003A 0000 01 0073 0000 01 00CB 0000")
assert len(rows) == 25
data = (prefix + b"4 0 obj\n<< /Type /XRef /Size 5 /Root 1 0 R /W [1 2 2] /Length 25 >>\nstream\n"
        + rows + b"\nendstream\nendobj\nstartxref\n203\n%%EOF\n")
for number, offset in enumerate((9, 58, 115, 203), 1):
    assert data[offset:].startswith(f"{number} 0 obj\n".encode("ascii"))
root = Path(__file__).resolve().parent
path = root / "xref-unfiltered-letter.pdf"
path.write_bytes(data)
provenance = {
    "kind": "independent worked literal; internal test fixture",
    "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest().upper(),
    "headerOffsets": [9, 58, 115, 203], "startxref": 203,
    "W": [1, 2, 2], "Size": 5, "Index": "absent; [0 5]",
    "Length": 25, "fieldHex": rows.hex().upper(),
    "mediaBox": [0, 0, 612, 792], "expectedPages": 1,
    "oracle": "licensed public PdfPig validates geometry before Core Open",
}
candidate = root / "xref-unfiltered-letter.provenance.json.tmp"
candidate.write_bytes((json.dumps(provenance, indent=2) + "\n").encode("utf-8"))
candidate.replace(root / "xref-unfiltered-letter.provenance.json")
print(json.dumps(provenance))

# An unknown type is null; its two FFFF payload fields are uninterpreted.
unknown_rows = rows + bytes.fromhex("03 FFFF FFFF")
unknown = (prefix + b"4 0 obj\n<< /Type /XRef /Size 6 /Root 1 0 R /Info 5 0 R /W [1 2 2] /Length 30 >>\nstream\n"
           + unknown_rows + b"\nendstream\nendobj\nstartxref\n203\n%%EOF\n")
(root / "xref-unknown-info.pdf").write_bytes(unknown)
unknown_proof = {"kind": "independent unknown-null optional reference, Table18",
                 "bytes": len(unknown), "sha256": hashlib.sha256(unknown).hexdigest().upper(),
                 "Size": 6, "W": [1, 2, 2], "Length": 30, "startxref": 203,
                 "decodedHex": unknown_rows.hex().upper(), "Info": "5 0 R resolves to null",
                 "unknownPayload": "FFFF FFFF not an offset or generation", "mediaBox": [0, 0, 612, 792]}
candidate = root / "xref-unknown-info.provenance.json.tmp"
candidate.write_bytes((json.dumps(unknown_proof, indent=2) + "\n").encode("utf-8"))
candidate.replace(root / "xref-unknown-info.provenance.json")
print(json.dumps(unknown_proof))
