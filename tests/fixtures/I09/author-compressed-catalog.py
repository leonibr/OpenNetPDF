"""Independent compressed Catalog with three ordinary required page/info values."""
import hashlib,json
from pathlib import Path
root=Path(__file__).resolve().parent
catalog=b'<< /Type /Catalog /Pages 2 0 R >>'
decoded=b'1 0 '+catalog
square=b'10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n'
values=[(2,b'<< /Type /Pages /Kids [3 0 R] /Count 1 >>'),(3,b'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>'),(4,b'<< /Length 36 >>\nstream\n'+square+b'endstream'),(5,b'<< /Title (\xfe\xff'+ 'object stream'.encode('utf-16-be')+b') >>'),(6,f'<< /Type /ObjStm /N 1 /First 4 /Length {len(decoded)} >>\nstream\n'.encode()+decoded+b'\nendstream')]
pdf=bytearray(b'%PDF-1.7\n');offsets={}
for number,value in values:
    offsets[number]=len(pdf);pdf+=f'{number} 0 obj\n'.encode()+value+b'\nendobj\n'
xref=len(pdf);offsets[7]=xref
rows=[(0,0,65535),(2,6,0)]+[(1,offsets[n],0) for n in range(2,8)]
index=b''.join(bytes([kind])+value.to_bytes(4,'big')+gen.to_bytes(2,'big') for kind,value,gen in rows)
pdf+=b'7 0 obj\n<< /Type /XRef /Size 8 /Root 1 0 R /Info 5 0 R /W [1 4 2] /Length 56 >>\nstream\n'+index+b'\nendstream\nendobj\nstartxref\n'+str(xref).encode()+b'\n%%EOF\n'
receipt=dict(bytes=len(pdf),sha256=hashlib.sha256(pdf).hexdigest().upper(),N=1,First=4,decodedBytes=len(decoded),headerPairs=[[1,0]],decodedHex=decoded.hex(),indexRows=rows,startxref=xref,objectOffsets=offsets,expectedTitle='object stream',mediaBox=[0,0,100,100],scope='Independent literal compressed Catalog positive; other required values ordinary, all raw offsets/self/framing worked.')
for name,data in [('object-compressed-catalog.pdf',bytes(pdf)),('object-compressed-catalog.provenance.json',(json.dumps(receipt,indent=2)+'\n').encode())]:
    target=root/name;temporary=target.with_suffix(target.suffix+'.tmp');temporary.write_bytes(data);temporary.replace(target)
print(json.dumps(receipt))
