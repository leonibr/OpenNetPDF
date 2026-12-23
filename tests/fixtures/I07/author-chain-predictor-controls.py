from pathlib import Path
import hashlib,json,base64,zlib
here=Path(__file__).parent; old=here.parent/'I06'
for name in ['tiff-one','tiff-two','tiff-four','tiff-sixteen','tiff-colors-six','png-mixed-10','png-one','png-sixteen','png-colors-six']:
 original=old/(name+'-rectangle.pdf'); proof=old/(name+'-rectangle-provenance.json')
 data=json.loads(proof.read_text(encoding='utf-8'))
 assert hashlib.sha256(original.read_bytes()).hexdigest().upper()==data['sha256']
 member=bytes.fromhex(data['memberHex']); p=bytes.fromhex(data['predictedHex']);r=bytes.fromhex(data['reconstructedHex'])
 assert member in original.read_bytes() and zlib.decompress(member)==p
 payload=base64.a85encode(member,adobe=False)+b'~>'
 pdf=bytearray(b'%PDF-1.7\n');offsets=[]
 for number,body in enumerate([
  b'<< /Type /Catalog /Pages 2 0 R >>',b'<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
  b'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>',
  b'<< /Length '+str(len(payload)).encode()+b' /Filter [/ASCII85Decode /FlateDecode] /DecodeParms [null << '+data['parameters'].encode()+b' >>] >>\nstream\n'+payload+b'\nendstream'],1):
  offsets.append(len(pdf));pdf+=str(number).encode()+b' 0 obj\n'+body+b'\nendobj\n'
 xref=len(pdf);pdf+=b'xref\n0 5\n0000000000 65535 f \n'
 for offset in offsets:pdf+=f'{offset:010d} 00000 n \n'.encode()
 pdf+=b'trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n'+str(xref).encode()+b'\n%%EOF\n'
 output='chain-85-'+name
 (here/(output+'.pdf')).write_bytes(pdf)
 (here/(output+'-provenance.json')).write_text(json.dumps({'pdfBytes':len(pdf),'pdfSha256':hashlib.sha256(pdf).hexdigest().upper(),
  'objectOffsets':offsets,'startxref':xref,'stageBytes':[len(payload),len(member),len(p),len(r)],
  'reconstructedHex':r.hex(),'originalFixture':str(original.name),'originalSha256':data['sha256'],
  'originalProvenanceSha256':hashlib.sha256(proof.read_bytes()).hexdigest().upper(),'parameters':data['parameters'],
  'literal':'independently accepted I06 packed/tagged row bytes wrapped with stdlib85; original decoded literal retained'},indent=2)+'\n',encoding='utf-8')
 print(name,len(member),len(p),len(r),len(member)+len(p)+len(r))
