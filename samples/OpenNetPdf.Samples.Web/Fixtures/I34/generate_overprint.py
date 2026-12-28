"""Author one original sparse overprint/unknown-intent PDF; no product checks."""
from pathlib import Path


def document():
    content = (
        b"q /Alpha gs /StrokeOnly gs /AMUnknownIntent ri 0 .7 0 .2 k "
        b"40 60 m 240 60 l 240 200 l 40 200 l h f "
        b"q /FillOnly gs 0 .3 0 .1 k 70 90 m 210 90 l 210 170 l 70 170 l h f Q "
        b"0 .7 0 .2 K 40 40 m 240 40 l S Q\n"
    )
    objects = [
        b"<< /Type /Catalog /Pages 2 0 R >>",
        b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 250] "
        b"/Resources << /ExtGState << /Alpha 4 0 R /StrokeOnly 5 0 R /FillOnly 6 0 R >> >> "
        b"/Contents 7 0 R >>",
        b"<< /Type /ExtGState /CA .75 /ca .6 /BM /Multiply >>",
        b"<< /Type /ExtGState /OP true /OPM 1 >>",
        b"<< /Type /ExtGState /op false >>",
        b"<< /Length " + str(len(content)).encode("ascii") + b" >>\nstream\n" + content + b"endstream",
    ]
    result = bytearray(b"%PDF-1.7\n"); offsets = [0]
    for number, body in enumerate(objects, 1):
        offsets.append(len(result))
        result += f"{number} 0 obj\n".encode("ascii") + body + b"\nendobj\n"
    start = len(result)
    result += f"xref\n0 {len(offsets)}\n0000000000 65535 f \n".encode("ascii")
    for offset in offsets[1:]:
        result += f"{offset:010d} 00000 n \n".encode("ascii")
    result += f"trailer\n<< /Size {len(offsets)} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n".encode("ascii")
    return result


if __name__ == "__main__":
    destination = Path(__file__).with_name("overprint-source-sparse.pdf")
    candidate = destination.with_suffix(".pdf.tmp")
    candidate.write_bytes(document())
    candidate.replace(destination)
