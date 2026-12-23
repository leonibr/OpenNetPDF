"""A valid unrelated literal string is not a revision-envelope boundary."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
original = (root / "stream-info-original.pdf").read_bytes()
assert len(original) == 473 and original.endswith(b"startxref\n306\n%%EOF\n")
body = b"4 0 obj\n<< /Title <FEFF" + "Latest revision".encode("utf-16-be").hex().upper().encode() + b"> >>\nendobj\n"
data = original + body
unrelated = len(data)
data += b"7 0 obj\n(An unrelated string\nstartxref\n0\n%%EOF\n)\nendobj\n"
latest = len(data)
data += b"xref\n4 1\n0000000473 00000 n\r\n7 1\n" + f"{unrelated:010d} 00000 n\r\n".encode()
data += f"trailer\n<< /Size 8 /Root 1 0 R /Info 4 0 R /Prev 306 >>\nstartxref\n{latest}\n%%EOF\n".encode()


def atomic(path, content):
    temporary = path.with_suffix(path.suffix + ".candidate")
    temporary.write_bytes(content)
    assert temporary.read_bytes() == content
    temporary.replace(path)


atomic(root / "stream-marker-string-revision.pdf", data)
receipt = {
    "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest().upper(),
    "originalBytes": 473, "originalXref": 306, "originalStartxref": 453, "originalEof": 467,
    "replacementInfo": 473, "unrelatedStringObject": unrelated, "latestXref": latest,
    "decoyPointer": 0, "latestSize": 8, "physicalRows": 8, "effectiveKeys": 7,
    "title": "Latest revision", "box": [0, 0, 120, 140],
    "qualification": "marker bytes belong to unrelated object7 literal syntax, not a trailer",
}
atomic(root / "stream-marker-string-revision.provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())
print(json.dumps(receipt))

# Matching pointers are still body syntax, even if a raw candidate happens to
# name the real predecessor. These variants retain the independent base bytes.
for kind in ("matching-string", "matching-stream"):
    marker = b"An unrelated body\nstartxref\n306\n%%EOF\n"
    data = original + body
    unrelated = len(data)
    if kind == "matching-string":
        data += b"7 0 obj\n(" + marker + b")\nendobj\n"
    else:
        data += f"7 0 obj\n<< /Length {len(marker)} >>\nstream\n".encode() + marker + b"endstream\nendobj\n"
    latest = len(data)
    data += b"xref\n4 1\n0000000473 00000 n\r\n7 1\n" + f"{unrelated:010d} 00000 n\r\n".encode()
    data += f"trailer\n<< /Size 8 /Root 1 0 R /Info 4 0 R /Prev 306 >>\nstartxref\n{latest}\n%%EOF\n".encode()
    name = f"stream-marker-{kind}-revision"
    atomic(root / f"{name}.pdf", data)
    variant = dict(receipt, bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
                   latestXref=latest, decoyPointer=306, bodyKind=kind,
                   qualification="matching pointer is opaque body syntax, not an envelope")
    if kind == "matching-stream":
        variant["encodedLength"] = len(marker)
    atomic(root / f"{name}.provenance.json", (json.dumps(variant, indent=2) + "\n").encode())
    print(json.dumps(variant))
