"""Author one original inert appearance example; no library or validation calls."""
from pathlib import Path


root = Path(__file__).resolve().parent
paint = b"0 0 20 20 re f\n"
objects = [
    b"<< /Type /Catalog /Pages 2 0 R >>",
    b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
    b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100]"
    b" /Resources << >> /Annots [4 0 R] >>",
    b"<< /Type /Annot /Subtype /Link /Rect [10 10 30 30]"
    b" /A << /S /URI /URI (https://example.invalid/) >> /AP << /N 5 0 R >> >>",
    b"<< /Type /XObject /Subtype /Form /BBox [0 0 20 20] /Resources << >>"
    b" /OC 6 0 R /Length " + str(len(paint)).encode("ascii") + b" >>\nstream\n" + paint + b"endstream",
    b"<< /Type /OCG /Name (Inert appearance group) >>",
]
result = bytearray(b"%PDF-1.7\n%\xe2\xe3\xcf\xd3\n")
offsets = [0]
for number, body in enumerate(objects, 1):
    offsets.append(len(result))
    result.extend(f"{number} 0 obj\n".encode("ascii") + body + b"\nendobj\n")
start = len(result)
result.extend(f"xref\n0 {len(offsets)}\n0000000000 65535 f \n".encode("ascii"))
for offset in offsets[1:]:
    result.extend(f"{offset:010d} 00000 n \n".encode("ascii"))
result.extend(f"trailer\n<< /Size {len(offsets)} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n".encode("ascii"))
candidate = bytes(result)
target = root / "activation-link-appearance.pdf"
temporary = target.with_suffix(".pdf.am-tmp")
temporary.write_bytes(candidate)
temporary.replace(target)
