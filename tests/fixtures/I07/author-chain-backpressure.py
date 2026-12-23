from pathlib import Path
import json,hashlib,base64,zlib
square=b"10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n"
# Every z reconstructs four literal PDF whitespace NUL bytes. This makes the
# downstream stage consume one input for five scheduler visits, slower than rows.
intermediate=b'z'*5000+base64.a85encode(square,adobe=False)+b'~>'
literal=b'\0'*20000+square
assert base64.a85decode(intermediate[:-2])==literal
intermediate += b' ' * (-len(intermediate) % 256)
predicted=bytes((value-(intermediate[i-1] if i%256 else 0))&255 for i,value in enumerate(intermediate))
reconstructed=bytearray()
for i,value in enumerate(predicted): reconstructed.append((value+(reconstructed[i-1] if i%256 else 0))&255)
assert reconstructed==intermediate
member=zlib.compress(predicted,level=0)
pdf=bytearray(b'%PDF-1.7\n');offsets=[]
for number,body in enumerate([
 b'<< /Type /Catalog /Pages 2 0 R >>',b'<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
 b'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>',
 b'<< /Length '+str(len(member)).encode()+b' /Filter [/FlateDecode /ASCII85Decode] /DecodeParms [<< /Predictor 2 /Columns 256 >> null] >>\nstream\n'+member+b'\nendstream'],1):
 offsets.append(len(pdf));pdf+=str(number).encode()+b' 0 obj\n'+body+b'\nendobj\n'
xref=len(pdf);pdf+=b'xref\n0 5\n0000000000 65535 f \n'
for offset in offsets:pdf+=f'{offset:010d} 00000 n \n'.encode()
pdf+=b'trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n'+str(xref).encode()+b'\n%%EOF\n'
here=Path(__file__).parent
(here/'chain-predictor-backpressure.pdf').write_bytes(pdf)
(here/'chain-predictor-backpressure-provenance.json').write_text(json.dumps({'pdfBytes':len(pdf),
 'pdfSha256':hashlib.sha256(pdf).hexdigest().upper(),'objectOffsets':offsets,'startxref':xref,
 'memberBytes':len(member),'inflatedP':len(intermediate),'reconstructedR':len(intermediate),
 'finalDecodedBytes':len(literal),'finalDecodedSha256':hashlib.sha256(literal).hexdigest().upper(),
 'literal':'5000 z groups ->20000 whitespace NULs plus independent six-operator36 square; producer rows feed slow ASCII85 pending output'},indent=2)+'\n',encoding='utf-8')
