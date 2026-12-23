"""Supplement-local physical guards and ignored supplemental document fields."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
base = (root / "hybrid-compressed-info-revision.pdf").read_bytes()
assert hashlib.sha256(base).hexdigest().upper() == "6490323E026E3A298742328586ACF9623A2EBB4408421C4D00E8FB39BA21EE67"
prefix = base[:615]
ordinary_rows = [(2, 6, 0), (1, 454, 0), (1, 615, 0)]
for mode in ("wrong-type", "lone-cr", "endstream", "self-offset", "self-generation", "duplicate-ranges", "short-length", "ignored-fields"):
    rows = ordinary_rows.copy()
    if mode == "self-offset":
        rows[2] = (1, 616, 0)
    if mode == "self-generation":
        rows[2] = (1, 615, 1)
    payload = b"".join(bytes([kind]) + offset.to_bytes(4, "big") + generation.to_bytes(2, "big") for kind, offset, generation in rows)
    type_name = "ObjStm" if mode == "wrong-type" else "XRef"
    index = "[4 1 4 2]" if mode == "duplicate-ranges" else "[4 1 6 2]"
    length = 20 if mode == "short-length" else 21
    size = 10 if mode == "ignored-fields" else 8
    fields = " /Root 2 0 R /Info 1 0 R" if mode == "ignored-fields" else ""
    data = prefix + f"7 0 obj\n<< /Type /{type_name} /Size {size} /W [1 4 2] /Index {index} /Length {length}{fields} >>\nstream".encode()
    data += b"\r" if mode == "lone-cr" else b"\n"
    begin = len(data)
    data += payload + (b"\nendstreXm\nendobj\n" if mode == "endstream" else b"\nendstream\nendobj\n")
    primary = len(data)
    data += b"xref\n3 1\n0000000366 00000 n\r\n6 2\n0000000454 00000 n\r\n0000000615 00000 n\r\n"
    data += f"trailer\n<< /Size 8 /Root 1 0 R /Info 4 0 R /Prev 203 /XRefStm 615 >>\nstartxref\n{primary}\n%%EOF\n".encode()
    receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
                   unchangedPrefixBytes=615, supplementalXref=615, latestXref=primary,
                   encodedBegin=begin, payloadHex=payload.hex().upper(), declaredLength=length,
                   supplementalSize=size, primarySize=8, fields=fields, mode=mode,
                   expected="Latest revision; box120x140" if mode == "ignored-fields" else "MalformedInput/PDF-001/Open",
                   qualification="negative profiles no validity claim; duplicate overlapping Index range rejected before decoding; ignoredfields is positive primary-authority control")
    for suffix, content in ((".pdf", data), (".provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())):
        path = root / ("hybrid-local-" + mode + suffix)
        temporary = path.with_suffix(path.suffix + ".candidate")
        temporary.write_bytes(content)
        assert temporary.read_bytes() == content
        temporary.replace(path)
    print(json.dumps(receipt))
