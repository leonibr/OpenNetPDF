from pathlib import Path
import base64,hashlib,json
raw=b"10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n"
encoded=base64.a85encode(raw,adobe=False)+b'~>'
pdf=bytearray(b'%PDF-1.7\n');offsets=[];starts=[]
bodies=[b'<< /Type /Catalog /Pages 2 0 R >>',b'<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>']
for content in [5,6]:bodies.append(b'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents '+str(content).encode()+b' 0 R >>')
for _ in range(2):bodies.append(b'<< /Length 47 /Filter /ASCII85Decode >>\nstream\n'+encoded+b'\nendstream')
for n,body in enumerate(bodies,1):
 offsets.append(len(pdf));prefix=str(n).encode()+b' 0 obj\n'
 if n in [5,6]:starts.append(len(pdf)+len(prefix)+body.index(b'stream\n')+7)
 pdf+=prefix+body+b'\nendobj\n'
xref=len(pdf);pdf+=b'xref\n0 7\n0000000000 65535 f \n'
for offset in offsets:pdf+=f'{offset:010d} 00000 n \n'.encode()
pdf+=b'trailer\n<< /Size 7 /Root 1 0 R >>\nstartxref\n'+str(xref).encode()+b'\n%%EOF\n'
r=Path(__file__).parent
(r/'ascii85-two-pages.pdf').write_bytes(pdf)
(r/'ascii85-two-pages-provenance.json').write_text(json.dumps({'pdfBytes':len(pdf),'pdfSha256':hashlib.sha256(pdf).hexdigest().upper(),'objectOffsets':offsets,'startxref':xref,'streamDataStarts':starts,'encodedBytesPerStream':47,'decodedBytesPerStream':36,'summedLifetimeBytes':72,'decodedPerStreamHex':raw.hex().upper(),'qualification':'Two separate canonical ASCII85 square streams; second origin proves prior36 bytes remain charged'},indent=2)+'\n',encoding='utf-8')
