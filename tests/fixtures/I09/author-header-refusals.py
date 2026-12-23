"""Eight intentional header/index refusals, independently framed from retained literals."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
base = (root/'object-unfiltered-page.pdf').read_bytes()
data_begin = base.index(b'stream\n',base.index(b'6 0 obj\n'))+7
body = base[data_begin+8:data_begin+101]
assert body.startswith(b'null\n<< /Type /Page') and len(body) == 93
headers = dict(index=b'5 0 3 5 ', number=b'5 0 9 5 ', duplicate=b'5 0 5 5 ', negative=b'5 0 3 -1 ', overflow=b'5 0 3 9223372036854775808 ', nonincreasing=b'5 0 3 0 ', first=b'5 0 3 5 ', empty=b'5 0 3 93 ')
for profile,header in headers.items():
    decoded = header+body
    first = 6 if profile == 'first' else len(header)
    pdf = bytearray(base[:200])
    pdf += f'6 0 obj\n<< /Type /ObjStm /N 2 /First {first} /Length {len(decoded)} >>\nstream\n'.encode()+decoded+b'\nendstream\nendobj\n'
    startxref = len(pdf)
    rows = [(0,0,65535),(1,9,0),(1,58,0),(2,6,2 if profile == 'index' else 1),(1,115,0),(2,6,0),(1,200,0),(1,startxref,0)]
    index = b''.join(bytes([kind])+value.to_bytes(4,'big')+gen.to_bytes(2,'big') for kind,value,gen in rows)
    pdf += b'7 0 obj\n<< /Type /XRef /Size 8 /Root 1 0 R /W [1 4 2] /Length 56 >>\nstream\n'+index+b'\nendstream\nendobj\nstartxref\n'+str(startxref).encode()+b'\n%%EOF\n'
    sha = lambda value: hashlib.sha256(value).hexdigest().upper()
    receipt = dict(bytes=len(pdf),sha256=sha(pdf),N=2,First=first,header=header.decode(),decodedBytes=len(decoded),decodedSha256=sha(decoded),indexRows=rows,startxref=startxref,expectedRefusal='MalformedInput/PDF-001',scope='Intentional '+profile+' header/index violation, raw offsets/Length/Size/self framing independently coherent; not a valid-member oracle')
    stem = 'object-header-'+profile
    for name,data in [(stem+'.pdf',bytes(pdf)),(stem+'.provenance.json',(json.dumps(receipt,indent=2)+'\n').encode())]:
        target=root/name; temporary=target.with_suffix(target.suffix+'.tmp'); temporary.write_bytes(data); temporary.replace(target)
print('Eight independently framed intentional header refusals written.')
