"""Unrelated type2 descriptor, with a valid unfiltered internal object stream."""
from pathlib import Path
import hashlib
import json

root = Path(__file__).resolve().parent
prefix = (root / "xref-unfiltered-letter.pdf").read_bytes()[:203]
object_stream = b"6 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length 8 >>\nstream\n5 0 null\nendstream\nendobj\n"
assert len(prefix) == 203 and len(object_stream) == 85
rows = bytes.fromhex("00 0000 FFFF 01 0009 0000 01 003A 0000 01 0073 0000 01 0120 0000 02 0006 0000 01 00CB 0000")
assert len(rows) == 35
data = (prefix + object_stream
        + b"4 0 obj\n<< /Type /XRef /Size 7 /Root 1 0 R /W [1 2 2] /Length 35 >>\nstream\n"
        + rows + b"\nendstream\nendobj\nstartxref\n288\n%%EOF\n")
for number, offset in ((1, 9), (2, 58), (3, 115), (4, 288), (6, 203)):
    assert data[offset:].startswith(f"{number} 0 obj\n".encode("ascii"))
(root / "xref-unrelated-compressed.pdf").write_bytes(data)
proof = {"kind": "independent unused compressed-null object5 in objectstream6",
         "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest().upper(),
         "W": [1, 2, 2], "Size": 7, "D": 35, "startxref": 288,
         "objectHeaders": {"1": 9, "2": 58, "3": 115, "4": 288, "6": 203},
         "decodedHex": rows.hex().upper(), "type2": {"object": 5, "stream": 6, "member": 0},
         "objectStreamBytes": "5 0 null", "First": 4, "N": 1, "objectStreamLength": 8,
         "mediaBox": [0, 0, 612, 792]}
candidate = root / "xref-unrelated-compressed.provenance.json.tmp"
candidate.write_bytes((json.dumps(proof, indent=2) + "\n").encode("utf-8"))
candidate.replace(root / "xref-unrelated-compressed.provenance.json")
print(json.dumps(proof))
