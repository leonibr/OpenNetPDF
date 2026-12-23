from pathlib import Path
import hashlib,json,zlib
raw=b"10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n"
predicted=bytes((raw[i]-(raw[i-1] if i%3 else 0))&255 for i in range(len(raw)))
member=zlib.compress(predicted,level=0)
encoded=member.hex().upper().encode()+b'>'
reconstructed=bytearray()
for i,v in enumerate(zlib.decompress(bytes.fromhex(encoded[:-1].decode()))): reconstructed.append((v+(reconstructed[i-1] if i%3 else 0))&255)
assert reconstructed==raw
pdf=bytearray(b'%PDF-1.7\n');offsets=[]
for number,body in enumerate([
 b'<< /Type /Catalog /Pages 2 0 R >>',b'<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
 b'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>',
 b'<< /Length '+str(len(encoded)).encode()+b' /Filter [/ASCIIHexDecode /FlateDecode] /DecodeParms [null << /Predictor 2 /Columns 3 >>] >>\nstream\n'+encoded+b'\nendstream'],1):
 offsets.append(len(pdf));pdf+=str(number).encode()+b' 0 obj\n'+body+b'\nendobj\n'
xref=len(pdf);pdf+=b'xref\n0 5\n0000000000 65535 f \n'
for offset in offsets:pdf+=f'{offset:010d} 00000 n \n'.encode()
pdf+=b'trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n'+str(xref).encode()+b'\n%%EOF\n'
here=Path(__file__).parent
(here/'chain-hex-tiff-square.pdf').write_bytes(pdf)
(here/'chain-hex-tiff-square-provenance.json').write_text(json.dumps({'pdfBytes':len(pdf),'pdfSha256':hashlib.sha256(pdf).hexdigest().upper(),
 'objectOffsets':offsets,'startxref':xref,'stageBytes':[len(encoded),len(member),len(predicted),len(raw)],
 'predictor':2,'columns':3,'bits':8,'colors':1,'predictedHex':predicted.hex(),'decodedHex':raw.hex(),
 'literal':'independent row-reset modular TIFF prediction of fixed six-operator36 square; aligned null/dictionary'},indent=2)+'\n',encoding='utf-8')
