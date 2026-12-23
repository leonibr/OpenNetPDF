"""Author complementary coverage fixtures from the pinned local Amiri source.

This is asset authoring, not product admission, glyph-output or conformance checking.
"""
from pathlib import Path
import struct
import shutil

root = Path(__file__).resolve().parent
source = root.parents[1] / 'I28' / 'Amiri-Regular.ttf'
data = source.read_bytes()
u16 = lambda b, o: struct.unpack_from('>H', b, o)[0]
u32 = lambda b, o: struct.unpack_from('>I', b, o)[0]
tables = {}
for i in range(u16(data, 4)):
    offset = 12 + 16 * i
    tag = data[offset:offset + 4]
    start, length = struct.unpack_from('>II', data, offset + 8)
    tables[tag] = data[start:start + length]

def checksum(value):
    padded = value + b'\0' * (-len(value) % 4)
    return sum(struct.unpack('>' + 'I' * (len(padded) // 4), padded)) & 0xffffffff

def cmap4(table, omitted):
    count = u16(table, 6) // 2
    end_at, start_at, delta_at, range_at = 14, 16 + 2 * count, 16 + 4 * count, 16 + 6 * count
    mapped = {}
    for i in range(count):
        start, end = u16(table, start_at + 2*i), u16(table, end_at + 2*i)
        delta, distance = u16(table, delta_at + 2*i), u16(table, range_at + 2*i)
        for scalar in range(start, min(end, 65534) + 1):
            glyph = u16(table, range_at + 2*i + distance + 2*(scalar-start)) if distance else scalar
            glyph = (glyph + delta) & 65535 if glyph or not distance else 0
            if glyph and scalar != omitted:
                mapped[scalar] = glyph
    runs = []
    for scalar, glyph in sorted(mapped.items()):
        if not runs or scalar != runs[-1][0] + len(runs[-1][1]): runs.append((scalar, []))
        runs[-1][1].append(glyph)
    segments = len(runs) + 1
    power = 1 << (segments.bit_length() - 1)
    glyphs, ends, starts, deltas, distances = [], [], [], [], []
    for i, (start, values) in enumerate(runs):
        starts.append(start); ends.append(start + len(values) - 1); deltas.append(0)
        distances.append(2 * (segments - i + len(glyphs)))
        glyphs.extend(values)
    starts.append(65535); ends.append(65535); deltas.append(1); distances.append(0)
    length = 16 + 8*segments + 2*len(glyphs)
    return struct.pack('>7H', 4, length, u16(table, 4), 2*segments, 2*power,
                       power.bit_length()-1, 2*segments-2*power) + \
        struct.pack('>'+'H'*segments, *ends) + b'\0\0' + \
        struct.pack('>'+'H'*(3*segments+len(glyphs)), *(starts+deltas+distances+glyphs))

def cmap12(table, omitted):
    groups = []
    for i in range(u32(table, 12)):
        start, end, glyph = struct.unpack_from('>III', table, 16+12*i)
        if start <= omitted <= end:
            if start < omitted: groups.append((start, omitted-1, glyph))
            if omitted < end: groups.append((omitted+1, end, glyph+omitted+1-start))
        else: groups.append((start,end,glyph))
    return struct.pack('>HHIII',12,0,16+12*len(groups),u32(table,8),len(groups)) + \
        b''.join(struct.pack('>III',*g) for g in groups)

def cmap(original, omitted):
    count = u16(original, 2); output = bytearray(struct.pack('>HH',0,count)+b'\0'*(8*count))
    rewritten = {}
    for i in range(count):
        platform, encoding, old = struct.unpack_from('>HHI',original,4+8*i)
        if old not in rewritten:
            kind = u16(original, old)
            if kind == 4: replacement = cmap4(original[old:old+u16(original,old+2)],omitted)
            elif kind == 12: replacement = cmap12(original[old:old+u32(original,old+4)],omitted)
            else: raise ValueError('Unselected source cmap format')
            rewritten[old] = len(output); output.extend(replacement)
        struct.pack_into('>HHI',output,4+8*i,platform,encoding,rewritten[old])
    return bytes(output)

def names(original, family):
    count, strings_at = u16(original,2),u16(original,4)
    records, strings = bytearray(), bytearray()
    identities = {1:family,2:'Regular',3:'1.003;AM;'+family+'-Regular',4:family+' Regular',
                  6:family+'-Regular',16:family,17:'Regular',18:family+' Regular',21:family,22:'Regular',25:family}
    for i in range(count):
        platform, encoding, language, name, length, offset = struct.unpack_from('>6H',original,6+12*i)
        value = original[strings_at+offset:strings_at+offset+length]
        if name in identities:
            value = identities[name].encode('utf-16-be' if platform in (0,3) else 'mac_roman')
        records.extend(struct.pack('>6H',platform,encoding,language,name,len(value),len(strings)))
        strings.extend(value)
    return struct.pack('>3H',0,count,6+12*count)+records+strings

for family, omitted in [('AMArabicBase',0x064e),('AMArabicMark',0x0628)]:
    changed = dict(tables)
    changed[b'cmap'] = cmap(tables[b'cmap'],omitted)
    changed[b'name'] = names(tables[b'name'],family)
    head = bytearray(changed[b'head']); head[8:12]=b'\0'*4; changed[b'head']=bytes(head)
    tags = sorted(changed); count=len(tags); power=1<<(count.bit_length()-1)
    output=bytearray(struct.pack('>I4H',0x10000,count,16*power,power.bit_length()-1,16*count-16*power))
    output.extend(b'\0'*(16*count)); head_at=None
    for i,tag in enumerate(tags):
        value=changed[tag]; start=len(output)
        struct.pack_into('>4sIII',output,12+16*i,tag,checksum(value),start,len(value))
        if tag==b'head': head_at=start
        output.extend(value); output.extend(b'\0'*(-len(output)%4))
    struct.pack_into('>I',output,head_at+8,(0xB1B0AFBA-checksum(output))&0xffffffff)
    path=root/(family+'-Regular.ttf'); candidate=path.with_suffix('.candidate')
    candidate.write_bytes(output); candidate.replace(path)
shutil.copyfile(root.parents[1]/'I28'/'Amiri-OFL.txt',root/'Amiri-OFL.txt')
