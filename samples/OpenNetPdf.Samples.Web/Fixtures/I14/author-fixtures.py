"""Deterministic sample-asset authoring only; never runs the PDF library or tests.

Run from the repository root. Existing licensed JPEG bytes and I12 font objects
are copied verbatim; PDF envelopes, content, lengths and classic xref are authored.
"""
from pathlib import Path
import re

root = Path.cwd()
assets = root / 'samples/PdfLibrary.Web/wwwroot/fixtures/i14'
destination = root / 'samples/PdfLibrary.Web/Fixtures/I14'

def stream(header, payload):
    return b'<< ' + header + b' /Length ' + str(len(payload)).encode('ascii') + b' >>\nstream\n' + payload + b'\nendstream'

def pdf(objects):
    data = bytearray(b'%PDF-1.7\n%\xe2\xe3\xcf\xd3\n')
    offsets = {}
    for number, body in sorted(objects.items()):
        offsets[number] = len(data)
        data += f'{number} 0 obj\n'.encode('ascii') + body + b'\nendobj\n'
    xref = len(data)
    count = max(objects) + 1
    data += f'xref\n0 {count}\n'.encode('ascii') + b'0000000000 65535 f \n'
    for number in range(1, count):
        data += (f'{offsets[number]:010} 00000 n \n' if number in offsets else '0000000000 00000 f \n').encode('ascii')
    data += f'trailer\n<< /Size {count} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n'.encode('ascii')
    return bytes(data)

def base(resources, content):
    return {1: b'<< /Type /Catalog /Pages 2 0 R >>',
            2: b'<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
            3: b'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources ' + resources + b' /Contents 4 0 R >>',
            4: stream(b'', content)}

gray = (assets / 'gray-candidate-64x64-jfif102.jpg').read_bytes()
rgb = (assets / 'rgb-candidate-64x64-jfif102.jpg').read_bytes()
def image(payload, color):
    return stream(b'/Type /XObject /Subtype /Image /Width 64 /Height 64 /BitsPerComponent 8 /ColorSpace /' + color + b' /Filter /DCTDecode', payload)

for name, payload, color, repeats in [('gray', gray, b'DeviceGray', 1), ('rgb', rgb, b'DeviceRGB', 1), ('repeated', rgb, b'DeviceRGB', 2)]:
    objects = base(b'<< /XObject << /Im 5 0 R >> >>', b'q 128 0 0 128 40 400 cm /Im Do Q\n' * repeats)
    objects[5] = image(payload, color)
    (destination / f'{name}.pdf').write_bytes(pdf(objects))

objects = base(b'<< /XObject << /Fm 6 0 R /Im 5 0 R >> >>', b'/Fm Do\n')
objects[5] = image(rgb, b'DeviceRGB')
objects[6] = stream(b'/Type /XObject /Subtype /Form /BBox [0 0 612 792]', b'q 128 0 0 128 40 400 cm /Im Do Q\n')
(destination / 'form.pdf').write_bytes(pdf(objects))

# Copy existing I12 font/width/CMap objects using its literal classic xref offsets.
# No PDF consumer, font decoder or JPEG codec is executed during asset authoring.
source = (root / 'tests/fixtures/I12/simple-truetype-basic.pdf').read_bytes()
xref_at = int(re.search(rb'startxref\s+(\d+)\s+%%EOF', source).group(1))
lines = source[xref_at:].splitlines()
first, count = map(int, lines[1].split())
entries = {first + index: int(row.split()[0]) for index, row in enumerate(lines[2:2 + count]) if row.split()[2] == b'n'}
ordered = sorted(entries.values()) + [xref_at]
font_objects = {}
for number in range(5, 11):
    if number not in entries:
        continue
    begin = entries[number]
    end = ordered[ordered.index(begin) + 1]
    envelope = source[begin:end].strip()
    font_objects[number] = envelope[envelope.index(b'\n') + 1:envelope.rfind(b'endobj')].strip()
objects = base(b'<< /Font << /F1 5 0 R >> /XObject << /Fm 12 0 R /Im 11 0 R >> >>', b'/Fm Do\n')
objects.update(font_objects)
objects[11] = image(rgb, b'DeviceRGB')
content = b'BT /F1 10 Tf 1 0 0 1 40 700 Tm (H A!) Tj ET\nq 128 0 0 128 40 400 cm /Im Do Q\nBT /F1 10 Tf 1 0 0 1 40 680 Tm (H A!) Tj ET\n'
objects[4] = stream(b'/Filter /ASCIIHexDecode', b'/Fm Do\n'.hex().upper().encode('ascii') + b'>')
objects[12] = stream(b'/Type /XObject /Subtype /Form /BBox [0 0 612 792] /Filter /ASCIIHexDecode', content.hex().upper().encode('ascii') + b'>')
(destination / 'mixed-filtered.pdf').write_bytes(pdf(objects))
