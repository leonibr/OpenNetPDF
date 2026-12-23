"""Eight coherent framing controls: header trivia, container kinds and selector fields."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
base = (root/'object-unfiltered-page.pdf').read_bytes()
start = base.index(b'stream\n', base.index(b'6 0 obj\n'))+7
decoded = base[start:start+101]
profiles = {
    'first-trivia': (7, '', None, None),
    'missing-container': (8, '', None, 9),
    'free-container': (8, '', (0,0,65535), None),
    'null-container': (8, '', (3,65535,65535), None),
    'filter-type': (8, ' /Filter 42', None, None),
    'filter-slot-type': (8, ' /Filter [/ASCIIHexDecode 42]', None, None),
    'parameter-count': (8, ' /Filter [/ASCIIHexDecode /FlateDecode] /DecodeParms [null]', None, None),
    'parameter-slot-type': (8, ' /Filter [/ASCIIHexDecode] /DecodeParms [42]', None, None),
}
for profile,(first,extra,container,missing) in profiles.items():
    pdf = bytearray(base[:200])
    pdf += f'6 0 obj\n<< /Type /ObjStm /N 2 /First {first} /Length 101{extra} >>\nstream\n'.encode()+decoded+b'\nendstream\nendobj\n'
    xref = len(pdf)
    rows = [(0,0,65535),(1,9,0),(1,58,0),(2,missing or 6,1),(1,115,0),(2,6,0),container or (1,200,0),(1,xref,0)]
    index = b''.join(bytes([kind])+value.to_bytes(4,'big')+generation.to_bytes(2,'big') for kind,value,generation in rows)
    pdf += b'7 0 obj\n<< /Type /XRef /Size 8 /Root 1 0 R /W [1 4 2] /Length 56 >>\nstream\n'+index+b'\nendstream\nendobj\nstartxref\n'+str(xref).encode()+b'\n%%EOF\n'
    digest=lambda data:hashlib.sha256(data).hexdigest().upper()
    receipt=dict(bytes=len(pdf),sha256=digest(pdf),decodedBytes=101,decodedSha256=digest(decoded),N=2,First=first,indexRows=rows,startxref=xref,extraDictionary=extra,expected='Supported page/header trivia' if profile=='first-trivia' else 'MalformedInput/PDF-001',scope='Independent raw offsets/Length/self/index framing. Negative selector profiles intentionally do not encode the declared codec and target preconstruction validation; no valid-PDF oracle claim for refusals.')
    stem='object-control-'+profile
    for name,data in [(stem+'.pdf',bytes(pdf)),(stem+'.provenance.json',(json.dumps(receipt,indent=2)+'\n').encode())]:
        target=root/name;temporary=target.with_suffix(target.suffix+'.tmp');temporary.write_bytes(data);temporary.replace(target)
print('Eight independently framed topology/parameter controls written.')
