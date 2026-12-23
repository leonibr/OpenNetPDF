"""Additive fixed rotated-metric demo input, preserving the licensed font bytes."""
import hashlib, json, re
from pathlib import Path
here = Path(__file__).resolve().parent
sha = lambda b: hashlib.sha256(b).hexdigest().upper()
data = (here / 'simple-truetype-basic.pdf').read_bytes()
assert sha(data) == '5634DED45DD28F00B2B25F8F08A9DBA45143AD3F4C199395DCBF63E07E7B2A75'
start = int(re.search(rb'startxref\n(\d+)\n%%EOF\n$', data).group(1))
rows = data[start:].splitlines(); count = int(rows[1].split()[1])
offsets = [int(r[:10]) for r in rows[3:3+count-1]]
objects = [data[a:b].split(b'obj\n', 1)[1].rsplit(b'\nendobj\n', 1)[0]
           for a, b in zip(offsets, offsets[1:] + [start])]
content = b'BT /F1 10 Tf 0 1 -1 0 40 700 Tm (H) Tj ET\n'
objects[3] = f'<< /Length {len(content)} >>\nstream\n'.encode() + content + b'\nendstream'
out = bytearray(b'%PDF-1.7\n%\xe2\xe3\xcf\xd3\n'); positions = []
for number, obj in enumerate(objects, 1):
    positions.append(len(out)); out.extend(f'{number} 0 obj\n'.encode() + obj + b'\nendobj\n')
xref = len(out); out.extend(f'xref\n0 {len(objects)+1}\n0000000000 65535 f \n'.encode())
for position in positions: out.extend(f'{position:010} 00000 n \n'.encode())
out.extend(f'trailer\n<< /Size {len(objects)+1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n'.encode())
target = here / 'literal-rotated-metric.pdf'; assert not target.exists(); target.write_bytes(out)
manifest = dict(sourceSha256=sha(data), producerSha256=sha(Path(__file__).read_bytes()),
    file=target.name, bytes=len(out), sha256=sha(out), expectedText='H', baseline=[40,700],
    advance=[0,7.15], metricQuad=[[42.62,700],[42.62,707.15],[30.8,707.15],[30.8,700]],
    provenance='Exact unchanged ABeeZee/OFL program from accepted Simple TrueType wrapper',
    qualification='Declared metric corners from width715/ascent920/descent-262 at10pt; not ink bounds')
record = here / 'literal-rotated-metric.json'; assert not record.exists()
record.write_text(json.dumps(manifest, indent=2)+'\n', encoding='utf-8')
print(json.dumps(manifest))
