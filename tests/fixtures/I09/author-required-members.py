"""Three required literal members share one container; no product writer."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
title = b'<< /Title (' + b'\xfe\xff' + 'object stream'.encode('utf-16-be') + b') >>'
page = b'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>'
pages = b'<< /Type /Pages /Kids [3 0 R] /Count 1 >>'
relative = [0, len(title)+1, len(title)+1+len(page)+1]
header = f'5 0 3 {relative[1]} 2 {relative[2]} '.encode()
decoded = header + title + b'\n' + page + b'\n' + pages
square = b'10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n'
pdf = bytearray(b'%PDF-1.7\n'); offsets = {}
for number,value in [(1,b'<< /Type /Catalog /Pages 2 0 R >>'),(4,b'<< /Length 36 >>\nstream\n'+square+b'endstream'),(6,f'<< /Type /ObjStm /N 3 /First {len(header)} /Length {len(decoded)} >>\nstream\n'.encode()+decoded+b'\nendstream')]:
    offsets[number]=len(pdf); pdf+=str(number).encode()+b' 0 obj\n'+value+b'\nendobj\n'
offsets[7]=len(pdf)
rows=[(0,0,65535),(1,offsets[1],0),(2,6,2),(2,6,1),(1,offsets[4],0),(2,6,0),(1,offsets[6],0),(1,offsets[7],0)]
index=b''.join(bytes([kind])+value.to_bytes(4,'big')+generation.to_bytes(2,'big') for kind,value,generation in rows)
pdf+=b'7 0 obj\n<< /Type /XRef /Size 8 /Root 1 0 R /Info 5 0 R /W [1 4 2] /Length 56 >>\nstream\n'+index+b'\nendstream\nendobj\nstartxref\n'+str(offsets[7]).encode()+b'\n%%EOF\n'
digest=lambda value:hashlib.sha256(value).hexdigest().upper()
receipt=dict(bytes=len(pdf),sha256=digest(pdf),objectOffsets=offsets,startxref=offsets[7],Size=8,indexRows=rows,indexBytes=56,N=3,First=len(header),headerPairs=[[5,relative[0]],[3,relative[1]],[2,relative[2]]],decodedBytes=len(decoded),decodedSha256=digest(decoded),requiredDistinctMembers=[2,3,5],fullDecodeLifetime=56+3*len(decoded)+36,contentBytes=36,contentSha256=digest(square),expectedTitle='object stream',mediaBox=[0,0,100,100],scope='Literal independent three distinct required-member full redecodes; no product counters')
for name,data in [('object-unfiltered-required.pdf',bytes(pdf)),('object-unfiltered-required.provenance.json',(json.dumps(receipt,indent=2)+'\n').encode())]:
    target=root/name;temporary=target.with_suffix(target.suffix+'.tmp');temporary.write_bytes(data);temporary.replace(target)
print(json.dumps(receipt))
