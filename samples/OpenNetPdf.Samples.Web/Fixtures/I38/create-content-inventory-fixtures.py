"""Author original ordinary-content programs without parsing or checking output.

The unchanged ABeeZee font comes from wwwroot/fonts/abeezee-regular.ttf and retains
its SIL OFL 1.1 notice at wwwroot/fonts/abeezee-OFL.txt. Literal widths/programs
are declarations, not a renderer or inventory oracle. No imported generator runs.
"""
from pathlib import Path


HERE = Path(__file__).resolve().parent
FONT = (HERE.parents[1] / "wwwroot/fonts/abeezee-regular.ttf").read_bytes()


def stream(data, extra=b""):
    return (b"<< /Length " + str(len(data)).encode("ascii") + b" " + extra
            + b">>\nstream\n" + data + b"\nendstream")


def show(text, x, y):
    return f"BT /F1 12 Tf 1 0 0 1 {x} {y} Tm ({text}) Tj ET\n".encode("ascii")


def cmap():
    entries = b"\n".join(f"<{code:02X}> <{code:04X}>".encode("ascii") for code in range(32, 127))
    return (b"/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n"
            b"/CIDSystemInfo << /Registry (AM) /Ordering (Unicode) /Supplement 0 >> def\n"
            b"/CMapName /AM-Inventory-Text def\n/CMapType 2 def\n"
            b"1 begincodespacerange\n<00> <FF>\nendcodespacerange\n95 beginbfchar\n"
            + entries + b"\nendbfchar\nendcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n")


def author(name, hidden, shared_images=False, clip_paint=False):
    catalog = b"<< /Type /Catalog /Pages 2 0 R"
    if hidden:
        catalog += (b" /OCProperties << /OCGs [12 0 R]"
                    b" /D << /BaseState /ON /OFF [12 0 R] /Intent /View >> >>")
    catalog += b" >>"
    root = (b"BT /F1 12 Tf 18 TL 1 0 0 1 20 730 Tm (ROOT-Tj) Tj\n"
            b"[(ROOT-) 50 (TJ)] TJ (QUOTE) ' 1 2 (DOUBLE-QUOTE) \" ET\n"
            b"/Span << /ActualText <FEFF004C004F0047004900430041004C> >> BDC\n"
            b"BT /F1 12 Tf 1 0 0 1 20 650 Tm (RAW-GLYPHS) Tj ET EMC\n"
            b"BT /F1 12 Tf 3 Tr 1 0 0 1 20 620 Tm (INVISIBLE-TEXT) Tj 0 Tr ET\n"
            b"0 0 m 20 0 l 20 20 l h 30 5 10 10 re B*\n"
            b"q 0 0 200 200 re W n\n"
            b"q 30 0 0 30 20 40 cm /Im Do Q\nQ\n"
            b"q 1 0 0 1 20 400 cm /Outer Do Q\n"
            b"q 1 0 0 1 280 400 cm /Outer Do Q\n"
            b"q /Pattern cs /PT scn 20 240 100 60 re f Q\n"
            b"q /GS gs 1 0 0 rg 150 240 40 40 re f Q\n")
    outer = (show("OUTER-FORM", 5, 120)
             + b"q 1 0 0 1 10 20 cm /Nested Do Q\n"
             b"q 1 0 0 1 100 20 cm /Nested Do Q\n"
             b"q 20 0 0 20 150 100 cm /Im Do Q\n"
             b"0 0 m 60 0 l 60 15 l h S\n")
    if shared_images:
        root += b"q 30 0 0 30 65 40 cm /Im Do Q\n"
    if clip_paint:
        root += b"q 15 15 100 100 re W S Q\n"
    if hidden:
        root += (b"/OC /Hidden BDC\n" + show("HIDDEN-ROOT", 20, 180)
                 + b"q 20 0 0 20 200 180 cm /Im Do Q\n"
                 b"220 180 40 20 re f*\nEMC\n")
        outer += b"/OC /Hidden BDC\n" + show("HIDDEN-FORM", 5, 90) + b"EMC\n"
    # These streams form one logical program; the final Do uses state from stream 4.
    root += b"q 1 0 0 1 20 30 cm\n"
    continuation = b"/Outer Do Q\n" + show("ROOT-END", 20, 15)
    nested = (show("NESTED-FORM", 3, 55)
              + b"q 15 0 0 15 3 25 cm /Im Do Q\n"
              b"0 0 m 5 30 30 30 35 0 c 40 10 50 0 v 55 0 60 10 y s\n")
    mask = b".6 g 0 0 80 80 re f\n" + show("MASK-DEFINITION", 2, 20)
    pattern = b".2 .4 .8 rg 0 0 4 4 re f\n" + show("PATTERN-DEFINITION", 0, 0)
    properties = b"/Properties << /Hidden 12 0 R >>"
    objects = [
        catalog,
        b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792]"
        b" /Resources << /Font << /F1 5 0 R >> /XObject << /Im 10 0 R /Outer 11 0 R >>"
        b" /Pattern << /PT 15 0 R >> /ExtGState << /GS 16 0 R >> "
        + properties + b" >> /Contents [4 0 R 17 0 R] >>",
        stream(root),
        b"<< /Type /Font /Subtype /TrueType /BaseFont /ABeeZee-Regular /Encoding /WinAnsiEncoding"
        b" /FirstChar 32 /LastChar 126 /Widths 6 0 R /FontDescriptor 7 0 R /ToUnicode 9 0 R >>",
        b"[" + b" ".join([b"500"] * 95) + b"]",
        b"<< /Type /FontDescriptor /FontName /ABeeZee-Regular /Flags 4"
        b" /FontBBox [-85 -262 977 920] /ItalicAngle 0 /Ascent 920 /Descent -262"
        b" /CapHeight 700 /StemV 95 /FontFile2 8 0 R >>",
        stream(FONT, b"/Length1 " + str(len(FONT)).encode("ascii") + b" "),
        stream(cmap()),
        stream(bytes([255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255]),
               b"/Type /XObject /Subtype /Image /Width 2 /Height 2"
               b" /ColorSpace /DeviceRGB /BitsPerComponent 8 "),
        stream(outer, b"/Type /XObject /Subtype /Form /BBox [0 0 200 150] /Matrix [1 0 0 1 5 7]"
               b" /Resources << /Font << /F1 5 0 R >> /XObject << /Im 10 0 R /Nested 13 0 R >> "
               + properties + b" >> "),
        b"<< /Type /OCG /Name (Initially hidden inventory branch) /Intent /View >>",
        stream(nested, b"/Type /XObject /Subtype /Form /BBox [0 0 80 70] /Matrix [.5 0 0 .5 3 4]"
               b" /Resources << /Font << /F1 5 0 R >> /XObject << /Im 10 0 R >> >> "),
        stream(mask, b"/Type /XObject /Subtype /Form /BBox [0 0 80 80]"
               b" /Group << /S /Transparency /CS /DeviceGray /I true >>"
               b" /Resources << /Font << /F1 5 0 R >> >> "),
        stream(pattern, b"/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1"
               b" /BBox [0 0 4 4] /XStep 4 /YStep 4 /Resources << /Font << /F1 5 0 R >> >> "),
        b"<< /Type /ExtGState /SMask << /S /Alpha /G 14 0 R >> >>",
        stream(continuation),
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
    target = HERE / name
    temporary = target.with_name(target.name + ".am-tmp")
    temporary.write_bytes(candidate)
    temporary.replace(target)


author("inventory-ordinary.pdf", False)
author("inventory-hidden.pdf", True)
author("inventory-images.pdf", False, shared_images=True)
author("inventory-paths.pdf", False, clip_paint=True)
