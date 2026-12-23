"""Supplemental discarded-row admission and source-refill literals."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
base = (root / "hybrid-compressed-info-revision.pdf").read_bytes()
assert hashlib.sha256(base).hexdigest().upper() == "6490323E026E3A298742328586ACF9623A2EBB4408421C4D00E8FB39BA21EE67"

def save(name, data, receipt):
    receipt.update(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper())
    for suffix, content in ((".pdf", data), (".provenance.json", (json.dumps(receipt, indent=2)+"\n").encode())):
        path = root / (name + suffix)
        candidate = path.with_suffix(path.suffix + ".candidate")
        candidate.write_bytes(content)
        assert candidate.read_bytes() == content
        candidate.replace(path)
    print(json.dumps(receipt))

for mode, extra in (("outside-size", 1), ("large", 1997)):
    first = 9 if extra == 1 else 10
    size = first + extra
    payload = bytes.fromhex("0200000006000001000001C6000001000002670000") + b"\x09\0\0\0\0\0\0" * extra
    data = base[:615] + f"7 0 obj\n<< /Type /XRef /Size {size} /W [1 4 2] /Index [4 1 6 2 {first} {extra}] /Length {len(payload)} >>\nstream\n".encode()
    begin = len(data)
    data += payload + b"\nendstream\nendobj\n"
    primary = len(data)
    data += b"xref\n3 1\n0000000366 00000 n\r\n6 2\n0000000454 00000 n\r\n0000000615 00000 n\r\n"
    data += f"trailer\n<< /Size 8 /Root 1 0 R /Info 4 0 R /Prev 203 /XRefStm 615 >>\nstartxref\n{primary}\n%%EOF\n".encode()
    save("hybrid-boundary-" + mode, data, dict(encodedBegin=begin, encodedEnd=begin+len(payload), latestXref=primary,
        supplementalSize=size, primarySize=8, physicalRows=11+extra, effectiveKeys=7,
        decodedBytes=len(payload), lifetimeContentBytes=len(payload)+83, supplementalRows=3+extra,
        qualification="extra unknown-null rows are local valid IDs, discarded outside latest Size but physically charged"))

original = (root / "stream-info-original.pdf").read_bytes()
assert original.index(b"5 0 obj\n") == 306
changed = original.replace(b" /Length 42 >>", b" /Length 42 /XRefStm 306 >>", 1)
save("hybrid-boundary-standalone-pointer", changed, dict(originalXref=306, pointer=306, expected="UnsupportedFeature/PDF-001/Open", qualification="non-null standalone stream XRefStm remains outside selected scope"))
