"""Meaningful primary XRefStm edges retain typed range and repeated-target guards."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
base = (root / "hybrid-compressed-info-revision.pdf").read_bytes()
assert hashlib.sha256(base).hexdigest().upper() == "6490323E026E3A298742328586ACF9623A2EBB4408421C4D00E8FB39BA21EE67"
prefix = base[:734]
rows = b"xref\n3 1\n0000000366 00000 n\r\n6 2\n0000000454 00000 n\r\n0000000615 00000 n\r\n"
for mode, pointer, previous, expected in (
    ("wrong-type", "/Invalid", "203", "MalformedInput"),
    ("negative", "-1", "203", "MalformedInput"),
    ("outside", "99999999", "203", "MalformedInput"),
    ("self", "734", "203", "MalformedInput"),
    ("indirect", "7 0 R", "203", "UnsupportedFeature"),
    ("repeated", "615", "615", "MalformedInput"),
    ("main", "615", None, "UnsupportedFeature"),
    ("wrong-known-section", "203", "203", "MalformedInput")):
    prev = "" if previous is None else " /Prev " + previous
    data = prefix + rows + f"trailer\n<< /Size 8 /Root 1 0 R /Info 4 0 R{prev} /XRefStm {pointer} >>\nstartxref\n734\n%%EOF\n".encode()
    receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
                   unchangedPrefixBytes=734, latestXref=734, xrefStm=pointer, primaryPrev=previous,
                   expected=expected + "/PDF-001/Open", mode=mode,
                   qualification="intentional refusal; repeated points primaryPrev and XRefStm to same meaningful615 target; main/indirect selectedUnsupported")
    for suffix, content in ((".pdf", data), (".provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())):
        path = root / ("hybrid-pointer-" + mode + suffix)
        temporary = path.with_suffix(path.suffix + ".candidate")
        temporary.write_bytes(content)
        assert temporary.read_bytes() == content
        temporary.replace(path)
    print(json.dumps(receipt))
