"""Author original native text-AP inputs from the licensed fixed font; no output checks."""
from decimal import Decimal
from pathlib import Path
from struct import unpack_from


root = Path(__file__).resolve().parents[2]
font_path = root / "wwwroot/fonts/abeezee-regular.ttf"
program = font_path.read_bytes()


def u16(offset):
    return unpack_from(">H", program, offset)[0]


def s16(offset):
    return unpack_from(">h", program, offset)[0]


tables = {}
for i in range(u16(4)):
    at = 12 + 16 * i
    offset, length = unpack_from(">II", program, at + 8)
    tables[program[at:at + 4]] = (offset, length)
head, _ = tables[b"head"]
units = u16(head + 18)


def metric(value):
    number = Decimal(value) * 1000 / units
    return "0" if number == 0 else format(number, ".6f").rstrip("0").rstrip(".")


cm, _ = tables[b"cmap"]
cmaps = []
for i in range(u16(cm + 2)):
    platform, encoding, offset = unpack_from(">HHI", program, cm + 4 + 8 * i)
    subtable = cm + offset
    if (platform == 0 or platform == 3 and encoding in (1, 10)) and u16(subtable) in (4, 12):
        cmaps.append(subtable)


def glyph(code):
    for sub in cmaps:
        if u16(sub) == 12:
            for i in range(unpack_from(">I", program, sub + 12)[0]):
                first, last, start = unpack_from(">III", program, sub + 16 + 12 * i)
                if first <= code <= last:
                    return start + code - first
        else:
            count = u16(sub + 6) // 2
            for i in range(count):
                first, last = u16(sub + 16 + count * 2 + i * 2), u16(sub + 14 + i * 2)
                if first <= code <= last:
                    delta = s16(sub + 16 + count * 4 + i * 2)
                    at = sub + 16 + count * 6 + i * 2
                    distance = u16(at)
                    value = u16(at + distance + 2 * (code - first)) if distance else code
                    return (value + delta) & 65535 if value else 0
    raise ValueError("The fixed font lacks an authored ASCII code.")


hhea, _ = tables[b"hhea"]
hmtx, _ = tables[b"hmtx"]
metrics = u16(hhea + 34)
widths = " ".join(metric(u16(hmtx + 4 * min(glyph(code), metrics - 1))) for code in range(32, 127))
box = [s16(head + 36 + 2 * i) for i in range(4)]
bbox = " ".join(metric(value) for value in box)
ascent, descent, cap = metric(box[3]), metric(box[1]), "700"
nt, _ = tables[b"name"]
name = None
for i in range(u16(nt + 2)):
    platform, encoding, language, identity, length, offset = unpack_from(">HHHHHH", program, nt + 6 + 12 * i)
    if identity == 6 and platform in (0, 3):
        start = nt + u16(nt + 4) + offset
        name = program[start:start + length].decode("utf-16-be").encode("ascii")
        break
if name is None:
    raise ValueError("The fixed font has no Unicode PostScript name.")


def stream(data, extra=b""):
    return b"<< /Length " + str(len(data)).encode("ascii") + extra + b" >>\nstream\n" + data + b"\nendstream"


cmap_program = (b"/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n"
                b"/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n"
                b"/CMapName /AM-Form-ASCII def\n/CMapType 2 def\n1 begincodespacerange\n<00> <FF>\nendcodespacerange\n95 beginbfchar\n"
                + b"".join(f"<{code:02X}> <{code:04X}>\n".encode("ascii") for code in range(32, 127))
                + b"endbfchar\nendcmap\nCMapName currentdict /CMap defineresource pop\nend\nend")


def document(kind):
    text = b"q\nBT /F0 12 Tf 0 g 1 0 0 1 130 60 Tm <4265666F7265> Tj ET\nQ\n"
    tx = b"/Tx BMC\n" + text + b"EMC\n"
    decoration = b"q 0.95 g 10 20 320 100 re f Q\n"
    body = decoration + (tx + tx if kind == "ambiguous" else text + tx if kind == "outside-text" else tx)
    matrix = b"[-1 0.0001 0 1 340 0]" if kind == "reflected" else b"[0 1 -1 0 200 0]" if kind == "rotated" else b"[1 0 0 1 0 0]"
    # This nonisolated group inherits its parent's blending colour space.
    group = b" /Group << /S /Transparency /I false /K false >> /OC 16 0 R" if kind == "group-layer" else b""
    widget = b"/Type /Annot /Subtype /Widget /Parent 17 0 R /Rect [30 500 350 600] /F 4 /AP << /N 12 0 R /R 12 0 R /D 12 0 R >>"
    if kind == "choice-ambiguous":
        widget = b"/Type /Annot /Subtype /Widget /Parent 17 0 R /Rect [30 500 350 600] /F 4"
    objects = [
        b"<< /Type /Catalog /Pages 2 0 R /AcroForm 5 0 R /OCProperties << /OCGs [16 0 R] /D << /Name (Appearance layer) /BaseState /ON /ON [16 0 R] /Order [16 0 R] /Intent /View >> >> >>",
        b"<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Contents 15 0 R /Annots [7 0 R] >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Contents 15 0 R /Annots [8 0 R] >>",
        b"<< /Fields [6 0 R] /NeedAppearances false /DA (/F0 12 Tf 0 g) /DR << /Font << /F0 9 0 R >> >> >>",
        b"<< /T (profile) /Kids [17 0 R] >>",
        b"<< " + widget + b" /P 3 0 R >>", b"<< " + widget + b" /P 4 0 R >>",
        b"<< /Type /Font /Subtype /TrueType /BaseFont /" + name + b" /FirstChar 32 /LastChar 126 /Widths ["
        + widths.encode("ascii") + b"] /Encoding /WinAnsiEncoding /FontDescriptor 10 0 R /ToUnicode 13 0 R >>",
        b"<< /Type /FontDescriptor /FontName /" + name + b" /Flags 32 /FontBBox [" + bbox.encode("ascii")
        + b"] /ItalicAngle 0 /Ascent " + ascent.encode("ascii") + b" /Descent " + descent.encode("ascii")
        + b" /CapHeight " + cap.encode("ascii") + b" /StemV 80 /FontFile2 11 0 R >>",
        stream(program, b" /Length1 " + str(len(program)).encode("ascii")),
        stream(body, b" /Type /XObject /Subtype /Form /BBox [10 20 330 120] /Matrix " + matrix
               + b" /Resources << /Font << /F0 9 0 R >> >>" + group),
        stream(cmap_program), b"<< /Title <FEFF" + "Original native appearance input".encode("utf-16-be").hex().encode("ascii")
        + b"> /Author <FEFF" + "AM".encode("utf-16-be").hex().encode("ascii") + b"> >>", stream(b""),
        b"<< /Type /OCG /Name (Appearance layer) /Intent /View >>",
        b"<< /Parent 6 0 R /T (name) /FT /Tx /V (Before) /DV (Reset) /DA (/F0 12 Tf 0 g) /Q 1 /MaxLen 200 /Kids [7 0 R 8 0 R] >>"
    ]
    if kind == "choice-ambiguous":
        objects[5] = b"<< /T (choices) /Kids [17 0 R] >>"
        objects[16] = b"<< /Parent 6 0 R /T (list) /FT /Ch /Opt [(Same) (Same) (Later)] /V (Same) /DA (/F0 12 Tf 0 g) /Q 0 /Kids [7 0 R 8 0 R] >>"
    result = bytearray(b"%PDF-1.7\n%\xe2\xe3\xcf\xd3\n")
    offsets = [0]
    for number, body in enumerate(objects, 1):
        offsets.append(len(result))
        result.extend(f"{number} 0 obj\n".encode("ascii") + body + b"\nendobj\n")
    start = len(result)
    result.extend(f"xref\n0 {len(offsets)}\n0000000000 65535 f \n".encode("ascii"))
    for offset in offsets[1:]:
        result.extend(f"{offset:010d} 00000 n \n".encode("ascii"))
    result.extend(f"trailer\n<< /Size {len(offsets)} /Root 1 0 R /Info 14 0 R >>\nstartxref\n{start}\n%%EOF\n".encode("ascii"))
    return bytes(result)


candidates = [(kind, document(kind)) for kind in ("offset", "reflected", "rotated", "group-layer", "ambiguous", "outside-text", "choice-ambiguous")]
for kind, candidate in candidates:
    filename = "native-choice-ambiguous.pdf" if kind == "choice-ambiguous" else "native-text-" + kind + ".pdf"
    target = Path(__file__).resolve().parent / filename
    temporary = target.with_suffix(".pdf.am-tmp")
    temporary.write_bytes(candidate)
    temporary.replace(target)
