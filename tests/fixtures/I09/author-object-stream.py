"""Literal independent first required Page member, unordered object numbers."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
page = b'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>'
header = b'5 0 3 5 '
body = b'null\n' + page
decoded = header + body
square = b'10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n'
pdf = bytearray(b'%PDF-1.7\n')
offsets = {}
for number, value in [(1,b'<< /Type /Catalog /Pages 2 0 R >>'), (2,b'<< /Type /Pages /Kids [3 0 R] /Count 1 >>'), (4,b'<< /Length 36 >>\nstream\n'+square+b'endstream'), (6,b'<< /Type /ObjStm /N 2 /First 8 /Length '+str(len(decoded)).encode()+b' >>\nstream\n'+decoded+b'\nendstream')]:
    offsets[number] = len(pdf)
    pdf += str(number).encode()+b' 0 obj\n'+value+b'\nendobj\n'
offsets[7] = len(pdf)
rows = [(0,0,65535),(1,offsets[1],0),(1,offsets[2],0),(2,6,1),(1,offsets[4],0),(2,6,0),(1,offsets[6],0),(1,offsets[7],0)]
index = b''.join(bytes([kind])+value.to_bytes(4,'big')+generation.to_bytes(2,'big') for kind,value,generation in rows)
pdf += b'7 0 obj\n<< /Type /XRef /Size 8 /Root 1 0 R /W [1 4 2] /Length 56 >>\nstream\n'+index+b'\nendstream\nendobj\nstartxref\n'+str(offsets[7]).encode()+b'\n%%EOF\n'
digest = lambda value: hashlib.sha256(value).hexdigest().upper()
receipt = dict(bytes=len(pdf),sha256=digest(pdf),objectOffsets=offsets,startxref=offsets[7],Size=8,W=[1,4,2],indexBytes=56,indexRows=rows,N=2,First=8,headerPairs=[[5,0],[3,5]],decodedBytes=len(decoded),decodedSha256=digest(decoded),selectedObject=3,selectedMemberIndex=1,contentBytes=36,contentSha256=digest(square),mediaBox=[0,0,100,100],pathBounds=[10,10,30,30],scope='Literal stdlib byte authoring; no product writer or decoded body cache')
for name,data in [('object-unfiltered-page.pdf',bytes(pdf)),('object-unfiltered-page.provenance.json',(json.dumps(receipt,indent=2)+'\n').encode())]:
    target=root/name
    temporary=target.with_suffix(target.suffix+'.tmp');temporary.write_bytes(data);temporary.replace(target)
print(json.dumps(receipt))
