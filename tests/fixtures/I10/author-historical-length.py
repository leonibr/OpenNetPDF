"""Independent opaque stream Length belongs to its historical descriptor view."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
prefix = (root / "stream-info-original.pdf").read_bytes()[:306]
marker = b"opaque\nstartxref\n"  # append the actual known xref below


def atomic(path, data):
    candidate = path.with_suffix(path.suffix + ".candidate")
    candidate.write_bytes(data)
    assert candidate.read_bytes() == data
    candidate.replace(path)


# Fixed-width decimal Length avoids circular layout dependence on its value.
length_offset = len(prefix)
length_object = b"8 0 obj\n0000000038\nendobj\n"
xref = len(prefix) + len(length_object)
marker = b"opaque\nstartxref\n" + str(xref).encode() + b"\n%%EOF\nendstream\n"
length_object = b"8 0 obj\n" + f"{len(marker):010d}".encode() + b"\nendobj\n"
assert len(prefix) + len(length_object) == xref

for kind in ("direct", "ordinary", "compressed", "large-literal"):
    base = prefix + length_object
    actual_xref = xref
    actual_marker = marker
    if kind == "compressed":
        # Object8's integer is a selected value in historical ordinary container9.
        decoded = b"8 0 37"
        base = prefix + b"9 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length 6 >>\nstream\n" + decoded + b"\nendstream\nendobj\n"
        actual_xref = len(base)
        actual_marker = b"opaque\nstartxref\n" + str(actual_xref).encode() + b"\n%%EOF\nendstream\n"
        assert len(actual_marker) == 37
    count = 63 if kind == "compressed" else 56
    size = 10 if kind == "compressed" else 9
    dictionary = f"5 0 obj\n<< /Type /XRef /Size {size} /Root 1 0 R /Info 4 0 R /W [1 4 2] /Index [0 6 7 {3 if kind == 'compressed' else 2}] /Length {count} >>\nstream\n".encode()
    stream_offset = actual_xref + len(dictionary) + count + len(b"\nendstream\nendobj\n")
    fields = [(0, 0, 65535), (1, 9, 0), (1, 58, 0), (1, 115, 0), (1, 203, 0),
              (1, actual_xref, 0), (1, stream_offset, 0),
              (2, 9, 0) if kind == "compressed" else (1, length_offset, 0)]
    if kind == "compressed":
        fields.append((1, 306, 0))
    payload = b"".join(bytes([t]) + a.to_bytes(4, "big") + b.to_bytes(2, "big") for t, a, b in fields)
    data = base + dictionary + payload + b"\nendstream\nendobj\n"
    assert len(data) == stream_offset
    length_syntax = str(len(marker)).encode() if kind == "direct" else b"8 0 R"
    if kind == "large-literal":
        data += b"7 0 obj\n(" + b"A" * 8200 + b"\n" + actual_marker + b")\nendobj\n"
    else:
        data += b"7 0 obj\n<< /Length " + length_syntax + b" >>\nstream\n" + actual_marker + b"endstream\nendobj\n"
    tail = len(data)
    data += f"startxref\n{actual_xref}\n%%EOF\n".encode()
    original_bytes = len(data)
    info = len(data)
    data += b"4 0 obj\n<< /Title <FEFF" + "Latest revision".encode("utf-16-be").hex().upper().encode() + b"> >>\nendobj\n"
    latest_length = len(data)
    data += b"8 0 obj\n1\nendobj\n"
    latest = len(data)
    data += b"xref\n4 1\n" + f"{info:010d} 00000 n\r\n".encode()
    data += b"8 1\n" + f"{latest_length:010d} 00000 n\r\n".encode()
    data += f"trailer\n<< /Size {size} /Root 1 0 R /Info 4 0 R /Prev {actual_xref} >>\nstartxref\n{latest}\n%%EOF\n".encode()
    name = f"stream-historical-{kind}-length-revision"
    atomic(root / f"{name}.pdf", data)
    receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
                   xref=actual_xref, payloadLength=count, opaqueObject=stream_offset, encodedLength=len(actual_marker),
                   historicalLengthObject=length_offset, latestLengthObject=latest_length,
                   latestLength=1, originalTail=tail, originalBytes=original_bytes,
                   latestXref=latest, physicalRows=11 if kind == "compressed" else 10,
                   effectiveKeys=9 if kind == "compressed" else 8,
                   qualification="opaque matching markers precede true old envelope; later Length8 replacement must not be used")
    atomic(root / f"{name}.provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())
    print(json.dumps(receipt))
    if kind == "direct":
        malformed = bytearray(data)
        eol = data.index(b"stream\n", stream_offset) + len(b"stream")
        assert malformed[eol] == 10
        malformed[eol] = 13
        atomic(root / "stream-historical-lone-cr-revision.pdf", malformed)
        negative = dict(receipt, sha256=hashlib.sha256(malformed).hexdigest().upper(),
                        mutatedByte=eol, qualification="opaque stream keyword is followed by forbidden lone CR")
        atomic(root / "stream-historical-lone-cr-revision.provenance.json", (json.dumps(negative, indent=2) + "\n").encode())

# Intentional negative: a historical Length container's encoded extent crosses
# its revision envelope. Its first integer member is otherwise parseable; the
# second, unrequested member occupies the remaining opaque decoded tail.
container_header = b"9 0 obj\n<< /Type /ObjStm /N 2 /First 9 /Length 0000000000 >>\nstream\n"
encoded_begin = 306 + len(container_header)
base = prefix + container_header + b"8 0 10 3 37\n"
cross_xref = len(base)
cross_marker = b"opaque\nstartxref\n" + str(cross_xref).encode() + b"\n%%EOF\nendstream\n"
assert len(cross_marker) == 37
dictionary = b"5 0 obj\n<< /Type /XRef /Size 10 /Root 1 0 R /Info 4 0 R /W [1 4 2] /Index [0 6 7 3] /Length 63 >>\nstream\n"
opaque = cross_xref + len(dictionary) + 63 + len(b"\nendstream\nendobj\n")
fields = [(0, 0, 65535), (1, 9, 0), (1, 58, 0), (1, 115, 0), (1, 203, 0),
          (1, cross_xref, 0), (1, opaque, 0), (2, 9, 0), (1, 306, 0)]
payload = b"".join(bytes([t]) + a.to_bytes(4, "big") + b.to_bytes(2, "big") for t, a, b in fields)
data = base + dictionary + payload + b"\nendstream\nendobj\n"
data += b"7 0 obj\n<< /Length 8 0 R >>\nstream\n" + cross_marker + b"endstream\nendobj\n"
tail = len(data)
data += f"startxref\n{cross_xref}\n%%EOF\n".encode()
encoded_length = len(data) - encoded_begin
data = data.replace(b"/Length 0000000000", f"/Length {encoded_length:010d}".encode(), 1)
data += b"endstream\nendobj\n"
info = len(data)
data += b"4 0 obj\n<< /Title <FEFF" + "Latest revision".encode("utf-16-be").hex().upper().encode() + b"> >>\nendobj\n"
new_length = len(data)
data += b"8 0 obj\n1\nendobj\n"
latest = len(data)
data += b"xref\n4 1\n" + f"{info:010d} 00000 n\r\n8 1\n{new_length:010d} 00000 n\r\n".encode()
data += f"trailer\n<< /Size 10 /Root 1 0 R /Info 4 0 R /Prev {cross_xref} >>\nstartxref\n{latest}\n%%EOF\n".encode()
name = "stream-historical-compressed-cross-tail-revision"
atomic(root / f"{name}.pdf", data)
negative = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
                xref=cross_xref, opaqueObject=opaque, originalTail=tail,
                container=306, encodedBegin=encoded_begin, encodedLength=encoded_length,
                encodedEnd=encoded_begin+encoded_length, latestXref=latest,
                qualification="intentional invalid ObjStm encoded extent extends beyond historical startxref and EOF")
atomic(root / f"{name}.provenance.json", (json.dumps(negative, indent=2) + "\n").encode())
print(json.dumps(negative))
