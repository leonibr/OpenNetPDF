"""Three independently assembled classic primary sections with repeated keys."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
data = (root / "classic-page-original.pdf").read_bytes()
assert len(data) == 346 and data.endswith(b"startxref\n203\n%%EOF\n")


def atomic(path, content):
    candidate = path.with_suffix(path.suffix + ".candidate")
    candidate.write_bytes(content)
    assert candidate.read_bytes() == content
    candidate.replace(path)


sections = []
previous = 203
for width, height, title in ((110, 130, "Middle revision"), (120, 140, "Latest revision")):
    page = len(data)
    data += f"3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {width} {height}] /Resources << >> >>\nendobj\n".encode()
    info = len(data)
    data += b"4 0 obj\n<< /Title <FEFF" + title.encode("utf-16-be").hex().upper().encode() + b"> >>\nendobj\n"
    xref = len(data)
    data += b"xref\n3 2\n" + f"{page:010d} 00000 n\r\n{info:010d} 00000 n\r\n".encode()
    data += f"trailer\n<< /Size 5 /Root 1 0 R /Info 4 0 R /Prev {previous} >>\nstartxref\n{xref}\n%%EOF\n".encode()
    sections.append(dict(page=page, info=info, xref=xref, previous=previous,
                         box=[0, 0, width, height], title=title))
    previous = xref
atomic(root / "classic-three-primary.pdf", data)
receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
               originalBytes=346, originalXref=203, sections=sections,
               physicalRows=8, effectiveKeys=5, visitedPrimarySections=3,
               qualification="repeated page/info rows count physically even when shadowed")
atomic(root / "classic-three-primary.provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())
print(json.dumps(receipt))

# Positive generation replacement updates the actual Kids reference as well.
data = (root / "classic-page-original.pdf").read_bytes()
pages = len(data)
data += b"2 0 obj\n<< /Type /Pages /Kids [3 1 R] /Count 1 >>\nendobj\n"
page = len(data)
data += b"3 1 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 120 140] /Resources << >> >>\nendobj\n"
xref = len(data)
data += b"xref\n2 2\n" + f"{pages:010d} 00000 n\r\n{page:010d} 00001 n\r\n".encode()
data += f"trailer\n<< /Size 4 /Root 1 0 R /Prev 203 >>\nstartxref\n{xref}\n%%EOF\n".encode()
atomic(root / "classic-page-new-generation.pdf", data)
receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
               originalBytes=346, pages=pages, page=page, xref=xref, previous=203,
               pageGeneration=1, updatedKidsReference="3 1 R", physicalRows=6, effectiveKeys=4,
               qualification="positive body/header/table/requiredreference all agree on new generation1")
atomic(root / "classic-page-new-generation.provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())
print(json.dumps(receipt))

# Hostile target: an old primary without any subsection. Latest primary itself
# has one valid row, so cap1 reaches visited admission before reading that target.
data = (root / "classic-page-original.pdf").read_bytes()
invalid = len(data)
data += f"xref\ntrailer\n<< /Size 4 /Root 1 0 R /Prev 203 >>\nstartxref\n{invalid}\n%%EOF\n".encode()
latest = len(data)
data += b"xref\n5 1\n0000000000 65535 f\r\n"
data += f"trailer\n<< /Size 4 /Root 1 0 R /Prev {invalid} >>\nstartxref\n{latest}\n%%EOF\n".encode()
atomic(root / "classic-invalid-empty-target-chain.pdf", data)
receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
               originalBytes=346, invalidTarget=invalid, latestXref=latest, latestPhysicalRows=1,
               highCap=6, lowCap=1,
               qualification="intentional invalid zero-subsection older target; low cap reaches secondvisited admission before parsing it")
atomic(root / "classic-invalid-empty-target-chain.provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())
print(json.dumps(receipt))
