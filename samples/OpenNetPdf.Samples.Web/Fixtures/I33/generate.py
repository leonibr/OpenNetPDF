"""Author small original codec fixtures offline; this does not execute the library.

TIFF layout/codes follow TIFF6 sections2,9,10,11,13,14,15. Fax codewords follow
T4/T6 and TIFF6 tables1/2. No corpus, renderer, oracle comparison or hash checks.
"""
from pathlib import Path
import struct

ROOT = Path(__file__).resolve().parent


def write(name, data):
    candidate = ROOT / (name + '.tmp')
    candidate.write_bytes(data)
    candidate.replace(ROOT / name)


def bits(text):
    text += '0' * (-len(text) % 8)
    return bytes(int(text[i:i + 8], 2) for i in range(0, len(text), 8))


WHITE8, WHITE0, BLACK8 = '10011', '00110101', '000101'
EOL, HORIZONTAL, VERTICAL0 = '000000000001', '001', '1'
ONE_D = WHITE8 + WHITE0 + BLACK8
MIXED = EOL + '1' + WHITE8 + EOL + '0' + HORIZONTAL + WHITE0 + BLACK8
TWO_D = VERTICAL0 + HORIZONTAL + WHITE0 + BLACK8
write('fax-1d.bin', bits(ONE_D))
write('fax-mixed.bin', bits(MIXED))
write('fax-2d.bin', bits(TWO_D))


def tiff(name, width, height, depth, photo, blocks, *, channels=1, endian='<',
         compression=1, planar=1, orientation=1, predictor=1, fill=1,
         palette=None, alpha=False, tile=False, rows=None, extra=None):
    # Values are (type, list); all offsets are fixed after the single IFD layout.
    values = {
        256: (4, [width]), 257: (4, [height]), 258: (3, [depth] * channels),
        259: (3, [compression]), 262: (3, [photo]), 266: (3, [fill]),
        274: (3, [orientation]), 277: (3, [channels]), 284: (3, [planar]),
        339: (3, [1] * channels),
    }
    offset_tag, count_tag = (324, 325) if tile else (273, 279)
    if tile:
        values[322], values[323] = (4, [16]), (4, [16])
    else:
        values[278] = (4, [rows or height])
    values[offset_tag], values[count_tag] = (4, [0] * len(blocks)), (4, [len(b) for b in blocks])
    if predictor != 1:
        values[317] = (3, [predictor])
    if palette is not None:
        values[320] = (3, palette)
    if alpha:
        values[338] = (3, [2])
    if extra:
        values.update(extra)
    start = 8 + 2 + 12 * len(values) + 4
    payload = bytearray()
    locations = {}
    for tag, (kind, items) in sorted(values.items()):
        length = len(items) * (2 if kind == 3 else 4)
        if length > 4:
            if (start + len(payload)) % 2:
                payload.append(0)
            locations[tag] = start + len(payload)
            payload.extend(bytes(length))
    if (start + len(payload)) % 2:
        payload.append(0)
    block_offsets = []
    for block in blocks:
        block_offsets.append(start + len(payload))
        payload.extend(block)
    values[offset_tag] = (4, block_offsets)
    header = bytearray(b'II' if endian == '<' else b'MM')
    header.extend(struct.pack(endian + 'HIH', 42, 8, len(values)))
    for tag, (kind, items) in sorted(values.items()):
        packed = struct.pack(endian + ('H' if kind == 3 else 'I') * len(items), *items)
        if len(packed) > 4:
            address = locations[tag]
            payload[address - start:address - start + len(packed)] = packed
            slot = struct.pack(endian + 'I', address)
        else:
            slot = packed + bytes(4 - len(packed))
        header.extend(struct.pack(endian + 'HHI', tag, kind, len(items)) + slot)
    header.extend(bytes(4))
    write(name, header + payload)


tiff('gray2-strips.tif', 4, 2, 2, 1, [b'\x1b', b'\xe4'], rows=1)
planes = []
for component in range(3):
    for y in range(2):
        planes.append(struct.pack('>HHH', *[1000 + component * 10000 + y * 100 + x * 10 for x in range(3)]))
tiff('rgb16-planar-rotated.tif', 3, 2, 16, 2, planes, channels=3, endian='>', planar=2, orientation=6, rows=1)
tile = bytearray()
for y in range(16):
    for x in range(16):
        tile.extend((x * 16, y * 16, 64, (x + y) * 8))
tiff('rgba8-tile.tif', 3, 2, 8, 2, [tile], channels=4, alpha=True, tile=True)
palette = [i * 4369 for i in range(16)] + [65535 - i * 4369 for i in range(16)] + [0] * 16
tiff('palette4-packbits.tif', 4, 2, 4, 3, [bytes([1, 0x01, 0x23, 1, 0x45, 0x67])], compression=32773, palette=palette)


def literal_lzw(data):
    # Small hand-worked streams stay within the initial 9-bit code width.
    return bits(''.join(f'{code:09b}' for code in [256, *data, 257]))


tiff('gray8-lzw-predictor.tif', 4, 2, 8, 1, [literal_lzw([10, 10, 10, 10, 50, 10, 10, 10])], compression=5, predictor=2)
differences = struct.pack('<HHHHHH', 1000, 1000, 1000, 5000, 1000, 1000)
tiff('gray16-lzw-predictor.tif', 3, 2, 16, 1, [literal_lzw(differences)], compression=5, predictor=2)
tiff('fax-mh.tif', 8, 2, 1, 0, [bits(WHITE8) + bits(WHITE0 + BLACK8)], compression=2)
tiff('fax-t4.tif', 8, 2, 1, 0, [bits(MIXED)], compression=3, extra={292: (4, [1])})
tiff('fax-t6.tif', 8, 2, 1, 0, [bits(TWO_D + EOL + EOL)], compression=4)

# Combine these original single-block, all-inline little-endian directories into
# one main IFD chain. Relocate each strip offset and add even IFD alignment.
body = bytearray()
previous_link = None
for name in ['fax-mh.tif', 'fax-t4.tif', 'fax-t6.tif']:
    if len(body) % 2:
        body.append(0)
    base = 8 + len(body)
    if previous_link is not None:
        struct.pack_into('<I', body, previous_link, base)
    piece = bytearray((ROOT / name).read_bytes()[8:])
    count = struct.unpack_from('<H', piece)[0]
    for i in range(count):
        entry = 2 + i * 12
        tag = struct.unpack_from('<H', piece, entry)[0]
        if tag == 273:
            offset = struct.unpack_from('<I', piece, entry + 8)[0]
            struct.pack_into('<I', piece, entry + 8, offset + base - 8)
    body.extend(piece)
    previous_link = base - 8 + 2 + count * 12
write('fax-pages.tif', b'II' + struct.pack('<HI', 42, 8) + body)

tiff('associated-alpha.tif', 1, 1, 8, 2, [bytes([0, 0, 0, 128])], channels=4,
     alpha=True, extra={338: (3, [1])})
write('malformed-offset.tif', bytes.fromhex('49492a00ffffff7f'))

# Pillow is an offline fixture encoder only. It is not a library dependency,
# runtime fallback, sample decoder, correctness oracle or verification command.
from PIL import Image
for mode, name in [('L', 'gray'), ('RGB', 'rgb')]:
    image = Image.new(mode, (16, 16))
    image.putdata([((x * 17 + y * 7) % 256 if mode == 'L' else (x * 17, y * 17, (x + y) * 8))
                   for y in range(16) for x in range(16)])
    candidate = ROOT / ('progressive-' + name + '.jpg.tmp')
    image.save(candidate, format='JPEG', quality=95, progressive=True, subsampling=0)
    candidate.replace(ROOT / ('progressive-' + name + '.jpg'))


def segment(number, kind, payload, page=1):
    # T88 section7.2, short page association and no referred-to segments.
    return struct.pack('>IBBBI', number, kind, 0, page, len(payload)) + payload


page_info = struct.pack('>IIIIBH', 8, 2, 0, 0, 1, 0)
region = struct.pack('>IIIIBB', 8, 2, 0, 0, 0, 1) + bits(TWO_D)
embedded_mmr = segment(1, 48, page_info) + segment(2, 39, region)
write('jbig2-mmr.bin', embedded_mmr)
write('jbig2-truncated.bin', embedded_mmr[:-1])


def jp2(name, image, *, lossy=False, mct=0):
    candidate = ROOT / (name + '.tmp')
    image.save(candidate, format='JPEG2000', no_jp2=False, irreversible=lossy,
               num_resolutions=3, codeblock_size=(4, 4), precinct_size=(8, 8),
               progression='LRCP', mct=mct, **({'quality_mode': 'rates', 'quality_layers': [8]} if lossy else {}))
    candidate.replace(ROOT / name)


gray = Image.new('L', (16, 16))
gray.putdata([x * 16 + y for y in range(16) for x in range(16)])
rgb = Image.new('RGB', (16, 16))
rgb.putdata([(x * 17, y * 17, (x + y) * 8) for y in range(16) for x in range(16)])
gray16 = Image.frombytes('I;16', (16, 16), struct.pack('<' + 'H' * 256, *[y * 4096 + x * 256 for y in range(16) for x in range(16)]))
rgba = Image.new('RGBA', (16, 16))
rgba.putdata([(x * 17, y * 17, 64, (x + y) * 8) for y in range(16) for x in range(16)])
jp2('jp2-gray-lossless.jp2', gray)
jp2('jp2-rgb-lossless.jp2', rgb, mct=1)
jp2('jp2-gray16-lossless.jp2', gray16)
jp2('jp2-rgb-lossy.jp2', rgb, lossy=True, mct=1)
jp2('jp2-rgba-lossless.jp2', rgba)
