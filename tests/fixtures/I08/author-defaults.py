"""Absent object0 with four explicitly declared ordinary sparse entries."""
from pathlib import Path
import hashlib
import json

root = Path(__file__).resolve().parent
prefix = (root / "xref-unfiltered-letter.pdf").read_bytes()[:203]
rows = bytes.fromhex("0009 0000 003A 0000 0073 0000 00CB 0000")
assert len(rows) == 16
data = (prefix + b"4 0 obj\n<< /Type /XRef /Size 5 /Root 1 0 R /W [0 2 2] /Index [1 4] /Length 16 >>\nstream\n"
        + rows + b"\nendstream\nendobj\nstartxref\n203\n%%EOF\n")
(root / "xref-default-type-letter.pdf").write_bytes(data)
proof = {"kind": "independent typewidth0 default1; object0 omitted by explicit Index",
         "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest().upper(),
         "W": [0, 2, 2], "Size": 5, "Index": [1, 4], "entryCount": 4, "D": 16,
         "startxref": 203, "decodedHex": rows.hex().upper(), "headerOffsets": [9, 58, 115, 203],
         "object0": "not declared, no synthetic free-list entry", "mediaBox": [0, 0, 612, 792]}
candidate = root / "xref-default-type-letter.provenance.json.tmp"
candidate.write_bytes((json.dumps(proof, indent=2) + "\n").encode("utf-8"))
candidate.replace(root / "xref-default-type-letter.provenance.json")
print(json.dumps(proof))
