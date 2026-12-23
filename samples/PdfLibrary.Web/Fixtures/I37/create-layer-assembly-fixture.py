"""Author original OFF and inline-membership sources; no parsing or checks."""
from pathlib import Path

content = b"q /OC /Choice BDC 0.2 0.4 0.7 rg 20 20 80 30 re f EMC Q\n"
objects = [
    b"<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [5 0 R 6 0 R]"
    b" /D << /Name (Initial OFF) /BaseState /OFF /ON [5 0 R] /Intent /View"
    b" /AS [<< /Event /View /Category [/View] /AMNote (Omitted targets retained) >>]"
    b" /AMConfiguration << /Note (Original inert configuration metadata) >> >>"
    b" /Configs [<< /Name (Both enabled) /BaseState /ON /Intent /View >>]"
    b" /AMCatalog << /Note (Original inert catalog metadata) >> >> >>",
    b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
    b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100]"
    b" /Resources << /Properties << /Choice 7 0 R >> >> /Contents 4 0 R >>",
    b"<< /Length " + str(len(content)).encode("ascii") + b" >>\nstream\n" + content + b"endstream",
    b"<< /Type /OCG /Name (Shared display name) /Intent /View"
    b" /Usage << /View << /ViewState /ON /AMNote (Nested inert usage) >> >>"
    b" /AMGroup << /Note (Original inert group metadata) >> >>",
    b"<< /Type /OCG /Name (Shared display name) /Intent /View >>",
    b"<< /Type /OCMD /OCGs [5 0 R 6 0 R] /P /AnyOn"
    b" /VE [/Or 5 0 R [/Not 6 0 R]] /AMMember (Original inert membership) >>",
]

def author(name, definitions):
    result = bytearray(b"%PDF-1.7\n%\xe2\xe3\xcf\xd3\n")
    offsets = [0]
    for number, body in enumerate(definitions, 1):
        offsets.append(len(result))
        result.extend(f"{number} 0 obj\n".encode("ascii") + body + b"\nendobj\n")
    start = len(result)
    result.extend(f"xref\n0 {len(offsets)}\n0000000000 65535 f \n".encode("ascii"))
    for offset in offsets[1:]:
        result.extend(f"{offset:010d} 00000 n \n".encode("ascii"))
    result.extend(f"trailer\n<< /Size {len(offsets)} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n".encode("ascii"))
    candidate = bytes(result)
    target = Path(__file__).resolve().parent / name
    temporary = target.with_suffix(".pdf.am-tmp")
    temporary.write_bytes(candidate)
    temporary.replace(target)


author("assembly-off.pdf", objects)
inline = list(objects)
page_content = b"q /Fm Do Q q 1 0 0 1 100 0 cm /Fm Do Q\n"
form_content = (b"/OC << /Type /OCMD /OCGs [5 0 R 6 0 R] /P /AnyOn"
                b" /VE [/Or 5 0 R [/Not 6 0 R]] >> BDC 0 0 40 30 re f EMC\n")
inline[2] = (b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100]"
             b" /Resources << /XObject << /Fm 8 0 R >> >> /Contents 4 0 R >>")
inline[3] = b"<< /Length " + str(len(page_content)).encode("ascii") + b" >>\nstream\n" + page_content + b"endstream"
inline.append(b"<< /Type /XObject /Subtype /Form /BBox [0 0 50 40] /Resources << >> /Length "
              + str(len(form_content)).encode("ascii") + b" >>\nstream\n" + form_content + b"endstream")
author("assembly-inline.pdf", inline)

empty_content = b"q 0.25 g 20 20 80 30 re f Q\n"
empty = [
    b"<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs []"
    b" /D << /Name (Empty native catalog) /Creator (Original fixture) /BaseState /ON"
    b" /AMDefault (Retain even with no groups) >>"
    b" /AMCatalog << /Note (Empty catalog inert metadata) >> >> >>",
    b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
    b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Resources << >> /Contents 4 0 R >>",
    b"<< /Length " + str(len(empty_content)).encode("ascii") + b" >>\nstream\n" + empty_content + b"endstream",
]
author("assembly-empty.pdf", empty)
