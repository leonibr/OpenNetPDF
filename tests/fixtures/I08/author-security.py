"""Independent explicit index field/default literals for I08-02 public controls."""
from pathlib import Path
import hashlib
import json
import zlib

root = Path(__file__).resolve().parent
prefix = (root / "xref-unfiltered-letter.pdf").read_bytes()[:203]
for name, widths, index, literal, disposition in (
    ("xref-default-generation", "0 2 0", " /Index [1 4]", bytes.fromhex("0009 003A 0073 00CB"), "valid four ordinary generation-zero entries"),
    ("xref-free-missing-generation", "1 2 0", "", bytes.fromhex("000000 010009 01003A 010073 0100CB"), "unsupported absent free-entry generation default"),
):
    pdf = (prefix + f"4 0 obj\n<< /Type /XRef /Size 5 /Root 1 0 R /W [{widths}]{index} /Length {len(literal)} >>\nstream\n".encode("ascii")
           + literal + b"\nendstream\nendobj\nstartxref\n203\n%%EOF\n")
    (root / (name + ".pdf")).write_bytes(pdf)
    record = {"kind": "independent worked default-width literal", "bytes": len(pdf), "sha256": hashlib.sha256(pdf).hexdigest().upper(),
              "W": widths, "Index": index, "D": len(literal), "literalHex": literal.hex().upper(), "startxref": 203,
              "disposition": disposition, "ordinaryOffsets": [9, 58, 115, 203]}
    candidate = root / (name + ".provenance.json.tmp")
    candidate.write_bytes((json.dumps(record, indent=2) + "\n").encode("utf-8"))
    candidate.replace(root / (name + ".provenance.json"))
    print(json.dumps(record))

original = (root / "xref-unfiltered-letter.pdf").read_bytes()
front = original[:115]
page = original[115:203]
header = b"4 0 obj\n<< /Type /XRef /Size 5 /Root 1 0 R /W [1 2 2] /Length 25 >>\nstream\n"
ending = b"\nendstream\nendobj\n"
page_offset = len(front) + len(header) + 25 + len(ending)
assert page_offset == 233 and len(front) == 115
rows = bytes.fromhex("000000FFFF 0100090000 01003A0000 0100E90000 0100730000")
pdf = front + header + rows + ending + page + b"startxref\n115\n%%EOF\n"
(root / "xref-page-after-index.pdf").write_bytes(pdf)
record = {"kind": "independent reordered ordinary object topology", "bytes": len(pdf), "sha256": hashlib.sha256(pdf).hexdigest().upper(),
          "D": 25, "literalHex": rows.hex().upper(), "startxref": 115, "ordinaryOffsets": [9, 58, 233, 115], "pageAfterIndex": 233}
candidate = root / "xref-page-after-index.provenance.json.tmp"
candidate.write_bytes((json.dumps(record, indent=2) + "\n").encode("utf-8"))
candidate.replace(root / "xref-page-after-index.provenance.json")
print(json.dumps(record))

square = b"10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n"
assert len(square) == 36
body = bytearray(b"%PDF-1.7\n")
offsets = {}
for number, value in (
    (1, b"<< /Type /Catalog /Pages 2 0 R >>"),
    (2, b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
    (3, b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 5 0 R >>"),
    (5, b"<< /Length 36 >>\nstream\n" + square + b"endstream"),
):
    offsets[number] = len(body)
    body += str(number).encode("ascii") + b" 0 obj\n" + value + b"\nendobj\n"
offsets[4] = len(body)
fields = b"\0\0\0\xff\xff" + b"".join(b"\1" + offsets[i].to_bytes(2, "big") + b"\0\0" for i in range(1, 6))
assert len(fields) == 30
body += b"4 0 obj\n<< /Type /XRef /Size 6 /Root 1 0 R /W [1 2 2] /Length 30 >>\nstream\n" + fields + b"\nendstream\nendobj\nstartxref\n" + str(offsets[4]).encode("ascii") + b"\n%%EOF\n"
pdf = bytes(body)
(root / "xref-shared-content-square.pdf").write_bytes(pdf)
record = {"kind": "independent literal index and six-operator square", "bytes": len(pdf), "sha256": hashlib.sha256(pdf).hexdigest().upper(),
          "D": 30, "contentBytes": 36, "lifetime": 66, "literalHex": fields.hex().upper(), "offsets": offsets,
          "startxref": offsets[4], "contentHex": square.hex().upper(), "mediaBox": [0, 0, 100, 100], "pathBounds": [10, 10, 30, 30]}
candidate = root / "xref-shared-content-square.provenance.json.tmp"
candidate.write_bytes((json.dumps(record, indent=2) + "\n").encode("utf-8"))
candidate.replace(root / "xref-shared-content-square.provenance.json")
print(json.dumps(record))

# Fixed thousand-entry index: five required rows and995 unrelated free descriptors.
rows = b"\0\0\0\0\0\xff\xff" + b"".join(b"\1" + offset.to_bytes(4, "big") + b"\0\0" for offset in (9, 58, 115, 203))
rows += b"\0\0\0\0\0\xff\xff" * 995
assert len(rows) == 7000
frame = b"\x78\x01\x01" + (7000).to_bytes(2, "little") + (65535 - 7000).to_bytes(2, "little") + rows + zlib.adler32(rows).to_bytes(4, "big")
assert len(frame) == 7011 and zlib.decompress(frame) == rows
header = b"4 0 obj\n<< /Type /XRef /Size 1000 /Root 1 0 R /W [1 4 2] /Length 7011 /Filter /FlateDecode >>\nstream\n"
pdf = prefix + header + frame + b"\nendstream\nendobj\nstartxref\n203\n%%EOF\n"
(root / "xref-long-stored-letter.pdf").write_bytes(pdf)
record = {"kind": "independent fixed1000-entry stored member", "bytes": len(pdf), "sha256": hashlib.sha256(pdf).hexdigest().upper(),
          "C": 7011, "D": 7000, "entries": 1000, "W": [1, 4, 2], "startxref": 203,
          "encodedStart": len(prefix) + len(header), "physicalFaultOffset": 4096,
          "rowSha256": hashlib.sha256(rows).hexdigest().upper(), "adler32": f"{zlib.adler32(rows):08X}",
          "requiredOffsets": [9, 58, 115, 203], "freeFillerCount": 995}
candidate = root / "xref-long-stored-letter.provenance.json.tmp"
candidate.write_bytes((json.dumps(record, indent=2) + "\n").encode("utf-8"))
candidate.replace(root / "xref-long-stored-letter.provenance.json")
print(json.dumps(record))
