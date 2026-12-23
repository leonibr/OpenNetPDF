"""Independent optional-Info omission and matching-live wrong-type revisions."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
original = (root / "classic-info-original.pdf").read_bytes()
assert len(original) == 481 and original.endswith(b"startxref\n306\n%%EOF\n")


def atomic(path, data):
    temporary = path.with_suffix(path.suffix + ".candidate")
    temporary.write_bytes(data)
    assert temporary.read_bytes() == data
    temporary.replace(path)


for mode in ("absent", "null-key", "free", "free-matching", "missing", "out-size", "stale", "wrong-live", "null-entry"):
    data = original
    info = {"absent": "", "null-key": " /Info null", "missing": " /Info 9 0 R"}.get(mode, " /Info 4 0 R")
    if mode == "free-matching":
        info = " /Info 4 1 R"
    size = 4 if mode == "out-size" else 5
    if mode == "null-entry":
        origin = len(data)
        payload = b"\x03\0\0\0\0\0\0" + b"\x01" + origin.to_bytes(4, "big") + b"\0\0"
        data += f"5 0 obj\n<< /Type /XRef /Size 6 /Root 1 0 R /Info 4 0 R /Prev 306 /W [1 4 2] /Index [4 2] /Length 14 >>\nstream\n".encode()
        begin = len(data)
        data += payload + b"\nendstream\nendobj\n" + f"startxref\n{origin}\n%%EOF\n".encode()
        physical, effective = 7, 6
        rows = "4:Null/gen0;5:Ordinary/self/gen0"
    else:
        if mode in ("stale", "wrong-live"):
            body = b"<< /Title (Unavailable new generation) >>" if mode == "stale" else b"42"
            generation = 1 if mode == "stale" else 0
            data += f"4 {generation} obj\n".encode() + body + b"\nendobj\n"
            row = f"0000000481 {generation:05d} n\r\n".encode()
            rows = f"4:Ordinary@481/gen{generation}"
        elif mode in ("free", "free-matching"):
            row, rows = b"0000000000 00001 f\r\n", "4:Free/gen1"
        else:
            row, rows = b"0000000000 65535 f\r\n", "8:Free/out-of-Size"
        origin = len(data)
        data += b"xref\n" + (b"4 1\n" if mode in ("free", "free-matching", "stale", "wrong-live") else b"8 1\n") + row
        data += f"trailer\n<< /Size {size} /Root 1 0 R{info} /Prev 306 >>\nstartxref\n{origin}\n%%EOF\n".encode()
        physical, effective = 6, 4 if mode == "out-size" else 5
        begin = None
    name = "optional-info-" + mode
    receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
                   originalBytes=481, originalXref=306, latestXref=origin,
                   latestSize=6 if mode == "null-entry" else size, latestRows=rows,
                   physicalRows=physical, effectiveKeys=effective, encodedBegin=begin,
                   expected="MalformedInput/PDF-001/Open" if mode == "wrong-live" else "Info omitted; box120x140",
                   qualification="Core selected optional-Info contract; no external validity claim for unavailable references")
    atomic(root / (name + ".pdf"), data)
    atomic(root / (name + ".provenance.json"), (json.dumps(receipt, indent=2) + "\n").encode())
    print(json.dumps(receipt))
