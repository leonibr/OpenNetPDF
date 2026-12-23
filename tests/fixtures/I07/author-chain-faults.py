from pathlib import Path
import hashlib,json,zlib
here=Path(__file__).parent; raw=b"10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n"
member=zlib.compress(raw,level=0); hexed=lambda data:data.hex().upper().encode()+b'>'
cases=[
 ('wrong-filter-entry',b'[/ASCIIHexDecode 123]',b'',hexed(member),'MalformedInput'),
 ('wrong-parameter-shape',b'[/ASCIIHexDecode /FlateDecode]',b' /DecodeParms << >>',hexed(member),'MalformedInput'),
 ('short-parameter-slots',b'[/ASCIIHexDecode /FlateDecode]',b' /DecodeParms [null]',hexed(member),'MalformedInput'),
 ('wrong-parameter-entry',b'[/ASCIIHexDecode /FlateDecode]',b' /DecodeParms [null 123]',hexed(member),'MalformedInput'),
 ('ascii-dictionary',b'[/ASCIIHexDecode /FlateDecode]',b' /DecodeParms [<< >> null]',hexed(member),'UnsupportedFeature'),
 ('unknown-filter',b'[/ASCIIHexDecode /LZWDecode]',b'',hexed(member),'UnsupportedFeature'),
 ('reversed-order',b'[/FlateDecode /ASCIIHexDecode]',b'',hexed(member),'MalformedInput'),
 ('fdict',b'[/ASCIIHexDecode /FlateDecode]',b'',hexed(b'\x78\x20\0\0\0\0'),'UnsupportedFeature'),
 ('trailing',b'[/ASCIIHexDecode /FlateDecode]',b'',hexed(member+b'c'),'UnsupportedFeature'),
 ('second-member',b'[/ASCIIHexDecode /FlateDecode]',b'',hexed(member+zlib.compress(b'',level=0)),'UnsupportedFeature'),
 ('truncated',b'[/ASCIIHexDecode /FlateDecode]',b'',hexed(member[:-1]),'MalformedInput'),
 ('upstream-missing-marker',b'[/ASCIIHexDecode /FlateDecode]',b'',member.hex().upper().encode(),'MalformedInput'),
 ('upstream-trailing',b'[/ASCIIHexDecode /FlateDecode]',b'',hexed(member)+b'junk','UnsupportedFeature'),
 ('corrupt-adler',b'[/ASCIIHexDecode /FlateDecode]',b'',hexed(member[:-1]+bytes([member[-1]^1])),'MalformedInput'),
 ('partial-row',b'[/ASCIIHexDecode /FlateDecode]',b' /DecodeParms [null << /Predictor 2 /Columns 3 >>]',hexed(zlib.compress(raw[:-1],level=0)),'MalformedInput'),
 ('invalid-png-tag',b'[/ASCIIHexDecode /FlateDecode]',b' /DecodeParms [null << /Predictor 15 /Columns 36 >>]',hexed(zlib.compress(b'\x05'+raw,level=0)),'MalformedInput'),
 ('tag-only',b'[/ASCIIHexDecode /FlateDecode]',b' /DecodeParms [null << /Predictor 15 /Columns 36 >>]',hexed(zlib.compress(b'\0',level=0)),'MalformedInput'),
 ('nonpositive-predictor',b'[/ASCIIHexDecode /FlateDecode]',b' /DecodeParms [null << /Predictor 0 >>]',hexed(member),'MalformedInput'),
 ('wrong-bits',b'[/ASCIIHexDecode /FlateDecode]',b' /DecodeParms [null << /Predictor 2 /BitsPerComponent 3 >>]',hexed(member),'MalformedInput')]
for name,filters,parameters,payload,error in cases:
 pdf=bytearray(b'%PDF-1.7\n');offsets=[]
 for number,body in enumerate([
  b'<< /Type /Catalog /Pages 2 0 R >>',b'<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
  b'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>',
  b'<< /Length '+str(len(payload)).encode()+b' /Filter '+filters+parameters+b' >>\nstream\n'+payload+b'\nendstream'],1):
  offsets.append(len(pdf));pdf+=str(number).encode()+b' 0 obj\n'+body+b'\nendobj\n'
 xref=len(pdf);pdf+=b'xref\n0 5\n0000000000 65535 f \n'
 for offset in offsets:pdf+=f'{offset:010d} 00000 n \n'.encode()
 pdf+=b'trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n'+str(xref).encode()+b'\n%%EOF\n'
 (here/('chain-'+name+'.pdf')).write_bytes(pdf)
 (here/('chain-'+name+'-provenance.json')).write_text(json.dumps({'pdfBytes':len(pdf),'pdfSha256':hashlib.sha256(pdf).hexdigest().upper(),
  'objectOffsets':offsets,'startxref':xref,'payloadHex':payload.hex(),'filters':filters.decode(), 'parameters':parameters.decode(),
  'expectedCode':error,'expectationSource':'I07 strict ordered filter/parameter/member/row contract; no tolerant negative oracle'},indent=2)+'\n',encoding='utf-8')
