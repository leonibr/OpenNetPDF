"""Ignored supplementary Prev values retain normal syntax but no chronological edge."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
base = (root / "hybrid-compressed-info-revision.pdf").read_bytes()
assert hashlib.sha256(base).hexdigest().upper() == "6490323E026E3A298742328586ACF9623A2EBB4408421C4D00E8FB39BA21EE67"
prefix = base[:615]
payload = b"\x02\x00\x00\x00\x06\x00\x00\x01\x00\x00\x01\xC6\x00\x00\x01\x00\x00\x02\x67\x00\x00"
for mode, value in (("null", "null"), ("equal", "203"), ("self", "615"),
                    ("outside", "99999999"), ("name", "/Ignored"),
                    ("reference", "1 0 R"), ("array", "[1 2]")):
    data = prefix + f"7 0 obj\n<< /Type /XRef /Size 8 /W [1 4 2] /Index [4 1 6 2] /Length 21 /Prev {value} >>\nstream\n".encode()
    begin = len(data)
    data += payload + b"\nendstream\nendobj\n"
    primary = len(data)
    data += b"xref\n3 1\n0000000366 00000 n\r\n6 2\n0000000454 00000 n\r\n0000000615 00000 n\r\n"
    data += f"trailer\n<< /Size 8 /Root 1 0 R /Info 4 0 R /Prev 203 /XRefStm 615 >>\nstartxref\n{primary}\n%%EOF\n".encode()
    receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
                   originalBytes=366, originalXref=203, prefixBytes=615,
                   supplementalXref=615, supplementalPrev=value, primaryPrev=203,
                   encodedBegin=begin, C=21, D=21, latestXref=primary,
                   physicalRows=11, effectiveKeys=7, expectedTitle="Latest revision",
                   expectedBox=[0, 0, 120, 140],
                   qualification="Table17 ignored field; normal syntactic parse only, no range/type/reference/cycle validation and no external-oracle claim")
    for suffix, content in ((".pdf", data), (".provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())):
        path = root / ("hybrid-supp-prev-" + mode + suffix)
        temporary = path.with_suffix(path.suffix + ".candidate")
        temporary.write_bytes(content)
        assert temporary.read_bytes() == content
        temporary.replace(path)
    print(json.dumps(receipt))
