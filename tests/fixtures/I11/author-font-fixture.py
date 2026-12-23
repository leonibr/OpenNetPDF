"""Publish unchanged licensed test font and independent raw-byte literal expectations.

No product code, font engine, installed font or rendering result is used.
"""
from pathlib import Path
import hashlib
import json
import struct
import sys

DEST = Path(__file__).resolve().parent
SOURCE = Path(sys.argv[1]) if len(sys.argv) > 1 else Path('C:/Users/AshleyMarques/AppData/Local/Temp/am-pdf-library-i11-font-candidate')
FONT_HASH = '2901C8DF256648CC2BB2E3AFB381CB8D28E65ED3DBE11DE20695AE4D5FFDEDA9'
OFL_HASH = 'F0376D04EB58FB19E9F1690A99A1EB37380AD0246F7D503F2ABD8E8A74ED12BE'
COMMIT = 'b9bd3f3522d91aca81eb668f56d40c2c62a90125'
b = (SOURCE/'ABeeZee-Regular.ttf').read_bytes()
license_bytes = (SOURCE/'OFL.txt').read_bytes()
assert len(b) == 46016 and hashlib.sha256(b).hexdigest().upper() == FONT_HASH
assert len(license_bytes) == 4516 and hashlib.sha256(license_bytes).hexdigest().upper() == OFL_HASH
u16 = lambda o: struct.unpack_from('>H', b, o)[0]
i16 = lambda o: struct.unpack_from('>h', b, o)[0]
u32 = lambda o: struct.unpack_from('>I', b, o)[0]
assert u32(0) == 0x10000 and u16(4) == 17
tables = {}
for i in range(17):
    o = 12+16*i
    tag = b[o:o+4].decode('ascii')
    checksum, start, length = u32(o+4), u32(o+8), u32(o+12)
    assert tag not in tables and start % 4 == 0 and 284 <= start <= start+length <= len(b)
    data = bytearray(b[start:start+length])
    if tag == 'head': data[8:12] = bytes(4)
    data.extend(bytes((-len(data)) % 4))
    assert sum(struct.unpack('>'+str(len(data)//4)+'I', data)) & 0xffffffff == checksum
    tables[tag] = dict(offset=start, length=length, checksum=f'{checksum:08X}')
extents = sorted((v['offset'], v['offset']+v['length']) for v in tables.values())
assert all(a[1] <= z[0] for a,z in zip(extents, extents[1:]))
assert sum(struct.unpack('>'+str(len(b)//4)+'I', b)) & 0xffffffff == 0xb1b0afba
t = lambda name: tables[name]['offset']
head, maxp, hhea, os2 = t('head'), t('maxp'), t('hhea'), t('OS/2')
assert u16(maxp+4) == 268 and u16(head+18) == 1000 and u16(hhea+34) == 268
assert u16(os2) == 4 and u16(os2+8) == 0
cmap = t('cmap')
records = []
for i in range(u16(cmap+2)):
    o = cmap+4+8*i
    q = cmap+u32(o+4)
    records.append(dict(platform=u16(o), encoding=u16(o+2), format=u16(q), offset=q))
assert [(r['platform'],r['encoding'],r['format']) for r in records] == [(0,3,4),(3,1,4)]
assert records[0]['offset'] == records[1]['offset']
q = records[1]['offset']
segments = u16(q+6)//2
end = q+14; start = end+2*segments+2; delta = start+2*segments; ranges = delta+2*segments
def glyph(code):
    found = [i for i in range(segments) if u16(start+2*i) <= code <= u16(end+2*i)]
    if not found: return 0
    assert len(found) == 1
    i = found[0]; adjustment = i16(delta+2*i); distance = u16(ranges+2*i)
    if not distance: return (code+adjustment) & 65535
    at = ranges+2*i+distance+2*(code-u16(start+2*i))
    assert at+2 <= q+u16(q+2)
    value = u16(at)
    return (value+adjustment) & 65535 if value else 0
rows = []
cid_map = bytearray(254)
for code in range(32,127):
    gid = glyph(code)
    assert 0 < gid < 268
    advance, lsb = u16(t('hmtx')+4*gid), i16(t('hmtx')+4*gid+2)
    rows.append(dict(unicode=code, character=chr(code), cid=code, gid=gid, advance=advance,
                     leftSideBearing=lsb, pdfWidth=advance, encodedCidHex=f'{code:04X}', toUnicodeHex=f'{code:04X}'))
    struct.pack_into('>H', cid_map, 2*code, gid)
assert hashlib.sha256(cid_map).hexdigest().upper() == '25129F2DABBAD8DC5A57E01F8852107B1995BAC3AEC73FDB4C480EAF5E772CAB'
loca = t('loca'); assert i16(head+50) == 0
locations = [2*u16(loca+2*i) for i in range(269)]
assert locations == sorted(locations) and locations[-1] <= tables['glyf']['length']
edges = {}
for gid in range(268):
    if locations[gid] == locations[gid+1]: continue
    at, stop = t('glyf')+locations[gid], t('glyf')+locations[gid+1]
    assert at+10 <= stop
    if i16(at) < 0:
        at += 10; children = []
        while True:
            assert at+4 <= stop
            flags, child = u16(at), u16(at+2)
            assert child < 268
            children.append(child)
            at += 4+(4 if flags & 1 else 2)+(2 if flags & 8 else 4 if flags & 64 else 8 if flags & 128 else 0)
            assert at <= stop
            if not flags & 32: break
        edges[gid] = children
seen = set()
def visit(gid, active):
    assert gid not in active
    if gid in seen: return
    for child in edges.get(gid, []): visit(child, active | {gid})
    seen.add(gid)
for gid in range(268): visit(gid, set())
assert len(edges) == 97 and sum(map(len,edges.values())) == 176

# Independently decode the approved capital H outline; no general renderer is used.
h_gid = glyph(72); assert h_gid == 21
h = t('glyf')+locations[h_gid]
assert i16(h) == 1
points = u16(h+10)+1
assert points == 12
at = h+12; instruction_length = u16(at); at += 2+instruction_length
flags = []
while len(flags) < points:
    flag = b[at]; at += 1; flags.append(flag)
    if flag & 8:
        flags += [flag]*b[at]; at += 1
assert len(flags) == points and all(flag & 1 for flag in flags)
def coordinates(short_bit, same_bit):
    global at
    value = 0; result = []
    for flag in flags:
        if flag & short_bit:
            change = b[at]; at += 1
            if not flag & same_bit: change = -change
        elif flag & same_bit: change = 0
        else: change = i16(at); at += 2
        value += change; result.append(value)
    return result
xs, ys = coordinates(2,16), coordinates(4,32)
h_points = list(map(list, zip(xs,ys)))
assert at <= t('glyf')+locations[h_gid+1]
assert sorted(set(xs)) == [90,185,530,625] and min(ys) == 0 and max(ys) == 700
assert 185-90 == 625-530 == 95
names = []
name = t('name')
for i in range(u16(name+2)):
    at = name+6+12*i
    platform, encoding, language, nid, length, offset = struct.unpack_from('>6H', b, at)
    if nid in [0,1,2,4,5,6,13,14]:
        raw = b[name+u16(name+4)+offset:name+u16(name+4)+offset+length]
        assert len(raw) == length
        names.append(dict(platform=platform,encoding=encoding,language=language,id=nid,text=raw.decode('utf-16-be' if platform in [0,3] else 'mac_roman')))
assert next(n['text'] for n in names if n['id'] == 6) == 'ABeeZee-Regular'
literal = dict(scope='Independent fixture literals, not product parser/renderer acceptance', fontSha256=FONT_HASH,
               unitsPerEm=1000,glyphCount=268,horizontalMetricCount=268,tables=tables,cmap=records,
               ascii=rows,cidMap=dict(bytes=254,hex=cid_map.hex().upper(),sha256=hashlib.sha256(cid_map).hexdigest().upper()),
               pdfMapping=dict(encoding='Identity-H',cidFontSubtype='CIDFontType2',codespace=['0000','FFFF'],
                               widthsStartCid=32,widths=[r['pdfWidth'] for r in rows],toUnicodeBfChar=[[r['encodedCidHex'],r['toUnicodeHex']] for r in rows]),
               names=names,os2Version=4,fsType=0,
               descriptor=dict(postScriptName='ABeeZee-Regular',flags=4,bbox=[i16(head+36+2*i) for i in range(4)],
                               ascent=i16(os2+68),descent=i16(os2+70),capHeight=i16(os2+88),
                               italicAngle=struct.unpack_from('>i',b,t('post')+4)[0]/65536,stemV=95),
               hOutline=dict(gid=21,contours=1,points=h_points,onCurveOnly=True,stemXIntervals=[[90,185],[530,625]],stemWidth=95),
               structural=dict(compositeGlyphs=97,componentEdges=176,acyclic=True,locaEntries=269,
                               asciiCompositeGids=[r['gid'] for r in rows if r['gid'] in edges],
                               qualification='Directory/checksums/loca/component GID/edge cycles and selected H decoded. Not complete validation of every glyph flag/coordinate/instruction/transform and not native rendering.'))
provenance = dict(sourceCommit=COMMIT,
                  fontUrl=f'https://raw.githubusercontent.com/googlefonts/abeezee/{COMMIT}/fonts/ttf/ABeeZee-Regular.ttf',
                  licenseUrl=f'https://raw.githubusercontent.com/googlefonts/abeezee/{COMMIT}/OFL.txt',
                  font=dict(path='ABeeZee-Regular.ttf',bytes=46016,sha256=FONT_HASH,modified=False),
                  license=dict(path='OFL.txt',bytes=4516,sha256=OFL_HASH,spdx='OFL-1.1',reservedFontName='ABeeZee',
                               copyright='2011 The ABeeZee Project Authors'),
                  negativeFixtures='No modified named font files are published; later negative tests mutate licensed bytes in memory.',
                  rightsQualification='OS/2 version4 fsType0 is fixture evidence, distinct from redistribution license and unimplemented product rights policy.',
                  descriptorQualification='Flags4 follows whole-program repertoire, not the emitted ASCII subset. StemV95 is this face’s independent H literal, not a constant for arbitrary fonts.',
                  acceptance='Test-data publication only; no product API, font registration, PDF embedding, native font opening or render/extraction acceptance.')
def atomic(path, data):
    temporary = path.with_suffix(path.suffix+'.tmp')
    temporary.write_bytes(data)
    assert temporary.read_bytes() == data
    temporary.replace(path)
atomic(DEST/'ABeeZee-Regular.ttf', b)
atomic(DEST/'OFL.txt', license_bytes)
for name,value in [('font-literals.json',literal),('font.provenance.json',provenance)]:
    data = (json.dumps(value,indent=2,ensure_ascii=False)+'\n').encode('utf-8')
    assert json.loads(data) == value
    atomic(DEST/name,data)
for name in ['ABeeZee-Regular.ttf','OFL.txt','font-literals.json','font.provenance.json']:
    data = (DEST/name).read_bytes()
    print(name,len(data),hashlib.sha256(data).hexdigest().upper())
print('95 literal mappings,254 map bytes,17 table checksums,97 composites/176 acyclic edges; selected H12 points/stems95. No implementation/render acceptance.')
