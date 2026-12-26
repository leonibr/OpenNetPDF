"""Author original empty/unlocated provenance inputs; no parsing or checks."""
from pathlib import Path


root = Path(__file__).resolve().parent


def author(name, content):
    objects = [
        b"<< /Type /Catalog /Pages 2 0 R >>",
        b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [10 20 210 120]"
        b" /CropBox [20 30 200 110] /Rotate 90 /Resources << >> /Contents 4 0 R >>",
        b"<< /Length " + str(len(content)).encode("ascii") + b" >>\nstream\n" + content + b"endstream",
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
    target = root / name
    temporary = target.with_suffix(".pdf.am-tmp")
    temporary.write_bytes(candidate)
    temporary.replace(target)


replacement = b"\xfe\xff" + "Unlocated A\u0301 \U0001f642\r\ntext".encode("utf-16-be")
author("provenance-unlocated.pdf", b"/Span << /ActualText <" + replacement.hex().upper().encode("ascii") + b"> >> BDC EMC\n")
author("provenance-empty.pdf", b"\n")
language = "\u200fLatin\u200e letters  Arabic: \u0645\u0631\u062d\u0628\u0627\r\nCJK: \u4e2d\u6587 \u65e5\u672c\u8a9e \ud55c\uad6d\uc5b4\r\n\u2066format\u2069 controls\u200e"
encoded_language = b"\xfe\xff" + language.encode("utf-16-be")
author("provenance-language.pdf", b"/Span << /ActualText <" + encoded_language.hex().upper().encode("ascii") + b"> >> BDC EMC\n")
pattern_text = "aa ab aaa 123\r\n\U0001f600 Latin \u0645\u0631\u062d\u0628\u0627 A\u0301 \u4e2d\u6587"
encoded_pattern = b"\xfe\xff" + pattern_text.encode("utf-16-be")
author("provenance-patterns.pdf", b"/Span << /ActualText <" + encoded_pattern.hex().upper().encode("ascii") + b"> >> BDC EMC\n")
