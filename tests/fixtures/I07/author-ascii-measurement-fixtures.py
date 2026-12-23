"""Independent fixed reader literals; no product encoder or decoder oracle."""
from pathlib import Path
import base64
import hashlib
import json
import zlib

root = Path(__file__).parent
literal = b"10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n" * 1666 + b"q\n1 0 0 1 0 0 cm\nQ\nn\n"
assert len(literal) == 59997
assert hashlib.sha256(literal).hexdigest().upper() == "A223DF0A6C0639CF735DE96D431CF038BCEB045F47A5CAB5F33835D12A0CABAD"

def emit(workload, encoded, filters, stages, recipe):
    declaration = b"" if not filters else (b" /Filter /" + filters[0].encode() if len(filters) == 1 else
        b" /Filter [" + b" ".join(b"/" + f.encode() for f in filters) + b"] /DecodeParms [" + b" ".join(b"null" for f in filters) + b"]")
    objects = [b"<< /Type /Catalog /Pages 2 0 R >>", b"<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
               b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>",
               b"<< /Length " + str(len(encoded)).encode() + declaration + b" >>\nstream\n" + encoded + b"\nendstream"]
    pdf = bytearray(b"%PDF-1.7\n")
    offsets = []
    for number, obj in enumerate(objects, 1):
        offsets.append(len(pdf))
        pdf += str(number).encode() + b" 0 obj\n" + obj + b"\nendobj\n"
    xref = len(pdf)
    pdf += b"xref\n0 5\n0000000000 65535 f \n"
    for offset in offsets:
        pdf += f"{offset:010d} 00000 n \n".encode()
    pdf += b"trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n" + str(xref).encode() + b"\n%%EOF\n"
    assert len(pdf) <= 262144
    name = f"measurement-{workload}.pdf"
    (root / name).write_bytes(pdf)
    receipt = dict(file=name, bytes=len(pdf), sha256=hashlib.sha256(pdf).hexdigest().upper(),
                   objectOffsets=offsets, startxref=xref, C=len(encoded), U=59997, filters=filters, stageBytes=stages,
                   encodedSha256=hashlib.sha256(encoded).hexdigest().upper(),
                   decodedSha256=hashlib.sha256(literal).hexdigest().upper(), operators=10000, recipe=recipe,
                   provenance="Self-authored independent literal and standard-library inverse; no product expected bytes")
    (root / f"measurement-{workload}-provenance.json").write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(receipt))

emit("plain-dense", literal, [], [], "1666 six-command squares then q/identity cm/Q/n; absent Info and empty Resources")
hex_encoded = literal.hex().upper().encode() + b">"
assert len(hex_encoded) == 119995 and bytes.fromhex(hex_encoded[:-1].decode()) == literal
emit("hex-dense", hex_encoded, ["ASCIIHexDecode"], [59997], "Two uppercase digits per dense literal byte then >")
a85_encoded = base64.a85encode(literal, adobe=False, wrapcol=0, pad=False) + b"~>"
assert len(a85_encoded) == 74999 and b"z" not in a85_encoded
assert base64.a85decode(a85_encoded[:-2], adobe=False) == literal
emit("a85-dense", a85_encoded, ["ASCII85Decode"], [59997], "14999 full five-digit groups, final two digits, then ~>; no z")
inner = zlib.compress(literal)
outer = zlib.compress(inner)
assert len(inner) == 240 and len(outer) == 84
assert zlib.decompress(outer) == inner and zlib.decompress(inner) == literal
chain_encoded = outer.hex().upper().encode() + b">"
emit("hex-flate-flate-dense", chain_encoded, ["ASCIIHexDecode", "FlateDecode", "FlateDecode"],
     [84, 240, 59997], "Uppercase hex→independent zlib outer→independent zlib inner→dense literal; aligned null slots")
members = dict(zlibSourceVersion=zlib.ZLIB_VERSION, zlibRuntimeVersion=zlib.ZLIB_RUNTIME_VERSION,
               innerBytes=len(inner), outerBytes=len(outer),
               innerSha256=hashlib.sha256(inner).hexdigest().upper(), outerSha256=hashlib.sha256(outer).hexdigest().upper(),
               innerHex=inner.hex(), outerHex=outer.hex(),
               innerAdler32=f"{zlib.adler32(literal):08X}", outerAdler32=f"{zlib.adler32(inner):08X}")
(root / "measurement-chain-members-provenance.json").write_text(json.dumps(members, indent=2) + "\n", encoding="utf-8")
double_hex = hex_encoded.hex().upper().encode() + b">"
assert len(double_hex) == 239991
assert bytes.fromhex(double_hex[:-1].decode()) == hex_encoded
emit("intermediate-limit", double_hex, ["ASCIIHexDecode", "ASCIIHexDecode"], [119995, 59997],
     "Two independently inverted hex layers; stage cap65536 refuses first119995 while final59997 would fit")
