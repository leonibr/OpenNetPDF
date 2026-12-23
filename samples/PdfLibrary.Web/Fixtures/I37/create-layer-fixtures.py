"""Author original optional-content inventory examples; no parsing or checks."""
from pathlib import Path


ROOT = Path(__file__).resolve().parent
CONTENT = b"q /OC /Choice BDC 0 0 20 20 re f EMC Q\n"
BASE = [
    b"<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [5 0 R 6 0 R]"
    b" /D << /Name (Default) /BaseState /ON /OFF [6 0 R] /Intent /View"
    b" /Order [[(Original folder) 5 0 R 6 0 R]] /RBGroups [[5 0 R 6 0 R]] /Locked [6 0 R]"
    b" /AS [<< /Event /View /Category [/View] >>"
    b" << /Event /View /OCGs [] /Category [/View] >>"
    b" << /Event /View /OCGs [5 0 R] /Category [/View] >>] >>"
    b" /Configs [<< /Name (Alternate) /BaseState /OFF /ON [6 0 R] /Intent /View >>] >> >>",
    b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
    b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100]"
    b" /Resources << /Properties << /Choice 7 0 R /DirectGroup 5 0 R >> >> /Contents 4 0 R >>",
    b"<< /Length " + str(len(CONTENT)).encode("ascii") + b" >>\nstream\n" + CONTENT + b"endstream",
    b"<< /Type /OCG /Name (Same display name) /Intent /View"
    b" /Usage << /View << /ViewState /ON >> /Language << /Lang (en-US) /Preferred /ON >> >>"
    b" /FutureData << /Note (Original inert extension metadata) >> >>",
    b"<< /Type /OCG /Name (Same display name) /Intent [/View /Design]"
    b" /Usage << /Print << /PrintState /OFF /Subtype /Watermark >>"
    b" /Zoom << /min 0.5 /max 2 >> >> >>",
    b"<< /Type /OCMD /OCGs [5 0 R 6 0 R] /P /AnyOn /VE [/Or 5 0 R [/Not 6 0 R]] >>",
]


def author(name, objects):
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


author("layers-inventory.pdf", BASE)
unknown_category = list(BASE)
unknown_category[0] = unknown_category[0].replace(
    b"/OCGs [5 0 R] /Category [/View]", b"/OCGs [5 0 R] /Category [/FutureCategory]")
author("layers-unknown-category.pdf", unknown_category)
empty_unknown_category = list(BASE)
empty_unknown_category[0] = empty_unknown_category[0].replace(
    b"/Event /View /Category [/View]", b"/Event /View /Category [/FutureCategory]", 1)
author("layers-empty-unknown-category.pdf", empty_unknown_category)
excluded_unknown_category = list(BASE)
excluded_unknown_category[0] = excluded_unknown_category[0].replace(
    b"/ON [6 0 R] /Intent /View >>]",
    b"/ON [6 0 R] /Intent /View >>"
    b" << /Name (Excluded targets) /BaseState /ON /Intent /Design"
    b" /AS [<< /Event /View /OCGs [5 0 R] /Category [/FutureCategory] >>] >>]")
author("layers-excluded-unknown-category.pdf", excluded_unknown_category)
missing_name = list(BASE)
missing_name[4] = missing_name[4].replace(b" /Name (Same display name)", b"")
author("layers-missing-name.pdf", missing_name)
