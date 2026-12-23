from pathlib import Path
import base64,hashlib,json
root=Path(__file__).parent
raw=b"10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n"
canonical=base64.a85encode(raw,adobe=False)
variants={'ascii85-z-prefix':(b'z'+canonical+b'~>',b'\0'*4+raw),'ascii85-full-zero-prefix':(b'!!!!!'+canonical+b'~>',b'\0'*4+raw)}
for name,suffix in [('one',b' '),('two',b'\t\n'),('three',b'\x00\r ')]:
 variants['ascii85-partial-'+name]=(base64.a85encode(raw+suffix,adobe=False)+b'~>',raw+suffix)
variants.update({
 'ascii85-z-inside':(b'!z~>',b''),
 'ascii85-final-one':(canonical+b'!~>',raw),
 'ascii85-overflow':(b's8W-"~>',b''),
 'ascii85-missing-marker':(canonical,raw),
 'ascii85-lone-tilde':(canonical+b'~',raw),
 'ascii85-invalid-y':(b'y~>',b''),
 'ascii85-trailing-nonwhite':(canonical+b'~>X',raw),
 'ascii85-whitespace':(b'\x00\t\n\f\r '.join(bytes([c]) for c in canonical)+b'~\x00\t\n\f\r >\x00\t\n\f\r ',raw),
 'ascii85-max-tuple':(base64.a85encode(b'%abc',adobe=False)+b's8W-!'+base64.a85encode(b'\n   '+raw,adobe=False)+b'~>',b'%abc'+b'\xff'*4+b'\n   '+raw),
 'ascii85-long-comment':(base64.a85encode(b'%'+b'a'*10000+b'\n'+raw,adobe=False)+b'~>',b'%'+b'a'*10000+b'\n'+raw),
 'ascii85-parameters-null':(canonical+b'~>',raw),
 'ascii85-parameters-number':(canonical+b'~>',raw),
 'ascii85-parameters-dictionary':(canonical+b'~>',raw),
 'ascii85-empty':(b'~>',b'')
})
for name,(encoded,expected) in variants.items():
 pdf=bytearray(b"%PDF-1.7\n"); offsets=[]
 for n,body in enumerate([b"<< /Type /Catalog /Pages 2 0 R >>",b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>",b"<< /Length "+str(len(encoded)).encode()+b" /Filter /ASCII85Decode >>\nstream\n"+encoded+b"\nendstream"],1):
  offsets.append(len(pdf));pdf+=str(n).encode()+b" 0 obj\n"+body+b"\nendobj\n"
 if name.startswith('ascii85-parameters-'):
  value={'null':b'null','number':b'123','dictionary':b'<< >>'}[name.rsplit('-',1)[1]]
  pdf=pdf.replace(b'/Filter /ASCII85Decode',b'/Filter /ASCII85Decode /DecodeParms '+value)
 xref=len(pdf);pdf+=b"xref\n0 5\n0000000000 65535 f \n"
 for offset in offsets:pdf+=f"{offset:010d} 00000 n \n".encode()
 pdf+=b"trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n"+str(xref).encode()+b"\n%%EOF\n"
 (root/(name+'.pdf')).write_bytes(pdf)
 (root/(name+'-provenance.json')).write_text(json.dumps({'pdfBytes':len(pdf),'pdfSha256':hashlib.sha256(pdf).hexdigest().upper(),'objectOffsets':offsets,'startxref':xref,'encodedText':encoded.decode(),'encodedBytes':len(encoded),'expectedDecodedBytes':len(expected),'expectedDecodedHex':expected.hex().upper(),'qualification':('Independent tuple/zero/partial/comment/whitespace literal plus six required square operators, observable via exact output/lifetime and operator caps; empty ~> intentionally contains zero decoded bytes. Negative/type fixtures describe intended payload only, never successful corrupt decode; malformed/strict-shape expectations come from pinned PDF grammar, not tolerant oracle'), 'expectedDecodedSha256':hashlib.sha256(expected).hexdigest().upper()},indent=2)+'\n',encoding='utf-8')
