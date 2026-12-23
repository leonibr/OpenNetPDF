"""Worked TIFF2 sample differences over five five-byte xref rows."""
from pathlib import Path
import hashlib
import json
import zlib

root = Path(__file__).resolve().parent
prefix = (root / "xref-unfiltered-letter.pdf").read_bytes()[:203]
reconstructed = bytes.fromhex("00 0000 FFFF 01 0009 0000 01 003A 0000 01 0073 0000 01 00CB 0000")
# High-byte-first row sample differences modulo256, independently worked literals.
predicted = bytes.fromhex("000000FF00 01FF09F700 01FF3AC600 01FF738D00 01FFCB3500")
assert len(predicted) == len(reconstructed) == 25
member = b"\x78\x01\x01\x19\x00\xe6\xff" + predicted + zlib.adler32(predicted).to_bytes(4, "big")
assert len(member) == 36 and zlib.decompress(member) == predicted
data = (prefix + b"4 0 obj\n<< /Type /XRef /Size 5 /Root 1 0 R /W [1 2 2] /Length 36 /Filter /FlateDecode"
        b" /DecodeParms << /Predictor 2 /Columns 5 /Colors 1 /BitsPerComponent 8 >> >>\nstream\n"
        + member + b"\nendstream\nendobj\nstartxref\n203\n%%EOF\n")
(root / "xref-tiff-letter.pdf").write_bytes(data)
proof = {"kind": "independent worked TIFF2 row sample arithmetic",
         "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest().upper(),
         "C": 36, "P": 25, "R": 25, "W": [1, 2, 2], "rowBytes": 5,
         "Columns": 5, "Colors": 1, "BitsPerComponent": 8, "Predictor": 2,
         "predictedHex": predicted.hex().upper(), "reconstructedHex": reconstructed.hex().upper(),
         "memberHex": member.hex().upper(), "startxref": 203, "mediaBox": [0, 0, 612, 792]}
candidate = root / "xref-tiff-letter.provenance.json.tmp"
candidate.write_bytes((json.dumps(proof, indent=2) + "\n").encode("utf-8"))
candidate.replace(root / "xref-tiff-letter.provenance.json")
print(json.dumps(proof))

# Separate fixed terminal controls: one extra row, a partial row, and PNG tag-zero rows.
for name, payload, predictor, output in (
    ("xref-tiff-surplus", predicted + bytes(5), 2, reconstructed + bytes(5)),
    ("xref-tiff-partial", predicted + bytes(1), 2, None),
    ("xref-png-letter", b"".join(b"\0" + reconstructed[i:i + 5] for i in range(0, 25, 5)), 15, reconstructed),
):
    size = len(payload)
    frame = b"\x78\x01\x01" + size.to_bytes(2, "little") + (65535 - size).to_bytes(2, "little") + payload + zlib.adler32(payload).to_bytes(4, "big")
    assert zlib.decompress(frame) == payload
    pdf = (prefix + f"4 0 obj\n<< /Type /XRef /Size 5 /Root 1 0 R /W [1 2 2] /Length {len(frame)} /Filter /FlateDecode /DecodeParms << /Predictor {predictor} /Columns 5 /Colors 1 /BitsPerComponent 8 >> >>\nstream\n".encode("ascii")
           + frame + b"\nendstream\nendobj\nstartxref\n203\n%%EOF\n")
    (root / (name + ".pdf")).write_bytes(pdf)
    record = {"kind": "independent fixed prediction terminal literal", "bytes": len(pdf), "sha256": hashlib.sha256(pdf).hexdigest().upper(),
              "C": len(frame), "P": size, "declaredFinalExtent": 25, "Predictor": predictor, "Columns": 5,
              "predictedHex": payload.hex().upper(), "reconstructedHex": None if output is None else output.hex().upper(), "startxref": 203}
    candidate = root / (name + ".provenance.json.tmp")
    candidate.write_bytes((json.dumps(record, indent=2) + "\n").encode("utf-8"))
    candidate.replace(root / (name + ".provenance.json"))
    print(json.dumps(record))
