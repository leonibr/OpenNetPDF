from pathlib import Path
import base64,hashlib,json
# Independent canonical PDF ASCII85 spelling; no product encoder or writer.
raw=b"10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n"
encoded=base64.a85encode(raw,adobe=False)+b"~>"
assert encoded[:5] == b"0ea_)"
# Hand-worked nonzero firstgroup: 31302031 =825237553, digits15/68/64/62/8.
assert 15*85**4+68*85**3+64*85**2+62*85+8==825237553
pdf=bytearray(b"%PDF-1.7\n");offsets=[]
for n,body in enumerate([b"<< /Type /Catalog /Pages 2 0 R >>",b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>",b"<< /Length "+str(len(encoded)).encode()+b" /Filter /ASCII85Decode >>\nstream\n"+encoded+b"\nendstream"],1):
 offsets.append(len(pdf));pdf+=str(n).encode()+b" 0 obj\n"+body+b"\nendobj\n"
xref=len(pdf);pdf+=b"xref\n0 5\n0000000000 65535 f \n"
for offset in offsets:pdf+=f"{offset:010d} 00000 n \n".encode()
pdf+=b"trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n"+str(xref).encode()+b"\n%%EOF\n"
r=Path(__file__).parent
(r/'ascii85-square.pdf').write_bytes(pdf)
(r/'ascii85-square-provenance.json').write_text(json.dumps({'pdfBytes':len(pdf),'pdfSha256':hashlib.sha256(pdf).hexdigest().upper(),'objectOffsets':offsets,'startxref':xref,'encodedText':encoded.decode(),'encodedBytes':len(encoded),'decodedBytes':36,'decodedHex':raw.hex().upper(),'decodedSha256':hashlib.sha256(raw).hexdigest().upper(),'firstGroupWorked':'0ea_):15*85^4+68*85^3+64*85^2+62*85+8=825237553=0x31302031'},indent=2)+'\n',encoding='utf-8')
