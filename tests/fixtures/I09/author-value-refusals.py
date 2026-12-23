"""Independently framed forbidden selected values and container representations."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
base = (root/'object-unfiltered-page.pdf').read_bytes()
data = base.index(b'stream\n',base.index(b'6 0 obj\n'))+7
page = base[data+13:data+101]
assert page.startswith(b'<< /Type /Page')
profiles = ['reference','stream','wrapper','second','generation','contents','compressed-container','wrong-container-type']
for profile in profiles:
    selected = dict(reference=b'1 0 R',stream=page+b'\nstream\n\nendstream',wrapper=b'3 0 obj\n'+page+b'\nendobj',second=page+b'\nfalse').get(profile,page)
    header = b'4 0 3 5 ' if profile == 'contents' else b'5 0 3 5 '
    decoded = header+b'null\n'+selected
    prefix = base[:200]
    if profile == 'generation': prefix = prefix.replace(b'/Kids [3 0 R]',b'/Kids [3 1 R]')
    pdf = bytearray(prefix)
    kind = 'Page' if profile == 'wrong-container-type' else 'ObjStm'
    pdf += f'6 0 obj\n<< /Type /{kind} /N 2 /First 8 /Length {len(decoded)} >>\nstream\n'.encode()+decoded+b'\nendstream\nendobj\n'
    startxref = len(pdf)
    rows = [(0,0,65535),(1,9,0),(1,58,0),(2,6,1),(1,115,0),(2,6,0),(1,200,0),(1,startxref,0)]
    if profile == 'contents': rows[4]=(2,6,0);rows[5]=(3,0,0)
    if profile == 'compressed-container': rows[6]=(2,6,0)
    index = b''.join(bytes([entry_kind])+value.to_bytes(4,'big')+gen.to_bytes(2,'big') for entry_kind,value,gen in rows)
    pdf += b'7 0 obj\n<< /Type /XRef /Size 8 /Root 1 0 R /W [1 4 2] /Length 56 >>\nstream\n'+index+b'\nendstream\nendobj\nstartxref\n'+str(startxref).encode()+b'\n%%EOF\n'
    sha=lambda value:hashlib.sha256(value).hexdigest().upper()
    receipt=dict(bytes=len(pdf),sha256=sha(pdf),N=2,First=8,header=header.decode(),selectedValueHex=selected.hex().upper(),decodedBytes=len(decoded),decodedSha256=sha(decoded),indexRows=rows,startxref=startxref,expectedRefusal='MalformedInput/PDF-001',scope='Intentional '+profile+' selected-value/required-representation violation; offsets and framing coherent, not a valid-page oracle')
    stem='object-value-'+profile
    for name,payload in [(stem+'.pdf',bytes(pdf)),(stem+'.provenance.json',(json.dumps(receipt,indent=2)+'\n').encode())]:
        target=root/name;temporary=target.with_suffix(target.suffix+'.tmp');temporary.write_bytes(payload);temporary.replace(target)
print('Eight independently framed selected-value/container refusals written.')
