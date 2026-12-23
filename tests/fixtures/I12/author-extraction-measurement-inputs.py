"""Additive independent measurement literals; no product parser or measurement calls."""
from pathlib import Path
import hashlib
import json
import re

here = Path(__file__).resolve().parent
sha = lambda b: hashlib.sha256(b).hexdigest().upper()
original = here / 'author-literal-pdfs.py'
assert sha(original.read_bytes()) == '537D1CE15D402BB2A351B738004110FE2D9EC92824E47C5DE03129160E178490'
ns = {'__file__': str(original)}
exec(compile(original.read_text().split('\nfixtures=[]')[0], str(original), 'exec'), ns)
wrapper, glyphs, plain, stream = [ns[k] for k in ('wrapper', 'glyphs', 'plain', 'stream')]

def assemble(objects):
    result = bytearray(b'%PDF-1.7\n%\xe2\xe3\xcf\xd3\n')
    offsets = []
    for number, body in enumerate(objects, 1):
        offsets.append(len(result))
        result.extend(f'{number} 0 obj\n'.encode() + body + b'\nendobj\n')
    xref = len(result)
    result.extend(f'xref\n0 {len(objects)+1}\n0000000000 65535 f \n'.encode())
    for offset in offsets:
        result.extend(f'{offset:010} 00000 n \n'.encode())
    result.extend(f'trailer\n<< /Size {len(objects)+1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n'.encode())
    return bytes(result)

rows = []
for representation in ('simple', 'identity'):
    simple = representation == 'simple'
    content = (b'BT /F1 8 Tf 1 0 0 1 40 700 Tm ' +
               (b'(' + b'H'*4096 + b')' if simple else b'<' + b'0048'*4096 + b'>') + b' Tj ET\n')
    data, _ = wrapper(content, {72:'H'}, {72:715}, {72:21}, simple=simple)
    text, expected = glyphs([72]*4096, {72:'H'}, {72:715}, size=8, simple=simple)
    rows.append({'profile':representation+'-long', 'file':'extraction-'+representation+'-long.pdf',
                 'data':data, 'expectedText':text, 'expectedGlyphs':plain(expected),
                 'query':'HH', 'expectedMatchStarts':list(range(4095)),
                 'declarations':{'contentAppearances':1, 'contentDecodedBytes':len(content),
                                 'formInvocationsPerExtraction':0, 'maximumFormDepth':0}})

source = here / 'simple-nested-repeated-form-resource-scope.pdf'
data = source.read_bytes()
prior = json.loads((here/'additional-literal-pdfs.json').read_bytes())
form = next(r for r in prior['fixtures'] if r['file'] == source.name)
assert sha(data) == form['sha256']
xref = int(re.search(rb'startxref\n(\d+)\n%%EOF\n$', data).group(1))
lines = data[xref:].splitlines()
count = int(lines[1].split()[1])
offsets = [int(r[:10]) for r in lines[3:3+count-1]]
objects = [data[a:b].split(b'obj\n',1)[1].rsplit(b'\nendobj\n',1)[0]
           for a,b in zip(offsets, offsets[1:]+[xref])]
content = b'q 1 0 0 1 40 600 cm ' + b'/Outer Do '*128 + b'Q\n'
objects[3] = stream(content)
expected = []
for _ in range(128):
    for template in form['expectedGlyphs'][:2]:
        glyph = dict(template)
        glyph['utf16Start'] = len(expected)
        expected.append(glyph)
rows.append({'profile':'form-repeated', 'file':'extraction-form-repeated.pdf',
             'data':assemble(objects), 'expectedText':'XA'*128, 'expectedGlyphs':expected,
             'query':'XA', 'expectedMatchStarts':list(range(0,256,2)),
             'declarations':{'contentAppearances':1,'contentDecodedBytes':len(content),
                             'formInvocationsPerExtraction':256, 'maximumFormDepth':2,
                             'outerAppearances':128, 'innerAppearances':128}})

for row in rows:
    target = here / row['file']
    if target.exists():
        raise SystemExit('Refusing to replace an input epoch: '+str(target))
for row in rows:
    data = row.pop('data')
    (here/row['file']).write_bytes(data)
    row.update(inputBytes=len(data), inputSha256=sha(data),
               expectedTextUtf8Sha256=sha(row['expectedText'].encode('utf-8')),
               expectedUtf16Units=len(row['expectedText'].encode('utf-16-be'))//2,
               expectedGlyphCount=len(row['expectedGlyphs']))
proof = {'scope':'Independent primary-rule input proof; default admission and licensed oracle still pending',
         'producerSha256':sha(Path(__file__).read_bytes()), 'sharedAuthorSha256':sha(original.read_bytes()),
         'fontSha256':sha(ns['font']), 'sourceFormSha256':sha(source.read_bytes()),
         'rights':'Exact unmodified accepted ABeeZee font; SIL OFL1.1, inherited upstream provenance and OFL.txt',
         'geometry':'Descriptor metric quads, not ink. Long lines extend outside page. Form root fallback remains XAXA despite qualified PdfPig XXXX.',
         'profiles':rows}
target = here/'extraction-measurement-input-proof.json'
assert not target.exists()
target.write_text(json.dumps(proof,indent=2)+'\n', encoding='utf-8')
print(json.dumps({'proofSha256':sha(target.read_bytes()), 'inputs':[{k:r[k] for k in ('profile','file','inputBytes','inputSha256')} for r in rows]}))
