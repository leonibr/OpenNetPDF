from pathlib import Path
import hashlib,json
root=Path(__file__).parent
raw=b"10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n"
hexadecimal=b"3130203130206d0a3330203130206c0a3330203330206c0a3130203330206c0a680a660a"
variants={
 'asciihex-whitespace':(b"\x00\t\n\f\r ".join(hexadecimal[i:i+2] for i in range(0,72,2))+b">\x00\t\n\f\r ",raw),
 'asciihex-odd-zero':(hexadecimal+b"0>",raw+b"\x00"),
 'asciihex-long-comment':((b'%'+b'a'*5000+b'\n'+raw).hex().encode()+b'>',b'%'+b'a'*5000+b'\n'+raw),
 'asciihex-invalid-digit':(b"G0>",b""),
 'asciihex-missing-marker':(hexadecimal,raw),
 'asciihex-trailing-nonwhite':(hexadecimal+b">X",raw),
 'asciihex-filter-number':(hexadecimal+b">",raw),
 'asciihex-parameters-number':(hexadecimal+b">",raw),
 'asciihex-parameters-dictionary':(hexadecimal+b">",raw)
}
for name,(encoded,expected) in variants.items():
 pdf=bytearray(b"%PDF-1.7\n"); offsets=[]
 for n,body in enumerate([b"<< /Type /Catalog /Pages 2 0 R >>",b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>",b"<< /Length "+str(len(encoded)).encode()+b" /Filter /ASCIIHexDecode >>\nstream\n"+encoded+b"\nendstream"],1):
  offsets.append(len(pdf));pdf+=str(n).encode()+b" 0 obj\n"+body+b"\nendobj\n"
 if name == 'asciihex-filter-number':pdf=pdf.replace(b'/Filter /ASCIIHexDecode',b'/Filter 123')
 if name == 'asciihex-parameters-number':pdf=pdf.replace(b'/Filter /ASCIIHexDecode',b'/Filter /ASCIIHexDecode /DecodeParms 123')
 if name == 'asciihex-parameters-dictionary':pdf=pdf.replace(b'/Filter /ASCIIHexDecode',b'/Filter /ASCIIHexDecode /DecodeParms << >>')
 xref=len(pdf);pdf+=b"xref\n0 5\n0000000000 65535 f \n"
 for offset in offsets:pdf+=f"{offset:010d} 00000 n \n".encode()
 pdf+=b"trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n"+str(xref).encode()+b"\n%%EOF\n"
 (root/(name+'.pdf')).write_bytes(pdf)
 (root/(name+'-provenance.json')).write_text(json.dumps({'pdfBytes':len(pdf),'pdfSha256':hashlib.sha256(pdf).hexdigest().upper(),'objectOffsets':offsets,'startxref':xref,'encodedBytes':len(encoded),'encodedHex':encoded.hex().upper(),'expectedDecodedBytes':len(expected),'expectedDecodedHex':expected.hex().upper(),'qualification':('Independent PDF whitespace/lowercase literal; odd0 pads low0 and adds one PDF-white NUL, observable via37/36 byte limits' if name in ('asciihex-whitespace','asciihex-odd-zero') else 'Independent long legal comment and six required square operators; physical block4096 lies wholly inside encoded data' if name == 'asciihex-long-comment' else 'Invalid digit or missing EOD is malformed; trailing nonwhite is unsupported; wrong declaration types are malformed and nonnull ASCII dictionary unsupported. Expected literal is intended payload only, not a successful corrupt decode claim')},indent=2)+'\n',encoding='utf-8')
