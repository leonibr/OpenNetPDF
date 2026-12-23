"""Author original inert AcroForm inputs. No parser, renderer or output checks."""
from pathlib import Path


def literal(text):
    return b"(" + text.encode("ascii").replace(b"\\", b"\\\\").replace(b"(", b"\\(").replace(b")", b"\\)") + b")"


def refs(numbers):
    return b"[" + b" ".join(f"{n} 0 R".encode("ascii") for n in numbers) + b"]"


class Document:
    def __init__(self):
        self.objects = [b""] * 7
        self.fields = []
        self.annots = {3: [], 4: []}
        self.form_extra = b""

    def add(self, body):
        self.objects.append(body)
        return len(self.objects)

    def widget(self, body, page=3):
        number = self.add(b"<< /Type /Annot /Subtype /Widget /Rect [20 20 120 40] /F 4 /P "
                          + f"{page} 0 R ".encode("ascii") + body + b" >>")
        self.annots[page].append(number)
        return number

    def field(self, body, page=3):
        number = self.widget(body, page)
        self.fields.append(number)
        return number

    def appearance(self, body):
        return self.add(b"<< /Type /XObject /Subtype /Form /BBox [0 0 10 10] /Resources << >> /Length "
                        + str(len(body)).encode("ascii") + b" >>\nstream\n" + body + b"endstream")

    def write(self, name, absent=False):
        self.objects[0] = b"<< /Type /Catalog /Pages 2 0 R" + (b"" if absent else b" /AcroForm 7 0 R") + b" >>"
        self.objects[1] = b"<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"
        for page in (3, 4):
            self.objects[page - 1] = b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 5 0 R /Annots " + refs(self.annots[page]) + b" >>"
        self.objects[4] = b"<< /Length 0 >>\nstream\nendstream"
        self.objects[5] = b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"
        self.objects[6] = b"<< /Fields " + refs(self.fields) + b" /NeedAppearances true /DA (/F1 12 Tf 0 g) /DR << /Font << /F1 6 0 R >> >>" + self.form_extra + b" >>"
        result = bytearray(b"%PDF-1.7\n%\xe2\xe3\xcf\xd3\n")
        offsets = [0]
        for number, body in enumerate(self.objects, 1):
            offsets.append(len(result))
            result.extend(f"{number} 0 obj\n".encode("ascii") + body + b"\nendobj\n")
        start = len(result)
        result.extend(f"xref\n0 {len(offsets)}\n0000000000 65535 f \n".encode("ascii"))
        for offset in offsets[1:]:
            result.extend(f"{offset:010d} 00000 n \n".encode("ascii"))
        result.extend(f"trailer\n<< /Size {len(offsets)} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n".encode("ascii"))
        candidate = bytes(result)
        target = Path(__file__).resolve().parent / (name + ".pdf")
        temporary = target.with_suffix(".pdf.am-tmp")
        temporary.write_bytes(candidate)
        temporary.replace(target)


Document().write("absent", absent=True)
Document().write("empty")

d = Document()
d.field(b"/FT /Tx /T (profile) /V (Ashley) /DV (Initial) /MaxLen 64 /Q 1")
off = d.appearance(b"q Q\n")
on = d.appearance(b"0 g 0 0 10 10 re f\n")
ap = b" /AP << /N << /Off " + f"{off} 0 R /Yes {on} 0 R".encode("ascii") + b" >> >>"
d.field(b"/FT /Btn /T (check) /V /Yes /DV /Off /AS /Yes" + ap)
radio = d.add(b"")
widgets = []
for ordinal, page in enumerate((3, 4)):
    state = str(ordinal).encode("ascii")
    appearance = b" /AP << /N << /Off " + f"{off} 0 R /".encode("ascii") + state + f" {on} 0 R".encode("ascii") + b" >> >>"
    widgets.append(d.widget(f"/Parent {radio} 0 R /AS /".encode("ascii") + (state if ordinal == 0 else b"Off") + appearance, page))
d.objects[radio - 1] = b"<< /FT /Btn /Ff 32768 /T (radio) /V /0 /DV /1 /Opt [(first-export) (second-export)] /Kids " + refs(widgets) + b" >>"
d.fields.append(radio)
d.field(b"/FT /Btn /Ff 65536 /T (inert-button) /MK << /CA (No action) >>", 4)
d.field(b"/FT /Ch /Ff 131072 /T (combo) /Opt [(red) [(b) (Blue)]] /V (Blue) /DV (red)", 4)
d.field(b"/FT /Ch /Ff 2097152 /T (list) /Opt [(a) (a) (b)] /V [(a) (b)] /DV (a) /I [0 2] /TI 1", 4)
d.field(b"/FT /Sig /T (unsigned)", 4)
d.field(b"/FT /Tx /Ff 8192 /T (password) /V (synthetic-example-only) /DV (synthetic-default-only)", 4)
d.fields.append(d.add(b"<< /FT /Tx /T (widgetless) /DV (Default without current value) >>"))
link = d.add(b"<< /Type /Annot /Subtype /Link /Rect [20 60 120 80] /Dest [4 0 R /Fit] /Border [0 0 0] >>")
d.annots[3].insert(1, link)
d.write("all-types")

# A separate original permits repeated page1 without duplicating ordinal Opt
# widgets: both original radio widgets belong to nonrepeated page0.
d.objects[widgets[1] - 1] = d.objects[widgets[1] - 1].replace(b"/P 4 0 R", b"/P 3 0 R")
d.annots[4].remove(widgets[1])
d.annots[3].append(widgets[1])
d.write("assembly-all-types")

d = Document()
parent = d.add(b"")
child = d.widget(f"/Parent {parent} 0 R /T (child)".encode("ascii"), 4)
d.objects[parent - 1] = b"<< /T (parent) /FT /Tx /Ff 4096 /V (Inherited value) /DV (Inherited default) /DA (/F1 9 Tf 0 g) /Q 2 /MaxLen 80 /Kids " + refs([child]) + b" >>"
d.fields.append(parent)
d.write("inheritance")

d = Document()
parent = d.add(b"")
children = [d.widget(f"/Parent {parent} 0 R /FT /Tx /V (One logical field)".encode("ascii"), page) for page in (3, 4)]
d.objects[parent - 1] = b"<< /T (shared) /FT /Tx /V (One logical field) /Kids " + refs(children) + b" >>"
d.fields.append(parent)
d.write("unnamed")

d = Document()
off = d.appearance(b"q Q\n")
on = d.appearance(b"0 g 0 0 10 10 re f\n")
parent = d.add(b"")
children = []
for ordinal, page in enumerate((3, 4)):
    state = str(ordinal).encode("ascii")
    ap = b" /AP << /N << /Off " + f"{off} 0 R /".encode("ascii") + state + f" {on} 0 R".encode("ascii") + b" >> >>"
    children.append(d.widget(f"/Parent {parent} 0 R /FT /Btn /AS /".encode("ascii")
                             + (state if ordinal == 0 else b"Off") + ap, page))
d.objects[parent - 1] = b"<< /T (shared-radio) /FT /Btn /Ff 32768 /V /0 /DV /1 /Opt [(first-export) (second-export)] /Kids " + refs(children) + b" >>"
d.fields.append(parent)
d.write("unnamed-buttons")

d = Document()
xml = ('<body xmlns="http://www.w3.org/1999/xhtml" '
       'xmlns:xfa="http://www.xfa.org/schema/xfa-data/1.0" '
       'xfa:contentType="text/html" xfa:APIVersion="AM:1.0" xfa:spec="XFA 2.4">'
       '<p style="text-align:left"><b>Rich</b> <i>text</i> '
       '<span style="font-size:12pt;color:#224466">metadata</span></p></body>')
d.field(b"/FT /Tx /Ff 33554432 /T (rich) /V (Rich text metadata) /RV "
        + literal(xml) + b" /DS (font:normal normal 12pt Helvetica)")
d.write("rich-text")

# Synthetic password metadata: the public snapshot must hide RV and DS independently
# of the RichText bit, while the private preservation graph retains the originals.
d = Document()
d.field(b"/FT /Tx /Ff 8192 /T (password-rich) /V (synthetic-only) /DV (synthetic-reset) /RV "
        + literal(xml) + b" /DS (font:normal normal 12pt Helvetica)")
d.field(b"/FT /Tx /Ff 8192 /T (password-style-only) /DS (font-size:12pt)", 4)
d.field(b"/FT /Tx /Ff 8192 /T (password-empty-style) /DS ()", 4)
d.field(b"/FT /Tx /Ff 8192 /T (password-no-rich-data)", 4)
d.write("password-rich")

for control in ("name", "parent", "page", "cycle", "action", "xfa", "signed", "lock", "unsafe-xml"):
    d = Document()
    body = b"/FT /Tx /T (field)"
    if control == "name":
        body = b"/FT /Tx /T (invalid.partial)"
    elif control == "parent":
        body += b" /Parent 7 0 R"
    elif control == "page":
        body += b" /P 4 0 R"
        # Use a single P entry with a deliberately inconsistent page backlink.
        n = d.add(b"<< /Type /Annot /Subtype /Widget /Rect [0 0 10 10] " + body + b" >>")
        d.annots[3].append(n)
        d.fields.append(n)
        d.write(control)
        continue
    elif control == "cycle":
        n = d.add(b"<< /T (cycle) /Kids [8 0 R] /Parent 8 0 R >>")
        d.fields.append(n)
        d.write(control)
        continue
    elif control == "action":
        body += b" /AA << /K << /S /JavaScript /JS (inert hostile control) >> >>"
    elif control == "xfa":
        d.form_extra = b" /XFA [(template) (inert)]"
    elif control == "signed":
        body = b"/FT /Sig /T (signed) /V << /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 0 0 0] /Contents <> >>"
    elif control == "lock":
        body = b"/FT /Sig /T (locked) /Lock << /Type /SigFieldLock /Action /All >>"
    elif control == "unsafe-xml":
        body += b" /Ff 33554432 /RV " + literal('<!DOCTYPE body [<!ENTITY forbidden "inert">]><body>&forbidden;</body>') + b" /DS (font-size:12pt)"
    d.field(body)
    d.write(control)
