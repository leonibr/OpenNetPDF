"""Independent stored-Flate supplemental rows; no runtime encoder oracle."""
import hashlib
import json
import struct
import zlib
from pathlib import Path

root = Path(__file__).resolve().parent
base = (root / "hybrid-compressed-info-revision.pdf").read_bytes()
assert hashlib.sha256(base).hexdigest().upper() == "6490323E026E3A298742328586ACF9623A2EBB4408421C4D00E8FB39BA21EE67"
rows = bytes.fromhex("0200000006000001000001C6000001000002670000")
assert len(rows) == 21
for mode in ("flate", "png"):
    predicted = rows if mode == "flate" else b"".join(b"\0" + rows[n:n+7] for n in range(0, 21, 7))
    encoded = b"\x78\x01\x01" + struct.pack("<HH", len(predicted), 65535-len(predicted)) + predicted + struct.pack(">I", zlib.adler32(predicted))
    inverse = zlib.decompressobj()
    assert inverse.decompress(encoded) + inverse.flush() == predicted
    assert inverse.eof and not inverse.unused_data and not inverse.unconsumed_tail
    params = " /DecodeParms << /Predictor 12 /Columns 7 >>" if mode == "png" else ""
    data = base[:615] + f"7 0 obj\n<< /Type /XRef /Size 8 /W [1 4 2] /Index [4 1 6 2] /Filter /FlateDecode{params} /Length {len(encoded)} >>\nstream\n".encode()
    begin = len(data)
    data += encoded + b"\nendstream\nendobj\n"
    primary = len(data)
    data += b"xref\n3 1\n0000000366 00000 n\r\n6 2\n0000000454 00000 n\r\n0000000615 00000 n\r\n"
    data += f"trailer\n<< /Size 8 /Root 1 0 R /Info 4 0 R /Prev 203 /XRefStm 615 >>\nstartxref\n{primary}\n%%EOF\n".encode()
    receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(), encodedBegin=begin,
        encodedBytes=len(encoded), predictedBytes=len(predicted), reconstructedBytes=21,
        payloadHex=rows.hex().upper(), predictedHex=predicted.hex().upper(), encodedHex=encoded.hex().upper(),
        latestXref=primary, supplementalXref=615, physicalRows=11, effectiveKeys=7,
        expectedTitle="Latest revision", lifetimeContentBytes=len(predicted)+(21 if mode == "png" else 0)+83)
    for suffix, content in ((".pdf", data), (".provenance.json", (json.dumps(receipt, indent=2)+"\n").encode())):
        path = root / ("hybrid-filtered-" + mode + suffix)
        candidate = path.with_suffix(path.suffix + ".candidate")
        candidate.write_bytes(content)
        assert candidate.read_bytes() == content
        candidate.replace(path)
    print(json.dumps(receipt))
    broken = bytearray(data)
    broken[begin + len(encoded) - 1] ^= 1
    corrupted = dict(receipt, sha256=hashlib.sha256(broken).hexdigest().upper(), mutationOffset=begin+len(encoded)-1,
        originalEncodedHex=encoded.hex().upper(), encodedHex=bytes(broken[begin:begin+len(encoded)]).hex().upper(),
        qualification="intentional malformed Adler trailer; no validity oracle")
    for suffix, content in ((".pdf", bytes(broken)), (".provenance.json", (json.dumps(corrupted, indent=2)+"\n").encode())):
        path = root / ("hybrid-filtered-" + mode + "-checksum" + suffix)
        candidate = path.with_suffix(path.suffix + ".candidate")
        candidate.write_bytes(content)
        assert candidate.read_bytes() == content
        candidate.replace(path)
    print(json.dumps(corrupted))
