"""Author original inert three-page form lifecycle inputs; never parse outputs."""
from pathlib import Path


def literal(text):
    return b"(" + text.encode("ascii").replace(b"\\", b"\\\\").replace(b"(", b"\\(").replace(b")", b"\\)") + b")"


def info_text(text):
    # The selected Info reader admits explicit UTF-16BE, not PDFDocEncoding.
    return b"<FEFF" + text.encode("utf-16-be").hex().upper().encode("ascii") + b">"


def write(name, nozoom=False):
    rich = ('<body xmlns="http://www.w3.org/1999/xhtml" '
            'xmlns:xfa="http://www.xfa.org/schema/xfa-data/1.0" '
            'xfa:contentType="text/html" xfa:APIVersion="AM:1.0" xfa:spec="XFA 2.4"><p>'
            '<b>Fixed rich metadata</b></p></body>')
    appearance = b"q 0.2 0.4 0.6 rg 0 0 100 20 re f Q\n"
    objects = [
        b"<< /Type /Catalog /Pages 2 0 R /AcroForm 8 0 R /OCProperties << /OCGs [9 0 R] /D << /Name (Fixed layers) /BaseState /ON /ON [9 0 R] /Order [9 0 R] >> >> >>",
        b"<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 6 0 R /Annots [12 0 R 18 0 R 14 0 R] >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 6 0 R /Annots [13 0 R 15 0 R 16 0 R] >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 6 0 R >>",
        b"<< /Length 0 >>\nstream\nendstream",
        b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
        b"<< /Fields [11 0 R 14 0 R 15 0 R 16 0 R 17 0 R] /DA (/F1 12 Tf 0 g) /DR << /Font << /F1 7 0 R >> >> >>",
        b"<< /Type /OCG /Name (Widget visibility) /Intent /View >>",
        b"<< /Type /XObject /Subtype /Form /BBox [0 0 100 20] /Resources << >> /Length "
        + str(len(appearance)).encode("ascii") + b" >>\nstream\n" + appearance + b"endstream",
        b"<< /FT /Tx /T (shared) /V (One logical value) /DV (Shared reset) /Kids [12 0 R 13 0 R] >>",
        b"<< /Type /Annot /Subtype /Widget /Parent 11 0 R /P 3 0 R /Rect [20 20 120 40] /F 4 /OC 9 0 R /AP << /N 10 0 R >> >>",
        b"<< /Type /Annot /Subtype /Widget /Parent 11 0 R /P 4 0 R /Rect [20 20 120 40] /F "
        + (b"12" if nozoom else b"4") + b" /AP << /N 10 0 R >> >>",
        b"<< /Type /Annot /Subtype /Widget /P 3 0 R /Rect [20 100 120 120] /F 4 /FT /Tx /T (local) /V (Local retained data) /AP << /N 10 0 R >> >>",
        b"<< /Type /Annot /Subtype /Widget /P 4 0 R /Rect [20 60 120 80] /F 4 /FT /Tx /Ff 8192 /T (private) /V (synthetic-private-only) /DV (synthetic-reset-only) /RV "
        + literal(rich) + b" /DS (font-size:12pt) >>",
        b"<< /Type /Annot /Subtype /Widget /P 4 0 R /Rect [20 100 120 120] /F 4 /FT /Tx /Ff 33554432 /T (rich) /V (Fixed rich metadata) /RV "
        + literal(rich) + b" /DS (font-size:12pt) >>",
        b"<< /FT /Tx /T (widgetless) /V (Retained nonvisual data) /DV (Nonvisual reset) >>",
        b"<< /Type /Annot /Subtype /Link /Rect [20 150 120 170] /Dest [4 0 R /Fit] /Border [0 0 0] /Contents (Inert internal link) >>",
        b"<< /Title " + info_text("Original form lifecycle input") + b" /Author " + info_text("AM") + b" >>",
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
    result.extend(f"trailer\n<< /Size {len(offsets)} /Root 1 0 R /Info 19 0 R >>\nstartxref\n{start}\n%%EOF\n".encode("ascii"))
    candidate = bytes(result)
    target = Path(__file__).resolve().parent / (name + ".pdf")
    temporary = target.with_suffix(".pdf.am-tmp")
    temporary.write_bytes(candidate)
    temporary.replace(target)


write("assembly-layered")
write("assembly-nozoom", nozoom=True)
