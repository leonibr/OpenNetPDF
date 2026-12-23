from pathlib import Path
import hashlib, json
# Independent PDF literal square and uppercase hexadecimal spelling; no product output.
raw = b"10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n"
encoded = b"3130203130206D0A3330203130206C0A3330203330206C0A3130203330206C0A680A660A>"
assert bytes.fromhex(encoded[:-1].decode()) == raw and len(raw) == 36 and len(encoded) == 73
pdf = bytearray(b"%PDF-1.7\n")
offsets = []
for number, body in enumerate([
 b"<< /Type /Catalog /Pages 2 0 R >>",
 b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
 b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>",
 b"<< /Length 73 /Filter /ASCIIHexDecode >>\nstream\n" + encoded + b"\nendstream"
], 1):
 offsets.append(len(pdf));pdf += str(number).encode()+b" 0 obj\n"+body+b"\nendobj\n"
xref = len(pdf);pdf += b"xref\n0 5\n0000000000 65535 f \n"
for offset in offsets: pdf += f"{offset:010d} 00000 n \n".encode()
pdf += b"trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n"+str(xref).encode()+b"\n%%EOF\n"
root = Path(__file__).parent
(root/'asciihex-square.pdf').write_bytes(pdf)
(root/'asciihex-square-provenance.json').write_text(json.dumps({'pdfBytes':len(pdf),'pdfSha256':hashlib.sha256(pdf).hexdigest().upper(),'objectOffsets':offsets,'startxref':xref,'encodedBytes':73,'decodedBytes':36,'decodedHex':raw.hex().upper(),'decodedSha256':hashlib.sha256(raw).hexdigest().upper(),'literal':'six required square operators, box100x100; independently authored uppercase hex and EOD >'},indent=2)+'\n',encoding='utf-8')
