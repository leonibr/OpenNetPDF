"""Independent indirect-length and opaque binary field fixtures for I08-02."""
from pathlib import Path
import hashlib
import json

root = Path(__file__).resolve().parent
prefix = (root / "xref-unfiltered-letter.pdf").read_bytes()[:203]
length_object = b"5 0 obj\n30\nendobj\n"
self_offset = 203 + len(length_object)
rows = bytes.fromhex("000000FFFF 0100090000 01003A0000 0100730000")
rows += b"\1" + self_offset.to_bytes(2, "big") + b"\0\0" + bytes.fromhex("0100CB0000")
assert len(rows) == 30
pdf = prefix + length_object + b"4 0 obj\n<< /Type /XRef /Size 6 /Root 1 0 R /W [1 2 2] /Length 5 0 R >>\nstream\n" + rows
pdf += b"\nendstream\nendobj\nstartxref\n" + str(self_offset).encode("ascii") + b"\n%%EOF\n"

def save(name, data, record):
    record.update(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper())
    for suffix, content in ((".pdf", data), (".provenance.json", (json.dumps(record, indent=2) + "\n").encode("utf-8"))):
        candidate = root / (name + suffix + ".tmp")
        candidate.write_bytes(content)
        candidate.replace(root / (name + suffix))
    print(json.dumps(record))

save("xref-indirect-length", pdf, {"kind": "coherent legal indirect length refusal", "D": 30, "literalHex": rows.hex().upper(),
     "lengthObject": 5, "lengthValue": 30, "lengthObjectOffset": 203, "startxref": self_offset, "Size": 6})

# Unknown payload is uninterpreted: the nine-byte field literally spells endstream.
rows = b"\0" + (0).to_bytes(9, "big") + b"\xff\xff"
for offset in (9, 58, 115, 203):
    rows += b"\1" + offset.to_bytes(9, "big") + b"\0\0"
rows += b"\3endstream\0\0"
assert len(rows) == 72
pdf = prefix + b"4 0 obj\n<< /Type /XRef /Size 6 /Root 1 0 R /Info 5 0 R /W [1 9 2] /Length 72 >>\nstream\n" + rows
pdf += b"\nendstream\nendobj\nstartxref\n203\n%%EOF\n"
save("xref-opaque-endstream", pdf, {"kind": "opaque unknown entry payload contains literal endstream", "D": 72,
     "W": [1, 9, 2], "literalHex": rows.hex().upper(), "startxref": 203, "unknownObject": 5})
