"""Literal thousand-member object stream; all member rows and full extents worked independently."""
import hashlib
import json
from pathlib import Path
import struct
import zlib

root=Path(__file__).resolve().parent
original=(root/'object-unfiltered-required.pdf').read_bytes()
begin=original.index(b'stream\n',original.index(b'6 0 obj\n'))+7
small=original[begin:begin+189]
members=[(5,small[15:58]),(3,small[59:147]),(2,small[148:])]+[(number,b'null') for number in range(8,1005)]
assert len(members)==1000
body=bytearray();pairs=[]
for number,value in members:
    pairs.append((number,len(body)));body+=value+b'\n'
header=''.join(f'{number} {offset} ' for number,offset in pairs).encode()
decoded=header+body
assert len(decoded)<65536
member=b'\x78\x01\x01'+struct.pack('<HH',len(decoded),65535-len(decoded))+decoded+struct.pack('>I',zlib.adler32(decoded))
check=zlib.decompressobj();assert check.decompress(member)==decoded and check.eof and not check.unused_data
pdf=bytearray(original[:143])
pdf+=f'6 0 obj\n<< /Type /ObjStm /N 1000 /First {len(header)} /Filter /FlateDecode /Length {len(member)} >>\nstream\n'.encode()+member+b'\nendstream\nendobj\n'
startxref=len(pdf)
rows=[(0,0,65535),(1,9,0),(2,6,2),(2,6,1),(1,58,0),(2,6,0),(1,143,0),(1,startxref,0)]
rows += [(2,6,at) for at in range(3,1000)]
index=b''.join(bytes([kind])+value.to_bytes(4,'big')+gen.to_bytes(2,'big') for kind,value,gen in rows)
pdf+=f'7 0 obj\n<< /Type /XRef /Size 1005 /Root 1 0 R /Info 5 0 R /W [1 4 2] /Length {len(index)} >>\nstream\n'.encode()+index+b'\nendstream\nendobj\nstartxref\n'+str(startxref).encode()+b'\n%%EOF\n'
sha=lambda value:hashlib.sha256(value).hexdigest().upper()
receipt=dict(bytes=len(pdf),sha256=sha(pdf),N=1000,First=len(header),headerPairs=pairs,encodedBytes=len(member),encodedSha256=sha(member),decodedBytes=len(decoded),decodedSha256=sha(decoded),indexRows=rows,indexBytes=len(index),startxref=startxref,fullDecodeLifetime=len(index)+3*len(decoded)+36,expectedTitle='object stream',mediaBox=[0,0,100,100],scope='Independent stored-zlib thousand literal members; three required distinct full redecodes, no private counters')
for name,data in [('object-flate-1000.pdf',bytes(pdf)),('object-flate-1000.provenance.json',(json.dumps(receipt,indent=2)+'\n').encode())]:
    target=root/name;temporary=target.with_suffix(target.suffix+'.tmp');temporary.write_bytes(data);temporary.replace(target)
print(json.dumps({key:receipt[key] for key in ['bytes','sha256','N','First','encodedBytes','decodedBytes','indexBytes','startxref','fullDecodeLifetime']}))
