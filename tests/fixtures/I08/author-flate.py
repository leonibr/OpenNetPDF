"""Stored zlib member over independently pinned binary fields, no Core import."""
from pathlib import Path
import hashlib
import json
import zlib

root = Path(__file__).resolve().parent
prefix = (root / "xref-unfiltered-letter.pdf").read_bytes()[:203]
assert len(prefix) == 203
rows = bytes.fromhex("00 0000 FFFF 01 0009 0000 01 003A 0000 01 0073 0000 01 00CB 0000")
member = b"\x78\x01\x01\x19\x00\xe6\xff" + rows + zlib.adler32(rows).to_bytes(4, "big")
assert len(member) == 36 and zlib.decompress(member) == rows
data = (prefix + b"4 0 obj\n<< /Type /XRef /Size 5 /Root 1 0 R /W [1 2 2] /Length 36 /Filter /FlateDecode >>\nstream\n"
        + member + b"\nendstream\nendobj\nstartxref\n203\n%%EOF\n")
for number, offset in enumerate((9, 58, 115, 203), 1):
    assert data[offset:].startswith(f"{number} 0 obj\n".encode("ascii"))
(root / "xref-flate-letter.pdf").write_bytes(data)
proof = {"kind": "independent stored-block member over fixed literal fields",
         "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest().upper(),
         "C": 36, "D": 25, "headerOffsets": [9, 58, 115, 203], "startxref": 203,
         "memberHex": member.hex().upper(), "decodedHex": rows.hex().upper(),
         "mediaBox": [0, 0, 612, 792]}
candidate = root / "xref-flate-letter.provenance.json.tmp"
candidate.write_bytes((json.dumps(proof, indent=2) + "\n").encode("utf-8"))
candidate.replace(root / "xref-flate-letter.provenance.json")
print(json.dumps(proof))

# Negative extent vector: same declared25 index bytes plus one extra decoded NUL.
extra_rows = rows + b"\x00"
extra_member = b"\x78\x01\x01\x1a\x00\xe5\xff" + extra_rows + zlib.adler32(extra_rows).to_bytes(4, "big")
extra = (prefix + b"4 0 obj\n<< /Type /XRef /Size 5 /Root 1 0 R /W [1 2 2] /Length 37 /Filter /FlateDecode >>\nstream\n"
         + extra_member + b"\nendstream\nendobj\nstartxref\n203\n%%EOF\n")
assert len(extra_member) == 37 and zlib.decompress(extra_member) == rows + b"\x00"
(root / "xref-flate-extra-byte.pdf").write_bytes(extra)
extra_proof = {"kind": "independent negative exact extent, not a recovery oracle",
               "bytes": len(extra), "sha256": hashlib.sha256(extra).hexdigest().upper(),
               "C": 37, "declaredD": 25, "actualDecoded": 26,
               "decodedHex": extra_rows.hex().upper(), "memberHex": extra_member.hex().upper(),
               "startxref": 203, "negative": "one extra decoded NUL after five complete rows"}
candidate = root / "xref-flate-extra-byte.provenance.json.tmp"
candidate.write_bytes((json.dumps(extra_proof, indent=2) + "\n").encode("utf-8"))
candidate.replace(root / "xref-flate-extra-byte.provenance.json")
print(json.dumps(extra_proof))
