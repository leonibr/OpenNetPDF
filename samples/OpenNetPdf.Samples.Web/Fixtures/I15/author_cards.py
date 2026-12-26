"""Author fixed CC0 PNG inputs only. No product execution or output validation.

Ashley Marques dedicates these original sample arrays and this script to CC0 1.0.
https://creativecommons.org/publicdomain/zero/1.0/
Run offline with Python's standard library. Never run on a web request.
"""
from pathlib import Path
import json
import struct
import zlib

ROOT = Path(__file__).resolve().parent
GRAY = [0, 64, 128, 255, 255, 128, 64, 0]
RGB = [255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255,
       17, 33, 65, 240, 120, 60, 10, 20, 30, 0, 0, 0]
ALPHA = [0, 64, 128, 255, 255, 128, 64, 0]
PALETTE = [255, 0, 0, 0, 255, 0, 0, 0, 255, 17, 33, 65]
INDICES = [0, 1, 2, 3, 3, 2, 1, 0]

def chunk(kind, payload):
    return struct.pack('>I', len(payload)) + kind + payload + struct.pack('>I', zlib.crc32(kind + payload))

def paeth(a, b, c):
    p = a + b - c
    distances = [abs(p-a), abs(p-b), abs(p-c)]
    return [a, b, c][distances.index(min(distances))]

def filtered(samples, stride, filters):
    row_length = 4 * stride
    previous = [0] * row_length
    output = bytearray()
    for row_index, method in enumerate(filters):
        row = samples[row_index*row_length:(row_index+1)*row_length]
        output.append(method)
        for index, value in enumerate(row):
            a = row[index-stride] if index >= stride else 0
            b = previous[index]
            c = previous[index-stride] if index >= stride else 0
            predictor = [0, a, b, (a+b)//2, paeth(a,b,c)][method]
            output.append((value-predictor) % 256)
        previous = row
    return bytes(output)

def card(name, kind, samples, stride, filters, color, alpha=None, trns=None, split=False, bad_crc=False):
    encoded = bytearray(b'\x89PNG\r\n\x1a\n')
    encoded += chunk(b'IHDR', struct.pack('>IIBBBBB', 4, 2, 8, kind, 0, 0, 0))
    if kind == 3:
        encoded += chunk(b'PLTE', bytes(PALETTE))
    if trns is not None:
        encoded += chunk(b'tRNS', trns)
    compressed = zlib.compress(filtered(samples, stride, filters), 9)
    segments = [b'', compressed[:3], b'', compressed[3:], b''] if split else [compressed]
    for segment in segments:
        encoded += chunk(b'IDAT', segment)
    encoded += chunk(b'IEND', b'')
    if bad_crc:
        encoded[29] ^= 1  # IHDR CRC only; intended malformed input, not a valid card.
    (ROOT / (name + '.png')).write_bytes(encoded)
    return dict(name=name, width=4, height=2, bitDepth=8, colorType=kind,
                filters=filters, sourceSamples=samples, expectedColor=color,
                expectedAlpha=alpha, trns=None if trns is None else list(trns),
                splitAndEmptyIdat=split, deliberatelyBadIhdrCrc=bad_crc)

def main():
    indexed_color = [v for i in INDICES for v in PALETTE[i*3:i*3+3]]
    ga = [v for pair in zip(GRAY, ALPHA) for v in pair]
    rgba = [v for i in range(8) for v in RGB[i*3:i*3+3]+[ALPHA[i]]]
    recipes = [
        card('gray', 0, GRAY, 1, [0,0], GRAY),
        card('rgb', 2, RGB, 3, [1,1], RGB),
        card('indexed', 3, INDICES, 1, [2,2], indexed_color),
        card('gray-alpha', 4, ga, 2, [3,3], GRAY, ALPHA),
        card('rgba', 6, rgba, 4, [4,4], RGB, ALPHA),
        card('gray-trns', 0, GRAY, 1, [0,0], GRAY, [255,0,255,255,255,255,0,255], b'\x00\x40'),
        card('rgb-trns', 2, RGB, 3, [0,0], RGB, [0,255,255,255,255,255,255,255], b'\x00\xff\x00\x00\x00\x00'),
        card('indexed-trns', 3, INDICES, 1, [0,0], indexed_color, [0,64,128,255,255,128,64,0], bytes([0,64,128])),
        card('indexed-empty-trns', 3, INDICES, 1, [0,0], indexed_color, [255]*8, b''),
        card('mixed-filters', 6, rgba, 4, [1,4], RGB, ALPHA),
        card('split-idat', 6, rgba, 4, [2,3], RGB, ALPHA, split=True),
        card('gray-paeth', 0, GRAY, 1, [4,4], GRAY),
        card('bad-crc', 0, GRAY, 1, [0,0], None, bad_crc=True),
    ]
    (ROOT / 'literal-expectations.json').write_text(json.dumps(recipes, indent=2) + '\n', encoding='utf-8')

if __name__ == '__main__':
    main()
