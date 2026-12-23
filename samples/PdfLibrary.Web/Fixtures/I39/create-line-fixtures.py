"""Author original labeled line inputs; no PDF parsing or verification.

Unchanged ABeeZee font and OFL notice live in wwwroot/fonts. Declared widths and
matrices label inputs; they do not provide an output oracle or rendering claim.
"""
from pathlib import Path

root = Path(__file__).resolve().parent
font = (root.parents[1] / "wwwroot/fonts/abeezee-regular.ttf").read_bytes()


def stream(data, extra=b""):
    return b"<< /Length " + str(len(data)).encode("ascii") + b" " + extra + b">>\nstream\n" + data + b"\nendstream"


def author(rotation, reading=False, table=None):
    content = (b"BT /F1 12 Tf 1 0 0 1 40 260 Tm (FIRST ROW) Tj ET\n"
               b"BT /F1 12 Tf 1 0 0 1 40 230 Tm (SECOND ROW) Tj ET\n"
               b"BT /F1 12 Tf 0 1 -1 0 260 50 Tm (VERTICAL) Tj ET\n"
               b"BT /F1 12 Tf 1 .25 0 1 40 180 Tm (OBLIQUE) Tj ET\n"
               b"BT /F1 12 Tf 1 0 0 1 40 120 Tm (OVERLAP) Tj ET\n"
               b"BT /F1 12 Tf 1 0 0 1 40 120 Tm (OVERLAP) Tj ET\n")
    if reading:
        content = (b"BT /F1 12 Tf 1 0 0 1 40 280 Tm (HEADER ACROSS THE TWO TEXT COLUMNS) Tj ET\n"
                   b"BT /F1 12 Tf 1 0 0 1 180 180 Tm (RIGHT LOWER) Tj ET\n"
                   b"BT /F1 12 Tf 1 0 0 1 40 240 Tm (LEFT UPPER) Tj ET\n"
                   b"BT /F1 12 Tf 0 1 -1 0 285 60 Tm (SIDEBAR) Tj ET\n"
                   b"BT /F1 12 Tf 1 0 0 1 180 240 Tm (RIGHT UPPER) Tj ET\n"
                   b"BT /F1 12 Tf 1 0 0 1 40 180 Tm (LEFT LOWER) Tj ET\n")
    if table is not None:
        shows = []
        for row, y in enumerate((260, 242, 224)):
            columns = (2, 1, 0) if table == "reversed-source" else (0, 1, 2)
            for column in columns:
                if table == "missing" and row == 1 and column == 1:
                    continue
                text = f"R{row + 1}C{column + 1}"
                if table == "prose":
                    if column == 2:
                        continue
                    text = ("NARRATIVE", "PHRASE")[column]
                x = (40, 130, 220)[column]
                shows.append(f"BT /F1 12 Tf 1 0 0 1 {x} {y} Tm ({text}) Tj ET\n".encode("ascii"))
        # A separate nonhorizontal occurrence remains visible in exclusions.
        shows.append(b"BT /F1 12 Tf 0 1 -1 0 285 50 Tm (SIDEBAR) Tj ET\n")
        content = b"".join(shows)
    entries = b"\n".join(f"<{c:02X}> <{c:04X}>".encode("ascii") for c in range(32, 127))
    cmap = (b"/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n"
            b"/CIDSystemInfo << /Registry (AM) /Ordering (Unicode) /Supplement 0 >> def\n"
            b"/CMapName /AM-Line-Text def\n/CMapType 2 def\n"
            b"1 begincodespacerange\n<00> <FF>\nendcodespacerange\n95 beginbfchar\n"
            + entries + b"\nendbfchar\nendcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n")
    objects = [
        b"<< /Type /Catalog /Pages 2 0 R >>",
        b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [10 20 310 320] /CropBox [20 30 300 310] /Rotate "
        + str(rotation).encode("ascii") + b" /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>",
        stream(content),
        b"<< /Type /Font /Subtype /TrueType /BaseFont /ABeeZee-Regular /Encoding /WinAnsiEncoding"
        b" /FirstChar 32 /LastChar 126 /Widths 6 0 R /FontDescriptor 7 0 R /ToUnicode 9 0 R >>",
        b"[" + b" ".join([b"500"] * 95) + b"]",
        b"<< /Type /FontDescriptor /FontName /ABeeZee-Regular /Flags 4 /FontBBox [-85 -262 977 920]"
        b" /ItalicAngle 0 /Ascent 920 /Descent -262 /CapHeight 700 /StemV 95 /FontFile2 8 0 R >>",
        stream(font, b"/Length1 " + str(len(font)).encode("ascii") + b" "), stream(cmap),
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
    target = root / (f"tables-{table}.pdf" if table is not None else "reading-columns.pdf" if reading else f"lines-{rotation}.pdf")
    temporary = target.with_suffix(".pdf.am-tmp")
    temporary.write_bytes(candidate)
    temporary.replace(target)


for rotation in (0, 90, 180, 270):
    author(rotation)
author(0, reading=True)
for table in ("grid", "missing", "prose", "reversed-source"):
    author(0, table=table)
