"""Independent finite collection chain; linked bodies are empty, never concatenated."""
import hashlib
import json
from pathlib import Path
import struct
import zlib

root = Path(__file__).resolve().parent
original = (root/'object-unfiltered-required.pdf').read_bytes()
begin = original.index(b'stream\n', original.index(b'6 0 obj\n'))+7
decoded = original[begin:begin+189]
member = b'\x78\x01\x01'+struct.pack('<HH',189,65535-189)+decoded+struct.pack('>I',zlib.adler32(decoded))
pdf = bytearray(original[:143]); offsets = {1:9,4:58,6:143}
pdf += b'6 0 obj\n<< /Type /ObjStm /N 3 /First 15 /Length 200 /Filter /FlateDecode /Extends 8 0 R >>\nstream\n'+member+b'\nendstream\nendobj\n'
links = 80
for number in range(8,8+links):
    offsets[number] = len(pdf)
    next_link = f' /Extends {number+1} 0 R' if number < 7+links else ''
    pdf += f'{number} 0 obj\n<< /Type /ObjStm /N 0 /First 0 /Length 0{next_link} >>\nstream\n\nendstream\nendobj\n'.encode()
offsets[7] = len(pdf)
rows = [(0,0,65535),(1,9,0),(2,6,2),(2,6,1),(1,58,0),(2,6,0),(1,143,0),(1,offsets[7],0)]
rows += [(1,offsets[number],0) for number in range(8,8+links)]
index = b''.join(bytes([kind])+value.to_bytes(4,'big')+gen.to_bytes(2,'big') for kind,value,gen in rows)
pdf += f'7 0 obj\n<< /Type /XRef /Size {len(rows)} /Root 1 0 R /Info 5 0 R /W [1 4 2] /Length {len(index)} >>\nstream\n'.encode()+index+b'\nendstream\nendobj\nstartxref\n'+str(offsets[7]).encode()+b'\n%%EOF\n'
sha = lambda value: hashlib.sha256(value).hexdigest().upper()
receipt = dict(bytes=len(pdf),sha256=sha(pdf),links=links,visitedCollectionNodes=81,objectOffsets=offsets,indexRows=rows,indexBytes=len(index),startxref=offsets[7],encodedBytes=200,decodedBytes=189,decodedSha256=sha(decoded),fullDecodeLifetime=len(index)+3*189+36,expectedTitle='object stream',mediaBox=[0,0,100,100],scope='Independent eighty ordinary empty collection links; header-only validation, no body merge/private counters')
for name,data in [('object-extends-80.pdf',bytes(pdf)),('object-extends-80.provenance.json',(json.dumps(receipt,indent=2)+'\n').encode())]:
    target=root/name; temporary=target.with_suffix(target.suffix+'.tmp'); temporary.write_bytes(data); temporary.replace(target)
print(json.dumps({key:receipt[key] for key in ['bytes','sha256','links','indexBytes','startxref','fullDecodeLifetime']}))
