"""Literal arbitrary-width index vectors; no PDF library imports."""
from pathlib import Path
import hashlib
import json

root = Path(__file__).resolve().parent
prefix = (root / "xref-unfiltered-letter.pdf").read_bytes()[:203]
five = bytes.fromhex("00 0000 FFFF 01 0009 0000 01 003A 0000 01 0073 0000 01 00CB 0000")
cases = (
    ("xref-wide-unknown-info", [9, 2, 2], 6, b" /Info 5 0 R",
     b"".join(b"\x00" * 8 + five[i:i+5] for i in range(0, 25, 5)) + b"\xff" * 13),
    ("xref-wide-known-fields", [1, 9, 9], 5, b"",
     b"".join(five[i:i+1] + b"\x00" * 7 + five[i+1:i+3] + b"\x00" * 7 + five[i+3:i+5] for i in range(0, 25, 5))),
)
for name, widths, size, info, rows in cases:
    assert len(rows) == size * sum(widths)
    dictionary = (f"4 0 obj\n<< /Type /XRef /Size {size} /Root 1 0 R".encode("ascii") + info
                  + f" /W [{' '.join(map(str,widths))}] /Length {len(rows)} >>\nstream\n".encode("ascii"))
    data = prefix + dictionary + rows + b"\nendstream\nendobj\nstartxref\n203\n%%EOF\n"
    (root / (name + ".pdf")).write_bytes(data)
    proof = {"kind": "independent arbitrary-width positive index, literal known payloads",
             "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest().upper(),
             "W": widths, "Size": size, "D": len(rows), "startxref": 203,
             "headerOffsets": [9, 58, 115, 203], "decodedHex": rows.hex().upper(),
             "optionalInfo": "unknown9-byte type and uninterpreted FFFF fields" if info else "absent",
             "mediaBox": [0, 0, 612, 792]}
    candidate = root / (name + ".provenance.json.tmp")
    candidate.write_bytes((json.dumps(proof, indent=2) + "\n").encode("utf-8"))
    candidate.replace(root / (name + ".provenance.json"))
    print(json.dumps(proof))
