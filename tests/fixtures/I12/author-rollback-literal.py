"""Additive independent two-page source for public transient-storage rollback controls."""
import hashlib,json,re
from pathlib import Path
here=Path(__file__).resolve().parent
sha=lambda b:hashlib.sha256(b).hexdigest().upper()
source=here/'simple-truetype-basic.pdf';data=source.read_bytes()
assert sha(data)=='5634DED45DD28F00B2B25F8F08A9DBA45143AD3F4C199395DCBF63E07E7B2A75'
start=int(re.search(rb'startxref\n(\d+)\n%%EOF\n$',data).group(1));rows=data[start:].splitlines();count=int(rows[1].split()[1]);offsets=[int(r[:10])for r in rows[3:3+count-1]]
objects=[data[a:b].split(b'obj\n',1)[1].rsplit(b'\nendobj\n',1)[0]for a,b in zip(offsets,offsets[1:]+[start])]
objects[1]=b'<< /Type /Pages /Kids [3 0 R 11 0 R] /Count 2 /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R >> >> >>'
objects.append(b'<< /Type /Page /Parent 2 0 R /Contents 12 0 R >>')
long=b'BT /F1 10 Tf 1 0 0 1 40 700 Tm ('+b'A'*300+b') Tj ET\n'
objects.append(f'<< /Length {len(long)} >>\nstream\n'.encode()+long+b'\nendstream')
out=bytearray(b'%PDF-1.7\n%\xe2\xe3\xcf\xd3\n');positions=[]
for n,obj in enumerate(objects,1):positions.append(len(out));out.extend(f'{n} 0 obj\n'.encode()+obj+b'\nendobj\n')
xref=len(out);out.extend(f'xref\n0 {len(objects)+1}\n0000000000 65535 f \n'.encode())
for at in positions:out.extend(f'{at:010} 00000 n \n'.encode())
out.extend(f'trailer\n<< /Size {len(objects)+1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n'.encode())
target=here/'literal-rollback-two-pages.pdf';assert not target.exists();target.write_bytes(out)
manifest={'scope':'Additive independent literal input for activated I12 public rollback controls','sourceSha256':sha(data),'producerSha256':sha(Path(__file__).read_bytes()),'file':target.name,'bytes':len(out),'sha256':sha(out),'pages':[{'index':0,'expectedText':'H A!','glyphs':4},{'index':1,'expectedText':'A'*300,'glyphs':300,'lastBaseline':[2037.32,700]}],'embeddedFont':'Exact unchanged accepted ABeeZee/OFL font from source wrapper; no font program rewrite','qualification':'Secondpage text extends beyondLetter; extraction is not clipped-visible ink/reading order'}
record=here/'literal-rollback-two-pages.json';assert not record.exists();record.write_text(json.dumps(manifest,indent=2)+'\n',encoding='utf-8')
print(json.dumps({'file':target.name,'bytes':len(out),'sha256':sha(out),'manifestSha256':sha(record.read_bytes())}))
