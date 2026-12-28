"""Author original bounded relocation examples; no parsing or verification."""
from pathlib import Path


ROOT = Path(__file__).resolve().parent
PAYLOAD = b"Original attachment relocation example.\n"


def author(name, initial):
    objects = [
        b"<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles 4 0 R >> /Collection 7 0 R >>",
        b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Resources << >> >>",
        b"<< /Names [(file) 5 0 R] /Limits [(file) (file)] >>",
        b"<< /Type /Filespec /F (payload.txt) /EF << /F 6 0 R >> >>",
        b"<< /Type /EmbeddedFile /Length " + str(len(PAYLOAD)).encode("ascii")
        + b" /Params << /Size " + str(len(PAYLOAD)).encode("ascii")
        + b" >> >>\nstream\n" + PAYLOAD + b"\nendstream",
        b"<< /Type /Collection /Schema << >> /View /D /D " + initial + b" >>",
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
    target = ROOT / name
    temporary = target.with_suffix(".pdf.am-tmp")
    temporary.write_bytes(candidate)
    temporary.replace(target)


author("assembly-initial-unresolved.pdf", b"99 0 R")
author("assembly-initial-activation.pdf", b"<FEFF006C006F00630061006C>")
