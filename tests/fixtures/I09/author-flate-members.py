"""Independent stored-zlib encoding of the retained three-member literal fixture."""
import hashlib
import base64
import json
from pathlib import Path
import struct
import sys
import zlib

root = Path(__file__).resolve().parent
original = (root / 'object-unfiltered-required.pdf').read_bytes()
begin = original.index(b'6 0 obj\n')
data_begin = original.index(b'stream\n', begin) + 7
decoded = original[data_begin:data_begin + 189]
assert decoded.startswith(b'5 0 3 44 2 133 ')
pages_first = '--pages-first' in sys.argv
if pages_first:
    decoded = b'2 0 3 42 5 131 ' + decoded[148:] + b'\n' + decoded[59:148] + decoded[15:59]
tail = '--tail' in sys.argv
if tail: decoded += b'\n' * 2048
tiff = '--tiff' in sys.argv
png = '--png' in sys.argv
inflated = decoded
if tiff:
    assert len(decoded) % 3 == 0
    inflated = bytes(value if at % 3 == 0 else (value-decoded[at-1]) % 256 for at,value in enumerate(decoded))
    rebuilt = bytearray()
    for at,value in enumerate(inflated): rebuilt.append(value if at % 3 == 0 else (value+rebuilt[-1]) % 256)
    assert bytes(rebuilt) == decoded
if png:
    assert len(decoded) % 3 == 0
    inflated = b''.join(b'\x00'+decoded[at:at+3] for at in range(0,len(decoded),3))
    assert b''.join(inflated[at+1:at+4] for at in range(0,len(inflated),4)) == decoded
member = b'\x78\x01\x01' + struct.pack('<HH', len(inflated), 65535-len(inflated)) + inflated + struct.pack('>I', zlib.adler32(inflated))
check = zlib.decompressobj()
assert check.decompress(member) == inflated and check.eof and not check.unused_data
hexadecimal = '--hex' in sys.argv
ascii85 = '--a85' in sys.argv
chained = '--chain' in sys.argv
intermediate = member
if chained:
    member = member.hex().upper().encode() + b'>'
    assert bytes.fromhex(member[:-1].decode()) == intermediate
if hexadecimal:
    member = decoded.hex().upper().encode() + b'>'
    assert bytes.fromhex(member[:-1].decode()) == decoded
if ascii85:
    member = base64.a85encode(decoded) + b'~>'
    assert base64.a85decode(member[:-2]) == decoded
if '--truncated' in sys.argv: member = member[:-1]
if '--leftover' in sys.argv: member += b'\x00'
pdf = bytearray(original[:begin])
parameters = ' /DecodeParms << /Predictor 2 /Colors 1 /BitsPerComponent 8 /Columns 3 >>' if tiff else ''
if png: parameters = ' /DecodeParms << /Predictor 15 /Colors 1 /BitsPerComponent 8 /Columns 3 >>'
if '--parameters' in sys.argv: parameters = ' /DecodeParms << >>'
filter_name = 'ASCII85Decode' if ascii85 else 'ASCIIHexDecode' if hexadecimal else 'FlateDecode'
filter_value = '/' + filter_name
if chained:
    filter_value = '[/ASCIIHexDecode /FlateDecode]'
    parameters = ' /DecodeParms [null null]'
indirect_length = '--indirect-length' in sys.argv
extends_case = next((arg.split('=',1)[1] for arg in sys.argv if arg.startswith('--extends-case=')), None)
extending = '--extends' in sys.argv or extends_case is not None
assert not (indirect_length and extending)
extends_value = ' /Extends 8 0 R' if extending else ''
if extends_case == 'missing': extends_value = ' /Extends 9 0 R'
if extends_case == 'generation': extends_value = ' /Extends 8 1 R'
if extends_case == 'scalar': extends_value = ' /Extends /Invalid'
length_value = '8 0 R' if indirect_length else str(len(member))
if '--compressed-length' in sys.argv: length_value = '5 0 R'
if '--self-length' in sys.argv: length_value = '6 0 R'
pdf += f'6 0 obj\n<< /Type /ObjStm /N 3 /First 15 /Filter {filter_value}{parameters}{extends_value} /Length {length_value} >>\nstream\n'.encode() + member + b'\nendstream\nendobj\n'
if indirect_length:
    length_offset = len(pdf)
    pdf += b'8 0 obj\n'+str(len(member)).encode()+b'\nendobj\n'
if extending:
    extends_offset = len(pdf)
    linked_type = 'Page' if extends_case == 'wrong-type' else 'ObjStm'
    linked_next = ' /Extends 6 0 R' if extends_case == 'cycle' else ''
    pdf += f'8 0 obj\n<< /Type /{linked_type} /N 0 /First 0 /Length 0{linked_next} >>\nstream\n\nendstream\nendobj\n'.encode()
startxref = len(pdf)
rows = [(0,0,65535),(1,9,0),(2,6,2),(2,6,1),(1,58,0),(2,6,0),(1,143,0),(1,startxref,0)]
if pages_first:
    rows[2] = (2,6,0); rows[5] = (2,6,2)
if indirect_length: rows.append((1,length_offset,0))
if extending: rows.append((1,extends_offset,0))
if extends_case == 'free': rows[8] = (0,0,65535)
if extends_case == 'null': rows[8] = (3,65535,65535)
if extends_case == 'compressed': rows[8] = (2,6,0)
index = b''.join(bytes([kind])+value.to_bytes(4,'big')+generation.to_bytes(2,'big') for kind,value,generation in rows)
pdf += f'7 0 obj\n<< /Type /XRef /Size {len(rows)} /Root 1 0 R /Info 5 0 R /W [1 4 2] /Length {len(index)} >>\nstream\n'.encode()+index+b'\nendstream\nendobj\nstartxref\n'+str(startxref).encode()+b'\n%%EOF\n'
sha = lambda value: hashlib.sha256(value).hexdigest().upper()
receipt = dict(bytes=len(pdf), sha256=sha(pdf), encodedBytes=len(member), encodedSha256=sha(member), decodedBytes=len(decoded), decodedSha256=sha(decoded), N=3, First=15, headerPairs=[[5,0],[3,44],[2,133]], indexRows=rows, startxref=startxref, fullDecodeLifetime=56+3*len(decoded)+36, expectedTitle='object stream', mediaBox=[0,0,100,100], scope='Independent stored single-member zlib, complete checksum/EOF; no product writer or private counters')
stem = 'object-flate-tail' if tail else 'object-flate-required'
if chained:
    stem = 'object-chain-required'
    receipt['intermediateBytes'] = len(intermediate)
    receipt['intermediateSha256'] = sha(intermediate)
    receipt['filters'] = ['ASCIIHexDecode', 'FlateDecode']
    receipt['parameterSlots'] = [None,None]
    receipt['fullDecodeLifetime'] = 56+3*(len(intermediate)+len(decoded))+36
if hexadecimal:
    stem = 'object-hex-required'
    receipt['scope'] = 'Independent uppercase ASCIIHex inverse and explicit EOD; no product writer or private counters'
if ascii85:
    stem = 'object-a85-required'
    receipt['scope'] = 'Independent standard-library ASCII85 inverse and explicit EOD; no product writer or private counters'
if tiff or png:
    stem += '-png' if png else '-tiff'
    receipt['inflatedBytes'] = len(inflated)
    receipt['inflatedSha256'] = sha(inflated)
    receipt['prediction'] = dict(Predictor=15 if png else 2, Colors=1, BitsPerComponent=8, Columns=3)
    receipt['fullDecodeLifetime'] = 56+3*(len(inflated)+len(decoded))+36
if pages_first:
    stem += '-pages-first'
    receipt['headerPairs'] = [[2,0],[3,42],[5,131]]
if '--truncated' in sys.argv: stem += '-truncated'
if '--leftover' in sys.argv: stem += '-leftover'
if '--parameters' in sys.argv:
    stem += '-parameters'
    receipt['expectedRefusal'] = 'UnsupportedFeature/PDF-002 for recognized ASCII codec parameters'
if indirect_length:
    stem += '-indirect-length'
    receipt['lengthObject'] = dict(number=8, offset=length_offset, value=len(member))
    receipt['fullDecodeLifetime'] = len(index)+3*len(decoded)+36
if extending:
    stem += '-extends'
    receipt['Extends'] = dict(object=8, generation=0, offset=extends_offset, N=0, First=0, Length=0)
    receipt['fullDecodeLifetime'] = len(index)+3*len(decoded)+36
    if extends_case:
        stem += '-'+extends_case
        receipt['expectedRefusal'] = 'MalformedInput/PDF-001 for intentional '+extends_case+' collection link'
if '--compressed-length' in sys.argv or '--self-length' in sys.argv:
    stem += '-compressed-length' if '--compressed-length' in sys.argv else '-self-length'
    receipt['expectedRefusal'] = 'MalformedInput/PDF-001 before compressed Length resolution or active container reentry'
if '--truncated' in sys.argv or '--leftover' in sys.argv:
    receipt['scope'] = 'Intentional encoded-tail refusal derived from independently validated complete stored member; decoded sizes/hashes describe the original literal, not accepted product bytes'
    receipt['expectedRefusal'] = 'MalformedInput/PDF-001' if '--truncated' in sys.argv else 'UnsupportedFeature/PDF-002'
for name,data in [(stem+'.pdf',bytes(pdf)),(stem+'.provenance.json',(json.dumps(receipt,indent=2)+'\n').encode())]:
    target=root/name; temporary=target.with_suffix(target.suffix+'.tmp'); temporary.write_bytes(data); temporary.replace(target)
print(json.dumps(receipt))
