"""Chronology wins over numeric generation and physical offset ordering."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
data = b"%PDF-1.7\n"
offsets = {}
for number, generation, body in (
    (1, 0, b"<< /Type /Catalog /Pages 2 0 R >>"),
    (2, 0, b"<< /Type /Pages /Kids [3 7 R] /Count 1 >>"),
    (3, 0, b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 120 140] /Resources << >> >>"),
    (3, 7, b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> >>"),
):
    offsets[(number, generation)] = len(data)
    data += f"{number} {generation} obj\n".encode() + body + b"\nendobj\n"
old_xref = len(data)
data += b"xref\n0 4\n0000000000 65535 f\r\n"
for number, generation in ((1, 0), (2, 0), (3, 7)):
    data += f"{offsets[(number, generation)]:010d} {generation:05d} n\r\n".encode()
data += f"trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{old_xref}\n%%EOF\n".encode()
prefix = len(data)
pages = len(data)
data += b"2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n"
latest = len(data)
data += b"xref\n2 2\n" + f"{pages:010d} 00000 n\r\n{offsets[(3, 0)]:010d} 00000 n\r\n".encode()
data += f"trailer\n<< /Size 4 /Root 1 0 R /Prev {old_xref} >>\nstartxref\n{latest}\n%%EOF\n".encode()
receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
               originalBytes=prefix, originalXref=old_xref, latestXref=latest,
               olderPage=dict(offset=offsets[(3, 7)], generation=7, box=[0, 0, 100, 100]),
               latestPage=dict(offset=offsets[(3, 0)], generation=0, box=[0, 0, 120, 140]),
               latestPages=pages, requiredReference="3 0 R", physicalRows=6, effectiveKeys=4,
               qualification="valid positive chronology control; latest descriptor reuses earlier generation-zero body")
for name, content in (("classic-lower-current-descriptor.pdf", data),
                      ("classic-lower-current-descriptor.provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())):
    path = root / name
    temporary = path.with_suffix(path.suffix + ".candidate")
    temporary.write_bytes(content)
    assert temporary.read_bytes() == content
    temporary.replace(path)
print(json.dumps(receipt))
