"""Author original path programs and geometry metadata; no output checks."""
from pathlib import Path


def stream(content, entries=b""):
    return b"<< " + entries + b" /Length " + str(len(content)).encode("ascii") + b" >>\nstream\n" + content + b"endstream"


def author(name, content):
    child = b"q 0.3 0.6 0.8 rg 5 5 m 25 5 l 35 15 25 30 5 25 c h f* Q\n"
    parent = b"q /Child Do Q q 1 0 0 1 40 0 cm /Child Do Q\n"
    objects = [
        b"<< /Type /Catalog /Pages 2 0 R >>",
        b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 300] /CropBox [10 20 390 280] /Rotate 90 /Resources << /XObject << /Fm 6 0 R >> /ExtGState << /Fade 8 0 R >> >> /Contents 4 0 R >>",
        stream(content),
        b"<< /AMNote (Original inert unused object) >>",
        stream(parent, b"/Type /XObject /Subtype /Form /BBox [0 0 80 60] /Resources << /XObject << /Child 7 0 R >> >>"),
        stream(child, b"/Type /XObject /Subtype /Form /BBox [0 0 40 40] /Resources << >>"),
        b"<< /Type /ExtGState /CA 0.5 /ca 0.75 /LW 3 /LC 1 /LJ 2 /ML 8 /D [[4 2] 1] /RI /RelativeColorimetric >>",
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
    target = Path(__file__).resolve().parent / ("paths-" + name + ".pdf")
    temporary = target.with_suffix(".pdf.am-tmp")
    temporary.write_bytes(candidate)
    temporary.replace(target)


author("mixed", b"q 2 w 1 J 2 j 5 M [3 1] 2 d 0.2 0.4 0.6 RG 0.7 0.2 0.1 rg\n"
       b"10 20 m 50 20 l 1 0.25 0.1 1 0 0 cm 60 35 75 50 80 65 c 90 70 100 80 v 110 90 120 100 y h B* Q\n"
       b"q 10 150 50 30 re f Q\n")
author("singular", b"q 1 0 0 0 0 100 cm 10 10 m 40 10 l 50 20 40 40 10 30 c s Q\n")
author("forms", b"q 0 0 120 120 re W n /Fm Do Q q 1 0 0 1 170 50 cm /Fm Do Q\n")
author("state", b"q /Fade gs 0.8 0.2 0.1 RG 0.1 0.5 0.3 rg 0 0 100 100 re W n 10 10 60 60 re B Q\n"
       b"q 130 30 40 40 re W S 140 40 20 20 re f Q\n")
author("empty", b"q 0 0 100 100 re W n 10 10 m 30 30 l n Q\n")
