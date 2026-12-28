"""Author original extraction programs; do not parse, validate or run the library.

The embedded AMLayerSans derivative retains ABeeZee's original ASCII outlines,
metrics and glyph IDs with closure. The source is under SIL OFL 1.1; retain
wwwroot/fonts/abeezee-OFL.txt and the embedded copyright/license names. Widths
and programs are original declarations, not a rendering oracle.
"""
from pathlib import Path
from io import BytesIO
import re
from fontTools import subset
from fontTools.ttLib import TTFont


HERE = Path(__file__).resolve().parent
with TTFont(HERE.parents[1] / "wwwroot/fonts/abeezee-regular.ttf") as face:
    unicode_map = face.getBestCmap()
    CID_TO_GID = b"".join(face.getGlyphID(unicode_map[code]).to_bytes(2, "big")
                          if code in unicode_map else bytes(2) for code in range(127))
    options = subset.Options(retain_gids=True, recalc_timestamp=False)
    options.name_IDs = ["*"]
    options.name_legacy = True
    options.name_languages = ["*"]
    selected = subset.Subsetter(options=options)
    selected.populate(unicodes=range(32, 127))
    selected.subset(face)
    for record in list(face["name"].names):
        if record.nameID in (1, 3, 4, 6, 16, 17):
            value = "Regular" if record.nameID == 17 else "AMLayerSans-Regular" if record.nameID == 6 else "AMLayerSans"
            face["name"].setName(value, record.nameID, record.platformID, record.platEncID, record.langID)
    output = BytesIO()
    face.save(output)
    FONT = output.getvalue()


def stream(data, extra=b""):
    return (b"<< /Length " + str(len(data)).encode("ascii") + b" " + extra
            + b">>\nstream\n" + data + b"\nendstream")


def show(text, y, x=20):
    return (f"BT /F1 12 Tf 1 0 0 1 {x} {y} Tm ({text}) Tj ET\n").encode("ascii")


def actual(text):
    encoded = b"\xfe\xff" + text.encode("utf-16-be")
    return b"/Span << /ActualText <" + encoded.hex().upper().encode("ascii") + b"> >> BDC\n"


def cmap():
    entries = b"\n".join(f"<{code:04X}> <{code:04X}>".encode("ascii") for code in range(32, 127))
    return (b"/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n"
            b"/CIDSystemInfo << /Registry (AM) /Ordering (Unicode) /Supplement 0 >> def\n"
            b"/CMapName /AM-Layer-Text def\n/CMapType 2 def\n"
            b"1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n95 beginbfchar\n"
            + entries + b"\nendbfchar\nendcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n")


def author(name, content, continuation=b"", form=b""):
    # ActualText uses the existing composite-Unicode text profile. Preserve the
    # literal strings, fixed widths and original font glyphs through a CID map.
    def unicode_shows(program):
        return re.sub(rb"\(([^()]*)\) Tj", lambda match:
                      b"<" + match[1].decode("ascii").encode("utf-16-be").hex().upper().encode("ascii")
                      + b"> Tj", program)
    content, continuation, form = map(unicode_shows, (content, continuation, form))
    properties = b"/Properties << /A 11 0 R /B 12 0 R /Pair 13 0 R >>"
    objects = [
        b"<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [11 0 R 12 0 R]"
        b" /D << /Name (Initial) /BaseState /ON /OFF [12 0 R] /Intent /View >> >> >>",
        b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792]"
        b" /Resources << /Font << /F1 5 0 R >> " + properties
        + b" /XObject << /Fm 14 0 R >> >> /Contents [4 0 R 15 0 R] >>",
        stream(content),
        b"<< /Type /Font /Subtype /Type0 /BaseFont /AMLayerSans-Regular /Encoding /Identity-H"
        b" /DescendantFonts [6 0 R] /ToUnicode 9 0 R >>",
        b"<< /Type /Font /Subtype /CIDFontType2 /BaseFont /AMLayerSans-Regular"
        b" /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >>"
        b" /FontDescriptor 7 0 R /DW 500 /CIDToGIDMap 10 0 R >>",
        b"<< /Type /FontDescriptor /FontName /AMLayerSans-Regular /Flags 32"
        b" /FontBBox [-85 -232 977 920] /ItalicAngle 0 /Ascent 920 /Descent -262"
        b" /CapHeight 700 /StemV 95 /FontFile2 8 0 R >>",
        stream(FONT, b"/Length1 " + str(len(FONT)).encode("ascii") + b" "),
        stream(cmap()),
        stream(CID_TO_GID),
        b"<< /Type /OCG /Name (Outer group) /Intent /View >>",
        b"<< /Type /OCG /Name (Initially hidden group) /Intent /View >>",
        b"<< /Type /OCMD /OCGs [11 0 R 12 0 R] /P /AllOn >>",
        stream(form, b"/Type /XObject /Subtype /Form /BBox [0 0 300 120]"
               b" /Resources << /Font << /F1 5 0 R >> " + properties + b" >> "),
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


markers = (b"BT /F1 12 Tf 1 0 0 1 20 730 Tm (PUBLIC-) Tj\n"
           b"/OC /B BDC (HIDDEN-) Tj 3 Tc (SPACE-) Tj EMC (TAIL) Tj ET\n"
           b"q /OC /B BDC\n" + show("Q-HIDDEN-", 680)
           + b"Q\n" + show("STILL-HIDDEN-", 650) + b"EMC\n" + show("AFTER-EMC", 620)
           + b"/OC /A BDC\n" + show("OUTER-", 570)
           + b"/OC /B BDC\n" + show("NESTED-", 540) + b"EMC\n"
           + show("OUTER-AFTER", 510) + b"EMC\n"
           + b"/OC /Pair BDC\n" + show("PAIR-ALL-ON", 460) + b"EMC\n"
           + b"/OC /B BDC\n" + show("STREAM-ONE-", 410))
continuation = show("STREAM-TWO", 380) + b"EMC\n" + show("PUBLIC-END", 330)
author("extraction-markers.pdf", markers, continuation)

form = (b"/OC /A BDC\n" + show("FORM-OUTER-", 90, 5)
        + b"/OC /B BDC\n" + show("FORM-HIDDEN-", 60, 5) + b"EMC\n"
        + show("FORM-AFTER", 30, 5) + b"EMC\n")
page = (show("PUBLIC-PAGE", 730) + b"q 1 0 0 1 20 530 cm /Fm Do Q\n"
        b"/OC /B BDC q 1 0 0 1 20 330 cm /Fm Do Q EMC\n"
        + show("PUBLIC-AFTER-FORMS", 280))
author("extraction-forms.pdf", page, form=form)

for label, binding in (("visible", b"A"), ("hidden", b"B")):
    body = (show("PUBLIC-BEFORE", 730) + b"/OC /" + binding + b" BDC\n"
            + actual(label.upper() + "-REPLACEMENT") + show("UNDERLYING-GLYPHS", 680)
            + b"EMC EMC\n" + show("PUBLIC-AFTER", 630))
    author("extraction-actual-" + label + ".pdf", body)

mixed = (show("PUBLIC-BEFORE", 730) + actual("ONE-INDIVISIBLE-REPLACEMENT")
         + show("VISIBLE-GLYPHS", 680) + b"/OC /B BDC\n"
         + show("HIDDEN-GLYPHS", 650) + b"EMC\n" + show("VISIBLE-AFTER", 620)
         + b"EMC\n" + show("PUBLIC-AFTER", 570))
author("extraction-actual-mixed.pdf", mixed)
