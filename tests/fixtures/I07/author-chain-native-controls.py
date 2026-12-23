from pathlib import Path
import hashlib, json, zlib
here = Path(__file__).parent
raw = b"10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n"
def emit(name, filters, payload, extents, parameters=None):
 pdf = bytearray(b"%PDF-1.7\n"); offsets = []
 for number, body in enumerate([
  b"<< /Type /Catalog /Pages 2 0 R >>", b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
  b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>",
  b"<< /Length " + str(len(payload)).encode() + b" /Filter [" + b' '.join(b'/' + f.encode() for f in filters)
   + b"] /DecodeParms [" + (parameters if parameters is not None else b' '.join(b'null' for f in filters)) + b"] >>\nstream\n" + payload + b"\nendstream"
 ], 1):
  offsets.append(len(pdf)); pdf += str(number).encode()+b" 0 obj\n"+body+b"\nendobj\n"
 xref = len(pdf); pdf += b"xref\n0 5\n0000000000 65535 f \n"
 for offset in offsets: pdf += f"{offset:010d} 00000 n \n".encode()
 pdf += b"trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n"+str(xref).encode()+b"\n%%EOF\n"
 (here/(name+'.pdf')).write_bytes(pdf)
 (here/(name+'-provenance.json')).write_text(json.dumps({'pdfBytes':len(pdf), 'pdfSha256':hashlib.sha256(pdf).hexdigest().upper(),
  'objectOffsets':offsets,'startxref':xref,'filters':filters,'stageBytes':extents,
  'decodedHex':raw.hex(),'decodedSha256':hashlib.sha256(raw).hexdigest().upper(),
  'literal':'independent six-operator square; stdlib level0 zlib/hex; exact aligned null parameters'},indent=2)+'\n',encoding='utf-8')
member = zlib.compress(raw, level=0)
outer = zlib.compress(member, level=0)
assert zlib.decompress(zlib.decompress(outer)) == raw
emit('chain-flate-flate-square', ['FlateDecode']*2, outer, [len(outer),len(member),36])
hexraw = raw.hex().upper().encode()+b'>'
payload = zlib.compress(hexraw, level=0)
assert bytes.fromhex(zlib.decompress(payload)[:-1].decode()) == raw
emit('chain-flate-hex-square', ['FlateDecode','ASCIIHexDecode'], payload, [len(payload),len(hexraw),36])
for depth in [5,6]:
 payload=raw; extents=[36]
 for i in range(depth): payload=payload.hex().upper().encode()+b'>';extents.insert(0,len(payload))
 emit('chain-hex-'+str(depth)+'-square', ['ASCIIHexDecode']*depth, payload, extents)
payload=raw; extents=[36]
for i in range(64): payload=zlib.compress(payload,level=0);extents.insert(0,len(payload))
assert sum(extents[1:])==24480
emit('chain-flate-64-square',['FlateDecode']*64,payload,extents)
emit('chain-empty-square',[],raw,[36])
predicted=bytes((value-(raw[i-1] if i%3 else 0))&255 for i,value in enumerate(raw))
inner=zlib.compress(predicted,level=0)
outer_prediction=bytes((value-(inner[i-1] if i else 0))&255 for i,value in enumerate(inner))
outer=zlib.compress(outer_prediction,level=0)
emit('chain-two-predictors-square',['FlateDecode']*2,outer,[len(outer),47,47,36,36],
 b'<< /Predictor 2 /Columns 47 >> << /Predictor 2 /Columns 3 >>')
