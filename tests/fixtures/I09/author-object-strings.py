"""Independent literal and hex text controls in required compressed Info."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
cases = [('octal', b'(\\376\\377\\000A\\000\\050\\000B\\000\\051)', 'A(B)'),
         ('nested', b'(\xfe\xff\x00A\x00(\x00B\x00))', 'A(B)'),
         ('lines', b'(\xfe\xff\x00A\x00\r\n\x00B\\\r\n\x00C)', 'A\nBC'),
         ('hex', b'< FE FF 00 41 00 28 00 42 00 29 >', 'A(B)'),
         ('oddhex', b'<FEFF004>', '@')]
receipts = []
for name, text, expected in cases:
    info = b'<< /Title '+text+b' >>'
    page = b'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>'
    pages = b'<< /Type /Pages /Kids [3 0 R] /Count 1 >>'
    header = f'5 0 3 {len(info)+1} 2 {len(info)+len(page)+2} '.encode()
    decoded = header+info+b'\n'+page+b'\n'+pages
    square = b'10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n'
    pdf = bytearray(b'%PDF-1.7\n'); offsets = {}
    for number,value in [(1,b'<< /Type /Catalog /Pages 2 0 R >>'),(4,b'<< /Length 36 >>\nstream\n'+square+b'endstream'),(6,f'<< /Type /ObjStm /N 3 /First {len(header)} /Length {len(decoded)} >>\nstream\n'.encode()+decoded+b'\nendstream')]:
        offsets[number]=len(pdf);pdf+=str(number).encode()+b' 0 obj\n'+value+b'\nendobj\n'
    offsets[7]=len(pdf)
    rows=[(0,0,65535),(1,offsets[1],0),(2,6,2),(2,6,1),(1,offsets[4],0),(2,6,0),(1,offsets[6],0),(1,offsets[7],0)]
    binary=b''.join(bytes([kind])+value.to_bytes(4,'big')+generation.to_bytes(2,'big') for kind,value,generation in rows)
    pdf+=b'7 0 obj\n<< /Type /XRef /Size 8 /Root 1 0 R /Info 5 0 R /W [1 4 2] /Length 56 >>\nstream\n'+binary+b'\nendstream\nendobj\nstartxref\n'+str(offsets[7]).encode()+b'\n%%EOF\n'
    receipt=dict(profile=name,bytes=len(pdf),sha256=hashlib.sha256(pdf).hexdigest().upper(),N=3,First=len(header),decodedBytes=len(decoded),rawTextBytes=len(text),expectedTitle=expected,header=header.decode(),objectOffsets=offsets,indexRows=rows,scope='Independent literal lexical controls; positive oracle only')
    for suffix,data in [('.pdf',bytes(pdf)),('.provenance.json',(json.dumps(receipt,indent=2)+'\n').encode())]:
        target=root/('object-string-'+name+suffix);temporary=target.with_suffix(target.suffix+'.tmp');temporary.write_bytes(data);temporary.replace(target)
    receipts.append(receipt)
print(json.dumps(receipts))
