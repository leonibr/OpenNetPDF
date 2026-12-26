"""Author one original nonembedded-font PDF; no output parsing or checks."""
from pathlib import Path

content = b"BT /F1 12 Tf 20 100 Td (First show) Tj 0 -20 Td [(Second) -20 ( show)] TJ ET\n"
objects = [
    b"<< /Type /Catalog /Pages 2 0 R >>",
    b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
    b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>",
    b"<< /Length " + str(len(content)).encode("ascii") + b" >>\nstream\n" + content + b"endstream",
    b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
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
target = Path(__file__).resolve().parent / "nonembedded.pdf"
temporary = target.with_suffix(".pdf.am-tmp")
temporary.write_bytes(candidate)
temporary.replace(target)
