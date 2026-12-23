"""Primary C selects B or A; differing supplemental Prev must not select the page."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
base = (root / "hybrid-compressed-info-revision.pdf").read_bytes()
assert hashlib.sha256(base).hexdigest().upper() == "6490323E026E3A298742328586ACF9623A2EBB4408421C4D00E8FB39BA21EE67"
original = base[:366]
middle_page = len(original)
middle = original + b"3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 110 130] /Resources << >> >>\nendobj\n"
b = len(middle)
middle += b"xref\n3 1\n0000000366 00000 n\r\n" + f"trailer\n<< /Size 5 /Root 1 0 R /Prev 203 >>\nstartxref\n{b}\n%%EOF\n".encode()
for mode, primary_prev, supplemental_prev, width, height in (
    ("primary-b", b, 203, 110, 130), ("primary-a", 203, b, 100, 100)):
    data = middle
    container = len(data)
    data += base[454:615]  # Independently verified complete literal ObjStm6.
    supplement = len(data)
    rows = [(2, 6, 0), (1, container, 0), (1, supplement, 0)]
    payload = b"".join(bytes([kind]) + offset.to_bytes(4, "big") + generation.to_bytes(2, "big") for kind, offset, generation in rows)
    data += f"7 0 obj\n<< /Type /XRef /Size 8 /W [1 4 2] /Index [4 1 6 2] /Length 21 /Prev {supplemental_prev} >>\nstream\n".encode()
    begin = len(data)
    data += payload + b"\nendstream\nendobj\n"
    c = len(data)
    data += b"xref\n6 2\n" + f"{container:010d} 00000 n\r\n{supplement:010d} 00000 n\r\n".encode()
    data += f"trailer\n<< /Size 8 /Root 1 0 R /Info 4 0 R /Prev {primary_prev} /XRefStm {supplement} >>\nstartxref\n{c}\n%%EOF\n".encode()
    receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
                   originalBytes=366, a=203, b=b, c=c, middlePage=middle_page,
                   primaryPrev=primary_prev, supplementalPrev=supplemental_prev,
                   container=container, supplement=supplement, encodedBegin=begin,
                   C=21, D=21, supplementalRows=rows, physicalRows=11 if mode == "primary-b" else 10,
                   effectiveKeys=7, expectedTitle="Latest revision", expectedBox=[0, 0, width, height],
                   qualification="only primary Prev follows chronology; unselected B bytes remain physically present in primary-a")
    for suffix, content in ((".pdf", data), (".provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())):
        path = root / ("hybrid-divergent-" + mode + suffix)
        temporary = path.with_suffix(path.suffix + ".candidate")
        temporary.write_bytes(content)
        assert temporary.read_bytes() == content
        temporary.replace(path)
    print(json.dumps(receipt))
