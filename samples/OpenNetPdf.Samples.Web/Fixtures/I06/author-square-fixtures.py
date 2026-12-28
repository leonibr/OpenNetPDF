"""Independent fixed server fixtures, AM internal test permission; no product encoder."""
import hashlib, json, zlib
from pathlib import Path
root=Path(__file__).resolve().parent
literal=b'10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n'
assert len(literal)==36
def emit(name,payload,predictor):
    member=zlib.compress(payload)
    parameters=f'/DecodeParms << /Predictor {predictor} /Colors 1 /BitsPerComponent 8 /Columns 3 >> '
    objects=[b'<< /Type /Catalog /Pages 2 0 R >>',b'<< /Type /Pages /Kids [3 0 R] /Count 1 >>',b'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>',
        f'<< /Length {len(member)} /Filter /FlateDecode {parameters}>>\nstream\n'.encode()+member+b'\nendstream']
    pdf=bytearray(b'%PDF-1.7\n');offsets=[]
    for number,obj in enumerate(objects,1):
        offsets.append(len(pdf));pdf.extend(f'{number} 0 obj\n'.encode()+obj+b'\nendobj\n')
    xref=len(pdf);pdf.extend(b'xref\n0 5\n0000000000 65535 f \n')
    for offset in offsets: pdf.extend(f'{offset:010} 00000 n \n'.encode())
    pdf.extend(f'trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n'.encode())
    assert len(pdf)<4096 and zlib.decompress(member)==payload
    (root/(name+'.pdf')).write_bytes(pdf)
    (root/(name+'-provenance.json')).write_text(json.dumps(dict(recipe='Independent literal square; high-bit byte TIFF2 or PNG mixed tags rowIndex%5, Colors1/Bits8/Columns3.',predictor=predictor,C=len(member),P=len(payload),R=len(literal),rowCount=12,literalHex=literal.hex(),decodedSha256=hashlib.sha256(literal).hexdigest().upper(),intermediateSha256=hashlib.sha256(payload).hexdigest().upper(),pdfBytes=len(pdf),pdfSha256=hashlib.sha256(pdf).hexdigest().upper(),objectOffsets=offsets,startxref=xref,zlibVersion=zlib.ZLIB_VERSION),indent=2),encoding='utf-8')
    print(name,len(pdf),hashlib.sha256(pdf).hexdigest().upper())
tiff=bytearray()
for offset in range(0,36,3):
    row=literal[offset:offset+3];tiff.extend([row[0],(row[1]-row[0])%256,(row[2]-row[1])%256])
emit('square-tiff2',bytes(tiff),2)
png=bytearray();previous=[0,0,0]
for index,offset in enumerate(range(0,36,3)):
    row=literal[offset:offset+3];tag=index%5;png.append(tag)
    for column,value in enumerate(row):
        a=row[column-1] if column else 0;b=previous[column];c=previous[column-1] if column else 0
        estimate=a+b-c;distances=[abs(estimate-a),abs(estimate-b),abs(estimate-c)]
        paeth=[a,b,c][distances.index(min(distances))]
        png.append((value-[0,a,b,(a+b)//2,paeth][tag])%256)
    previous=list(row)
for declaration in range(10,16): emit('square-png'+str(declaration),bytes(png),declaration)
