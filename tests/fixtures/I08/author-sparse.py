"""Worked sparse object numbering, shared independent Letter bodies."""
from pathlib import Path
import hashlib
import json

root = Path(__file__).resolve().parent
prefix = (b"%PDF-1.7\n"
          b"1 0 obj\n<< /Type /Catalog /Pages 7 0 R >>\nendobj\n"
          b"7 0 obj\n<< /Type /Pages /Kids [8 0 R] /Count 1 >>\nendobj\n"
          b"8 0 obj\n<< /Type /Page /Parent 7 0 R /MediaBox [0 0 612 792] /Resources << >> >>\nendobj\n")
assert len(prefix) == 203
rows = bytes.fromhex("00 0000 FFFF 01 0009 0000 01 003A 0000 01 0073 0000 01 00CB 0000")
data = (prefix + b"9 0 obj\n<< /Type /XRef /Size 10 /Root 1 0 R /W [1 2 2] /Index [0 2 7 3] /Length 25 >>\nstream\n"
        + rows + b"\nendstream\nendobj\nstartxref\n203\n%%EOF\n")
for number, offset in ((1, 9), (7, 58), (8, 115), (9, 203)):
    assert data[offset:].startswith(f"{number} 0 obj\n".encode("ascii"))
(root / "xref-sparse-letter.pdf").write_bytes(data)
proof = {"kind": "independent sparse index ranges, absent objects need no slots",
         "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest().upper(),
         "W": [1, 2, 2], "Size": 10, "Index": [0, 2, 7, 3], "entryCount": 5,
         "D": 25, "startxref": 203, "objectHeaders": {"1": 9, "7": 58, "8": 115, "9": 203},
         "decodedHex": rows.hex().upper(), "mediaBox": [0, 0, 612, 792]}
candidate = root / "xref-sparse-letter.provenance.json.tmp"
candidate.write_bytes((json.dumps(proof, indent=2) + "\n").encode("utf-8"))
candidate.replace(root / "xref-sparse-letter.provenance.json")
print(json.dumps(proof))
