"""AM original internal measurement literals; no product encoding/decoding oracle."""
from pathlib import Path
import hashlib
import json
import zlib

literal = b"10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n" * 1666 + b"q\n1 0 0 1 0 0 cm\nQ\nn\n"
assert len(literal) == 59997
assert hashlib.sha256(literal).hexdigest().upper() == "A223DF0A6C0639CF735DE96D431CF038BCEB045F47A5CAB5F33835D12A0CABAD"
predicted = bytes((literal[i] - (literal[i-1] if i % 3 else 0)) % 256 for i in range(len(literal)))
member = zlib.compress(predicted)
assert zlib.decompress(member) == predicted
objects = [b"<< /Type /Catalog /Pages 2 0 R >>", b"<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
           b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>",
           b"<< /Length " + str(len(member)).encode() + b" /Filter /FlateDecode /DecodeParms << /Predictor 2 /Colors 1 /BitsPerComponent 8 /Columns 3 >> >>\nstream\n" + member + b"\nendstream"]
pdf = bytearray(b"%PDF-1.7\n"); offsets = []
for number, obj in enumerate(objects, 1):
    offsets.append(len(pdf)); pdf += str(number).encode() + b" 0 obj\n" + obj + b"\nendobj\n"
xref = len(pdf)
pdf += b"xref\n0 5\n0000000000 65535 f \n"
for offset in offsets: pdf += f"{offset:010d} 00000 n \n".encode()
pdf += b"trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n" + str(xref).encode() + b"\n%%EOF\n"
assert len(pdf) <= 262144
root = Path(__file__).parent
(root / "measurement-tiff-dense.pdf").write_bytes(pdf)
receipt = dict(file="measurement-tiff-dense.pdf", bytes=len(pdf), sha256=hashlib.sha256(pdf).hexdigest().upper(),
               objectOffsets=offsets, startxref=xref, C=len(member), P=len(predicted), R=len(literal), rows=19999,
               predictedSha256=hashlib.sha256(predicted).hexdigest().upper(), reconstructedSha256=hashlib.sha256(literal).hexdigest().upper(),
               encodedSha256=hashlib.sha256(member).hexdigest().upper(), adler32=f"{zlib.adler32(predicted):08X}",
               parameters=dict(Predictor=2, Colors=1, BitsPerComponent=8, Columns=3),
               compression=dict(authoring="Python standard-library zlib.compress default", sourceVersion=zlib.ZLIB_VERSION, runtimeVersion=zlib.ZLIB_RUNTIME_VERSION),
               provenance="AM self-authored fixed literal; internal testing permission, distribution license undecided; no Core decoder/writer-derived expectations")
(root / "measurement-tiff-dense-provenance.json").write_text(json.dumps(receipt, indent=2)+"\n", encoding="utf-8")
print(json.dumps(receipt))

# High expansion is a repetitive legal comment, not arbitrary injected PDF syntax.
raw = b"%" + b"A" * 60000 + b"\n10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n"
assert len(raw) == 60038
member = zlib.compress(raw)
assert zlib.decompress(member) == raw
objects[3] = b"<< /Length " + str(len(member)).encode() + b" /Filter /FlateDecode >>\nstream\n" + member + b"\nendstream"
pdf = bytearray(b"%PDF-1.7\n"); offsets = []
for number, obj in enumerate(objects, 1):
    offsets.append(len(pdf)); pdf += str(number).encode() + b" 0 obj\n" + obj + b"\nendobj\n"
xref = len(pdf)
pdf += b"xref\n0 5\n0000000000 65535 f \n"
for offset in offsets: pdf += f"{offset:010d} 00000 n \n".encode()
pdf += b"trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n" + str(xref).encode() + b"\n%%EOF\n"
assert len(pdf) <= 262144
(root / "measurement-expansion-read.pdf").write_bytes(pdf)
receipt = dict(file="measurement-expansion-read.pdf", bytes=len(pdf), sha256=hashlib.sha256(pdf).hexdigest().upper(),
               objectOffsets=offsets, startxref=xref, C=len(member), U=len(raw),
               decodedSha256=hashlib.sha256(raw).hexdigest().upper(), drawingSha256="A9603AE08BCEAD2BAD237DCC9F32BF6C8670BB048BB739D7A0206FEF0A9F18CF",
               encodedSha256=hashlib.sha256(member).hexdigest().upper(), adler32=f"{zlib.adler32(raw):08X}",
               recipe="percent prefix; exactly60000 ASCII A bytes; LF; literal36 drawing",
               compression=dict(authoring="Python standard-library zlib.compress default", sourceVersion=zlib.ZLIB_VERSION, runtimeVersion=zlib.ZLIB_RUNTIME_VERSION),
               provenance="AM self-authored fixed comment/drawing; internal testing permission, distribution license undecided; no product writer/decoder expectations")
(root / "measurement-expansion-read-provenance.json").write_text(json.dumps(receipt, indent=2)+"\n", encoding="utf-8")
print(json.dumps(receipt))

# Incompressible control: fixed xorshift32 seed, printable ASCII in one legal comment.
seed = 0x5A17C9E3
state = seed
comment = bytearray(b"%")
for _ in range(60000):
    state ^= (state << 13) & 0xffffffff
    state ^= state >> 17
    state ^= (state << 5) & 0xffffffff
    state &= 0xffffffff
    comment.append(32 + state % 95)
raw = bytes(comment) + b"\n10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n"
assert len(raw) == 60038
member = zlib.compress(raw)
assert zlib.decompress(member) == raw
objects[3] = b"<< /Length " + str(len(member)).encode() + b" /Filter /FlateDecode >>\nstream\n" + member + b"\nendstream"
pdf = bytearray(b"%PDF-1.7\n"); offsets = []
for number, obj in enumerate(objects, 1):
    offsets.append(len(pdf)); pdf += str(number).encode() + b" 0 obj\n" + obj + b"\nendobj\n"
xref = len(pdf)
pdf += b"xref\n0 5\n0000000000 65535 f \n"
for offset in offsets: pdf += f"{offset:010d} 00000 n \n".encode()
pdf += b"trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n" + str(xref).encode() + b"\n%%EOF\n"
assert len(pdf) <= 262144
(root / "measurement-incompressible-read.pdf").write_bytes(pdf)
receipt = dict(file="measurement-incompressible-read.pdf", bytes=len(pdf), sha256=hashlib.sha256(pdf).hexdigest().upper(),
               objectOffsets=offsets, startxref=xref, C=len(member), U=len(raw),
               decodedSha256=hashlib.sha256(raw).hexdigest().upper(), drawingSha256="A9603AE08BCEAD2BAD237DCC9F32BF6C8670BB048BB739D7A0206FEF0A9F18CF",
               encodedSha256=hashlib.sha256(member).hexdigest().upper(), adler32=f"{zlib.adler32(raw):08X}",
               recipe="xorshift32 seed 0x5A17C9E3; 60000 iterations shifts13/17/5 modulo2^32; ASCII32+state%95; percent prefix, LF, literal36 drawing", seed=seed,
               compression=dict(authoring="Python standard-library zlib.compress default", sourceVersion=zlib.ZLIB_VERSION, runtimeVersion=zlib.ZLIB_RUNTIME_VERSION),
               provenance="AM self-authored fixed comment/drawing; internal testing permission, distribution license undecided; no product writer/decoder expectations")
(root / "measurement-incompressible-read-provenance.json").write_text(json.dumps(receipt, indent=2)+"\n", encoding="utf-8")
print(json.dumps(receipt))

# PNG encoding is independently authored byte arithmetic over the same literal R.
png = bytearray()
previous = bytes(3)
for row_index in range(19999):
    row = literal[row_index*3:row_index*3+3]
    tag = row_index % 5
    png.append(tag)
    for column, value in enumerate(row):
        left = row[column-1] if column else 0
        upper = previous[column]
        corner = previous[column-1] if column else 0
        estimate = left + upper - corner
        distances = [abs(estimate-left), abs(estimate-upper), abs(estimate-corner)]
        paeth = [left, upper, corner][distances.index(min(distances))]
        prediction = [0, left, upper, (left+upper)//2, paeth][tag]
        png.append((value-prediction) % 256)
    previous = row
member = zlib.compress(png)
assert len(png) == 79996 and zlib.decompress(member) == png
objects[3] = (b"<< /Length " + str(len(member)).encode() + b" /Filter /FlateDecode /DecodeParms << /Predictor 15 /Colors 1 /BitsPerComponent 8 /Columns 3 >> >>\nstream\n" + member + b"\nendstream")
pdf = bytearray(b"%PDF-1.7\n"); offsets = []
for number, obj in enumerate(objects, 1):
    offsets.append(len(pdf)); pdf += str(number).encode() + b" 0 obj\n" + obj + b"\nendobj\n"
xref = len(pdf)
pdf += b"xref\n0 5\n0000000000 65535 f \n"
for offset in offsets: pdf += f"{offset:010d} 00000 n \n".encode()
pdf += b"trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n" + str(xref).encode() + b"\n%%EOF\n"
assert len(pdf) <= 262144
(root / "measurement-png-mixed-dense.pdf").write_bytes(pdf)
receipt = dict(file="measurement-png-mixed-dense.pdf", bytes=len(pdf), sha256=hashlib.sha256(pdf).hexdigest().upper(),
               objectOffsets=offsets, startxref=xref, C=len(member), P=len(png), R=len(literal), rows=19999,
               predictedSha256=hashlib.sha256(png).hexdigest().upper(), reconstructedSha256=hashlib.sha256(literal).hexdigest().upper(),
               encodedSha256=hashlib.sha256(member).hexdigest().upper(), adler32=f"{zlib.adler32(png):08X}",
               parameters=dict(Predictor=15, Colors=1, BitsPerComponent=8, Columns=3), tags="row index modulo 5; all five algorithms",
               compression=dict(authoring="Python standard-library zlib.compress default", sourceVersion=zlib.ZLIB_VERSION, runtimeVersion=zlib.ZLIB_RUNTIME_VERSION),
               provenance="AM self-authored fixed literal and independent PNG byte arithmetic; internal testing permission, distribution license undecided; no Core decoder/writer-derived expectations")
(root / "measurement-png-mixed-dense-provenance.json").write_text(json.dumps(receipt, indent=2)+"\n", encoding="utf-8")
print(json.dumps(receipt))
