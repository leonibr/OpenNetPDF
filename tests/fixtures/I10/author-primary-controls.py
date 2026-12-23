"""Typed negative latest trailer controls preserve the independently authored prefix."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
base = (root / "classic-info-revision.pdf").read_bytes()
assert len(base) == 681 and base[576:580] == b"xref"
prefix, trailer = base[:576], base[576:]
cases = {
    "missing-root": (b" /Root 1 0 R", b"", "MalformedInput"),
    "wrong-root": (b"/Root 1 0 R", b"/Root /Catalog", "MalformedInput"),
    "zero-size": (b"/Size 5", b"/Size 0", "MalformedInput"),
    "wrong-size": (b"/Size 5", b"/Size /Five", "MalformedInput"),
    "negative-prev": (b"/Prev 306", b"/Prev -1", "MalformedInput"),
    "outside-prev": (b"/Prev 306", b"/Prev 99999", "MalformedInput"),
    "self-prev": (b"/Prev 306", b"/Prev 576", "MalformedInput"),
    "indirect-prev": (b"/Prev 306", b"/Prev 1 0 R", "UnsupportedFeature"),
}


def atomic(path, data):
    candidate = path.with_suffix(path.suffix + ".candidate")
    candidate.write_bytes(data)
    assert candidate.read_bytes() == data
    candidate.replace(path)


for kind, (before, after, code) in cases.items():
    assert trailer.count(before) == 1
    data = prefix + trailer.replace(before, after)
    name = f"classic-primary-{kind}"
    atomic(root / f"{name}.pdf", data)
    receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
                   preservedPrefixBytes=576, originalXref=306, latestXref=576,
                   before=before.decode(), after=after.decode(), expectedCode=code,
                   qualification="intentional typed bootstrap refusal; no tolerant validity oracle claim")
    atomic(root / f"{name}.provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())
    print(json.dumps(receipt))

extra = {}
extra["wrong-prev-section"] = base.replace(b"/Prev 306", b"/Prev 9")
older_start = base.index(b"startxref\n306\n")
extra["older-pointer-mismatch"] = base[:older_start] + base[older_start:].replace(b"startxref\n306\n", b"startxref\n305\n", 1)
older_eof = base.index(b"%%EOF")
extra["older-eof-mismatch"] = base[:older_eof] + b"%%EOX" + base[older_eof+5:]
filtered = (root / "stream-flate-info-revision.pdf").read_bytes()
corrupted = bytearray(filtered)
assert filtered[707:709] == b"\x78\x01"
corrupted[731] ^= 1
extra["filtered-checksum"] = bytes(corrupted)
extra["missing-size"] = base[:576] + base[576:].replace(b" /Size 5", b"")
assert base[395:415] == b"0000000203 00000 n\r\n"
truncated = base[:395] + base[415:]
assert truncated[556:560] == b"xref"
truncated = truncated[:556] + truncated[556:].replace(b"0000000481", b"0000000461").replace(b"startxref\n576\n", b"startxref\n556\n")
extra["truncated-older-rows"] = truncated
addition = b" /Prev 0000000000"
new_latest = 576 + len(addition)
original = base[:481].replace(b"trailer\n<<", b"trailer\n<<" + addition, 1)
original = original.replace(b"/Prev 0000000000", f"/Prev {new_latest:010d}".encode())
appended = base[481:576]
latest_part = base[576:].replace(b"0000000481", f"{481+len(addition):010d}".encode())
latest_part = latest_part.replace(b"startxref\n576\n", f"startxref\n{new_latest}\n".encode())
extra["two-primary-cycle"] = original + appended + latest_part
for kind, data in extra.items():
    name = f"primary-framing-{kind}"
    atomic(root / f"{name}.pdf", data)
    receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
                   expectedCode="MalformedInput", case=kind,
                   qualification="intentional known framing/checksum failure; final latest EOF remains intact")
    atomic(root / f"{name}.provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())
    print(json.dumps(receipt))
