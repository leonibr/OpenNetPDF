"""Author original external-condition declarations; no product/output checks."""
from pathlib import Path


def document():
    unicode_identifier = (b"\xfe\xff" + "AM Unicode \u03a9".encode("utf-16-be")).hex().encode("ascii")
    objects = [
        b"<< /Type /Catalog /Pages 2 0 R /OutputIntents [4 0 R 5 0 R] >>",
        b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 250] /Resources << >> >>",
        b"<< /Type /OutputIntent /S /GTS_PDFX "
        b"/OutputConditionIdentifier (AM external condition) "
        b"/RegistryName (https://example.invalid/conditions) /Info <496E6B20A08493> >>",
        b"<< /S /GTS_PDFA1 /OutputConditionIdentifier <" + unicode_identifier + b"> /Info <> >>",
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
    destination = Path(__file__).with_name("output-intents-source-external.pdf")
    candidate = destination.with_suffix(".pdf.tmp")
    candidate.write_bytes(document())
    candidate.replace(destination)
