"""Author original fixed PDF grammar examples; never invoke the library or a renderer.

ISO 32000-1:2008 7.9.6/7.9.7, 12.3.2/12.3.3, 12.4.2 and 12.5.6.5.
Offsets/stream lengths are mechanical file authoring, not a verification manifest.
"""
from pathlib import Path
import os
import sys

ROOT = Path(__file__).resolve().parent


def pdf(name: str, catalog: str, page: str = "", extra: tuple[str | bytes, ...] = ()):
    if len(sys.argv) > 1 and name not in sys.argv[1:]:
        return
    objects = [f"<< /Type /Catalog /Pages 2 0 R {catalog} >>",
               "<< /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] >>",
               f"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 400] /Resources << >> {page} >>",
               "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 400] /Resources << >> >>", *extra]
    data = bytearray(b"%PDF-1.7\n")
    offsets = [0]
    for number, obj in enumerate(objects, 1):
        offsets.append(len(data))
        data += f"{number} 0 obj\n".encode("ascii")
        data += obj if isinstance(obj, bytes) else obj.encode("ascii")
        data += b"\nendobj\n"
    start = len(data)
    data += f"xref\n0 {len(offsets)}\n0000000000 65535 f \n".encode("ascii")
    for offset in offsets[1:]:
        data += f"{offset:010d} 00000 n \n".encode("ascii")
    data += f"trailer\n<< /Size {len(offsets)} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n".encode("ascii")
    candidate = ROOT / (name + ".pdf.tmp")
    candidate.write_bytes(bytes(data))
    os.replace(candidate, ROOT / (name + ".pdf"))


def text(value: str):
    return "<FEFF" + value.encode("utf-16-be").hex().upper() + ">"


name = text("章/東京")
pdf("destinations-native", "/Dests << /Legacy << /D [3 0 R /Fit] >> >> /Names << /Dests 5 0 R >>",
    "/Annots [6 0 R 7 0 R]", (
        f"<< /Names [{name} [4 0 R /FitH null]] >>",
        "<< /Type /Annot /Subtype /Link /Rect [20 20 200 60] /Dest /Legacy /Border [0 0 0] >>",
        f"<< /Type /Annot /Subtype /Link /Rect [20 80 200 120] /A << /S /GoTo /D {name} >> /Border [0 0 0] >>"))

# A normal appearance Form is typed separately from page content. Its red outline
# and explicit border/highlight are source data; SetPageLinks cannot reproduce it.
appearance = b"q 1 0 0 RG 2 w 1 1 98 38 re S Q\n"
appearance_stream = (f"<< /Type /XObject /Subtype /Form /BBox [0 0 100 40] /Resources << >> /Length {len(appearance)} >>\nstream\n".encode("ascii")
                     + appearance + b"endstream")
pdf("links-native-style", "", "/Annots [5 0 R 6 0 R]", (
    "<< /Type /Annot /Subtype /Link /Rect [20 40 120 80] /QuadPoints [20 40 120 40 120 80 20 80] /Contents (Native red appearance) /F 4 /Dest [4 0 R /XYZ 20 360 null] /Border [0 0 2] /C [1 0 0] /H /P /AP << /N 7 0 R >> >>",
    "<< /Type /Annot /Subtype /Link /Rect [20 100 220 140] /F 4 /A << /S /URI /URI (https://example.invalid/native) >> /Border [0 0 1] /H /N >>",
    appearance_stream))

pdf("destination-missing", "/Dests << /broken [1 0 R /Fit] >>")
# Duplicate name-tree keys reach the navigation-owned error; duplicate dictionary
# keys are rejected earlier by the general PDF grammar reader.
pdf("destination-duplicate", "/Names << /Dests << /Names [<FEFF006400750070> [3 0 R /Fit] <FEFF006400750070> [4 0 R /Fit]] >> >>")
pdf("labels-missing-zero", "/PageLabels << /Nums [1 << /S /D >>] >>")
pdf("labels-unsorted", "/PageLabels << /Nums [1 << /S /D >> 0 << /S /r >>] >>")
pdf("outline-cycle", "/Outlines 5 0 R", extra=(
    "<< /Type /Outlines /First 6 0 R /Last 6 0 R /Count 1 >>",
    "<< /Title (Cycle) /Parent 5 0 R /Next 6 0 R /Prev 6 0 R /Dest [3 0 R /Fit] >>"))
pdf("outline-javascript", "/Outlines 5 0 R", extra=(
    "<< /Type /Outlines /First 6 0 R /Last 6 0 R /Count 1 >>",
    "<< /Title (Never execute) /Parent 5 0 R /A << /S /JavaScript /JS (void 0) >> >>"))
pdf("link-rectangle", "", "/Annots [5 0 R]", (
    "<< /Type /Annot /Subtype /Link /Rect [20 40 20 80] /Dest [4 0 R /Fit] >>",))
pdf("link-launch", "", "/Annots [5 0 R]", (
    "<< /Type /Annot /Subtype /Link /Rect [20 40 120 80] /A << /S /Launch /F (never-open) >> >>",))
pdf("link-next", "", "/Annots [5 0 R]", (
    "<< /Type /Annot /Subtype /Link /Rect [20 40 120 80] /A << /S /URI /URI (https://example.invalid/) /Next << /S /URI /URI (https://example.invalid/next) >> >> >>",))
