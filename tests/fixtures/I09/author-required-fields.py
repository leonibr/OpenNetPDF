"""Required ObjStm dictionary fields and normative null omission, independent framing."""
import hashlib
import json
from pathlib import Path

root=Path(__file__).resolve().parent
base=(root/'object-unfiltered-page.pdf').read_bytes()
begin=base.index(b'stream\n',base.index(b'6 0 obj\n'))+7
decoded=base[begin:begin+101]
profiles={
    'missing-n': '/First 8 /Length 101',
    'negative-n': '/N -1 /First 8 /Length 101',
    'first-type': '/N 2 /First /Wrong /Length 101',
    'negative-first': '/N 2 /First -1 /Length 101',
    'length-type': '/N 2 /First 8 /Length /Wrong',
    'missing-length': '/N 2 /First 8',
    'unknown-key': '/N 2 /First 8 /Length 101 /Unexpected 1',
    'null-options': '/N 2 /First 8 /Length 101 /Filter null /DecodeParms null /Extends null /Unexpected null',
}
for profile,fields in profiles.items():
    pdf=bytearray(base[:200])
    pdf+=f'6 0 obj\n<< /Type /ObjStm {fields} >>\nstream\n'.encode()+decoded+b'\nendstream\nendobj\n'
    xref=len(pdf)
    rows=[(0,0,65535),(1,9,0),(1,58,0),(2,6,1),(1,115,0),(2,6,0),(1,200,0),(1,xref,0)]
    index=b''.join(bytes([kind])+value.to_bytes(4,'big')+gen.to_bytes(2,'big') for kind,value,gen in rows)
    pdf+=b'7 0 obj\n<< /Type /XRef /Size 8 /Root 1 0 R /W [1 4 2] /Length 56 >>\nstream\n'+index+b'\nendstream\nendobj\nstartxref\n'+str(xref).encode()+b'\n%%EOF\n'
    receipt=dict(bytes=len(pdf),sha256=hashlib.sha256(pdf).hexdigest().upper(),dictionaryFields=fields,decodedBytes=101,indexRows=rows,startxref=xref,expected='Supported' if profile=='null-options' else 'UnsupportedFeature/PDF-001' if profile=='unknown-key' else 'MalformedInput/PDF-001',scope='Required typed dictionary validation; raw offsets/actual encoded extent/self coherent, absent or wrong Length deliberately violates required dictionary rather than declaring valid framing.')
    for name,data in [('object-field-'+profile+'.pdf',bytes(pdf)),('object-field-'+profile+'.provenance.json',(json.dumps(receipt,indent=2)+'\n').encode())]:
        target=root/name;temporary=target.with_suffix(target.suffix+'.tmp');temporary.write_bytes(data);temporary.replace(target)
print('Eight independent required-field controls written.')
