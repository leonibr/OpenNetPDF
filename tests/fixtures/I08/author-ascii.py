"""Independent standard-library ASCII85 encoding of worked five-row index literals."""
from pathlib import Path
import base64
import hashlib
import json
import zlib

root = Path(__file__).resolve().parent
prefix = (root / "xref-unfiltered-letter.pdf").read_bytes()[:203]
literal = bytes.fromhex("00 0000 FFFF 01 0009 0000 01 003A 0000 01 0073 0000 01 00CB 0000")
encoded = base64.a85encode(literal, adobe=False, pad=False) + b"~>"
assert base64.a85decode(encoded[:-2], adobe=False) == literal
pdf = (prefix + f"4 0 obj\n<< /Type /XRef /Size 5 /Root 1 0 R /W [1 2 2] /Length {len(encoded)} /Filter /ASCII85Decode >>\nstream\n".encode("ascii")
       + encoded + b"\nendstream\nendobj\nstartxref\n203\n%%EOF\n")
(root / "xref-ascii85-letter.pdf").write_bytes(pdf)
proof = {"kind": "independent stdlib ASCII85 over worked index literal", "bytes": len(pdf), "sha256": hashlib.sha256(pdf).hexdigest().upper(),
         "C": len(encoded), "D": 25, "literalHex": literal.hex().upper(), "encodedAscii": encoded.decode("ascii"), "startxref": 203,
         "W": [1, 2, 2], "Size": 5, "mediaBox": [0, 0, 612, 792]}
candidate = root / "xref-ascii85-letter.provenance.json.tmp"
candidate.write_bytes((json.dumps(proof, indent=2) + "\n").encode("utf-8"))
candidate.replace(root / "xref-ascii85-letter.provenance.json")
print(json.dumps(proof))

member = b"\x78\x01\x01\x19\x00\xe6\xff" + literal + zlib.adler32(literal).to_bytes(4, "big")
assert len(member) == 36 and zlib.decompress(member) == literal
outer = member.hex().upper().encode("ascii") + b">"
chain_pdf = (prefix + b"4 0 obj\n<< /Type /XRef /Size 5 /Root 1 0 R /W [1 2 2] /Length 73 /Filter [/ASCIIHexDecode /FlateDecode] /DecodeParms [null null] >>\nstream\n"
             + outer + b"\nendstream\nendobj\nstartxref\n203\n%%EOF\n")
(root / "xref-hex-flate-letter.pdf").write_bytes(chain_pdf)
chain_proof = {"kind": "independent hex over fixed stored zlib index literal", "bytes": len(chain_pdf),
               "sha256": hashlib.sha256(chain_pdf).hexdigest().upper(), "C": 73, "stageOutputs": [36, 25], "lifetime": 61,
               "memberHex": member.hex().upper(), "literalHex": literal.hex().upper(), "startxref": 203}
candidate = root / "xref-hex-flate-letter.provenance.json.tmp"
candidate.write_bytes((json.dumps(chain_proof, indent=2) + "\n").encode("utf-8"))
candidate.replace(root / "xref-hex-flate-letter.provenance.json")
print(json.dumps(chain_proof))
