"""Offline original JBIG2 fixtures. Never runs the PDF library or a decoder.

Grammar: ITU-T T.88 (2000), clauses 6–7, Annexes A/B/C/E.
The painted source bitmaps are literals below (1 = black). No request-time use.
"""
from pathlib import Path
import struct

ROOT = Path(__file__).resolve().parent


def u32(value):
    return struct.pack(">I", value)


def s32(value):
    return struct.pack(">i", value)


def u16(value):
    return struct.pack(">H", value)


def bitmap(*rows):
    return [[int(value) for value in row] for row in rows]


def pixel(rows, x, y):
    return rows[y][x] if 0 <= y < len(rows) and 0 <= x < len(rows[0]) else 0


# T.88 Table E.1: Qe, NMPS, NLPS, SWITCH. These are normative numbers,
# not output from, or a transcription of, the product decoder algorithm.
STATES = [
    (0x5601,1,1,1),(0x3401,2,6,0),(0x1801,3,9,0),(0x0ac1,4,12,0),
    (0x0521,5,29,0),(0x0221,38,33,0),(0x5601,7,6,1),(0x5401,8,14,0),
    (0x4801,9,14,0),(0x3801,10,14,0),(0x3001,11,17,0),(0x2401,12,18,0),
    (0x1c01,13,20,0),(0x1601,29,21,0),(0x5601,15,14,1),(0x5401,16,14,0),
    (0x5101,17,15,0),(0x4801,18,16,0),(0x3801,19,17,0),(0x3401,20,18,0),
    (0x3001,21,19,0),(0x2801,22,19,0),(0x2401,23,20,0),(0x2201,24,21,0),
    (0x1c01,25,22,0),(0x1801,26,23,0),(0x1601,27,24,0),(0x1401,28,25,0),
    (0x1201,29,26,0),(0x1101,30,27,0),(0x0ac1,31,28,0),(0x09c1,32,29,0),
    (0x08a1,33,30,0),(0x0521,34,31,0),(0x0441,35,32,0),(0x02a1,36,33,0),
    (0x0221,37,34,0),(0x0141,38,35,0),(0x0111,39,36,0),(0x0085,40,37,0),
    (0x0049,41,38,0),(0x0025,42,39,0),(0x0015,43,40,0),(0x0009,44,41,0),
    (0x0005,45,42,0),(0x0001,45,43,0),(0x5601,46,46,0),
]


class Encoder:
    """T.88 E.2 encoder: CODEMPS/LPS, RENORME, BYTEOUT, SETBITS/FLUSH."""
    def __init__(self):
        self.a, self.c, self.ct = 0x8000, 0, 12
        self.out = bytearray([0])  # BPST-1 sentinel, excluded from returned data.

    def byteout(self):
        if self.out[-1] != 255:
            if self.c >= 0x8000000:
                self.out[-1] += 1
                self.c &= 0x7ffffff
            if self.out[-1] != 255:
                self.out.append(self.c >> 19)
                self.c &= 0x7ffff
                self.ct = 8
                return
        self.out.append(self.c >> 20)
        self.c &= 0xfffff
        self.ct = 7

    def decision(self, contexts, key, value):
        index, mps = contexts.get(key, (0, 0))
        qe, nmps, nlps, switch = STATES[index]
        self.a -= qe
        if value == mps:
            if self.a & 0x8000:
                self.c += qe
                return
            if self.a < qe:
                self.a = qe
            else:
                self.c += qe
            contexts[key] = (nmps, mps)
        else:
            if self.a < qe:
                self.c += qe
            else:
                self.a = qe
            contexts[key] = (nlps, mps ^ switch)
        while not self.a & 0x8000:
            self.a <<= 1
            self.c <<= 1
            self.ct -= 1
            if self.ct == 0:
                self.byteout()

    def finish(self):
        upper = self.c + self.a
        self.c |= 0xffff
        if self.c >= upper:
            self.c -= 0x8000
        self.c <<= self.ct
        self.byteout()
        self.c <<= self.ct
        self.byteout()
        if self.out[-1] != 255:
            self.out.append(255)
        self.out.append(0xac)
        return bytes(self.out[1:])

    def integer(self, contexts, name, value):
        # Annex A/Table A.1: each procedure has its own 512 context states.
        if value is None:
            bits = "1000"
        else:
            magnitude = abs(value)
            for category, (base, length) in enumerate(zip((0,4,20,84,340,4436), (2,4,6,8,12,32))):
                if magnitude < base + (1 << length):
                    prefix = "1" * category + ("0" if category < 5 else "")
                    bits = str(int(value < 0)) + prefix + format(magnitude - base, f"0{length}b")
                    break
            else:
                raise ValueError("This fixture uses bounded integers.")
        previous = 1
        for char in bits:
            value_bit = int(char)
            self.decision(contexts, (name, previous), value_bit)
            previous = (previous << 1) | value_bit if previous < 256 else (((previous << 1) | value_bit) & 511) | 256

    def identifier(self, contexts, value, length):
        previous = 1
        for shift in range(length - 1, -1, -1):
            bit = (value >> shift) & 1
            self.decision(contexts, previous, bit)
            previous = (previous << 1) | bit


ADAPTIVE = {0: [(3,-1),(-3,-1),(2,-2),(-2,-2)], 1: [(3,-1)], 2: [(2,-1)], 3: [(2,-1)]}


def generic_positions(template, adaptive):
    # Figures 3–6; any fixed consistent permutation is allowed by 6.2.5.7.
    if template == 0:
        return [adaptive[3]] + [(x,-2) for x in range(-1,2)] + [adaptive[2],adaptive[1]] + [(x,-1) for x in range(-2,3)] + [adaptive[0]] + [(x,0) for x in range(-4,0)]
    if template == 1:
        return [(x,-2) for x in range(-1,3)] + [(x,-1) for x in range(-2,3)] + [adaptive[0]] + [(x,0) for x in range(-3,0)]
    if template == 2:
        return [(x,-2) for x in range(-1,2)] + [(x,-1) for x in range(-2,2)] + [adaptive[0]] + [(x,0) for x in range(-2,0)]
    return [(x,-1) for x in range(-3,2)] + [adaptive[0]] + [(x,0) for x in range(-4,0)]


def generic(encoder, rows, template, contexts=None, adaptive=None, skip=None):
    contexts = {} if contexts is None else contexts
    positions = generic_positions(template, ADAPTIVE[template] if adaptive is None else adaptive)
    for y, row in enumerate(rows):
        for x, value in enumerate(row):
            if skip is not None and skip[y][x]:
                continue
            context = tuple(pixel(rows, x + dx, y + dy) for dx, dy in positions)
            encoder.decision(contexts, context, value)
    return contexts


def refinement(encoder, rows, reference, template):
    # Figures 12/13: GRREG four causal samples, then GRREFERENCE neighbourhood.
    contexts = {}
    for y, row in enumerate(rows):
        for x, value in enumerate(row):
            target = [(-1,-1),(0,-1),(1,-1),(-1,0)]
            source = [(-1,-1),(0,-1),(1,-1),(-1,0),(0,0),(1,0),(-1,1),(0,1),(1,1)] if template == 0 else [(0,-1),(-1,0),(0,0),(1,0),(0,1),(1,1)]
            context = tuple(pixel(rows, x+dx, y+dy) for dx,dy in target) + tuple(pixel(reference, x+dx, y+dy) for dx,dy in source)
            encoder.decision(contexts, context, value)


def segment(number, kind, data, references=(), page=1, retain=False):
    # 7.2: small identifiers, short referred count and explicit retention bits.
    retention = int(retain) | sum(1 << (i+1) for i in range(len(references)))
    return u32(number) + bytes([kind, (len(references) << 5) | retention, *references, page]) + u32(len(data)) + data


def page(number, width, height, flags=1):
    return segment(number, 48, u32(width)+u32(height)+u32(0)+u32(0)+bytes([flags])+u16(0))


def region(width, height, operation=0):
    return u32(width)+u32(height)+u32(0)+u32(0)+bytes([operation])


def adaptive_bytes(points):
    return bytes(value & 255 for point in points for value in point)


CROSS = bitmap("010", "111", "010")
DIAGONALS = bitmap("101", "010", "101")
GENERIC = bitmap("10011001", "01100110", "11110000", "00001111")


def generic_fixture(template):
    encoder = Encoder()
    generic(encoder, GENERIC, template)
    payload = region(8,4) + bytes([template << 1]) + adaptive_bytes(ADAPTIVE[template]) + encoder.finish()
    return page(1,8,4) + segment(2,39,payload)


def refinement_fixture(template):
    encoder = Encoder()
    generic(encoder,CROSS,3)
    intermediate = region(3,3,4) + bytes([6]) + adaptive_bytes(ADAPTIVE[3]) + encoder.finish()
    encoder = Encoder()
    refinement(encoder,DIAGONALS,CROSS,template)
    adaptive = adaptive_bytes([(-1,-1),(-1,-1)]) if template == 0 else b""
    refined = region(3,3,4) + bytes([template]) + adaptive + encoder.finish()
    return page(1,3,3,99) + segment(2,36,intermediate,retain=True) + segment(3,43,refined,(2,))


def arithmetic_dictionary():
    encoder, integers, contexts = Encoder(), {}, {}
    encoder.integer(integers,"IADH",3)
    for index, glyph in enumerate((CROSS,DIAGONALS)):
        encoder.integer(integers,"IADW",3 if index == 0 else 0)
        generic(encoder,glyph,3,contexts)
    encoder.integer(integers,"IADW",None)
    encoder.integer(integers,"IAEX",0)
    encoder.integer(integers,"IAEX",2)
    header = u16(3 << 10) + adaptive_bytes(ADAPTIVE[3]) + u32(2) + u32(2)
    return segment(1,0,header+encoder.finish(),page=0,retain=True)


def retained_dictionary():
    contexts = {}
    output = b""
    for number, glyph in enumerate((CROSS,DIAGONALS),1):
        encoder, integers = Encoder(), {}
        encoder.integer(integers,"IADH",3)
        encoder.integer(integers,"IADW",3)
        generic(encoder,glyph,3,contexts)
        encoder.integer(integers,"IADW",None)
        encoder.integer(integers,"IAEX",0)
        encoder.integer(integers,"IAEX",number)
        flags = (3 << 10) | 512 | (256 if number == 2 else 0)
        header = u16(flags) + adaptive_bytes(ADAPTIVE[3]) + u32(number) + u32(1)
        output += segment(number,0,header+encoder.finish(),(1,) if number == 2 else (),page=0,retain=True)
    return output


def arithmetic_text(dictionary=1):
    encoder, integers, identifiers = Encoder(), {}, {}
    encoder.integer(integers,"IADT",0)
    encoder.integer(integers,"IADT",0)
    encoder.integer(integers,"IAFS",0)
    for index, symbol in enumerate((0,1,0)):
        if index:
            encoder.integer(integers,"IADS",2)
        encoder.identifier(identifiers,symbol,1)
    encoder.integer(integers,"IADS",None)
    return page(dictionary+1,11,3) + segment(dictionary+2,7,region(11,3)+u16(16)+u32(3)+encoder.finish(),(dictionary,))


class Bits:
    def __init__(self):
        self.value = ""

    def put(self, text):
        self.value += text

    def align(self):
        self.value += "0" * (-len(self.value) % 8)

    def raw(self, data):
        self.align()
        self.value += "".join(format(value,"08b") for value in data)

    def finish(self):
        self.align()
        return bytes(int(self.value[i:i+8],2) for i in range(0,len(self.value),8))


def huffman_dictionary():
    # B.4 height=3; B.2 widths=3,0,OOB; B.1 BMSIZE=0 (raw collective).
    bits = Bits()
    bits.put("110" + "1110000" + "0" + "111111" + "00000")
    bits.raw(bytes([0x54,0xe8,0x54]))  # rows 010101 / 111010 / 010101, zero padding.
    bits.put("00000" + "00010")  # B.1 export runs 0,2.
    return segment(1,0,u16(1)+u32(2)+u32(2)+bits.finish(),page=0,retain=True)


def huffman_text():
    bits = Bits()
    # 7.4.3.1.7: code-length run table has only RUNCODE=1 at prefix length1.
    bits.put("".join("0001" if i == 1 else "0000" for i in range(35)))
    bits.put("00")  # Two symbols, each length1, hence canonical symbol codes 0/1.
    bits.align()
    bits.put("0" + "0")  # B.11 initial DT=1 and next DT=1 => strip at y=0.
    bits.put("00" + "0000000")  # B.6 first S=0.
    bits.put("0")  # First symbol id0.
    bits.put("11010" + "1")  # B.8 IDS=2, symbol id1.
    bits.put("11010" + "0")  # B.8 IDS=2, symbol id0.
    bits.put("01")  # B.8 OOB.
    return page(2,11,3) + segment(3,7,region(11,3)+u16(17)+u16(0)+u32(3)+bits.finish(),(1,))


def halftone_fixture(skip_enabled):
    collective = bitmap("00101011", "00000111")
    encoder = Encoder()
    generic(encoder,collective,3,adaptive=[(-2,0)])
    pattern = segment(2,16,bytes([6,2,2])+u32(3)+encoder.finish(),retain=True)
    indices = [[0,1,2,3],[3,2,1,0]]
    if skip_enabled:
        indices = [[0]+row+[0] for row in indices]
    skip = [[int(skip_enabled and x in (0,5)) for x in range(len(indices[0]))] for _ in indices]
    encoder, contexts = Encoder(), {}
    # Annex C Gray coding: plane b is binary-index[b] XOR binary-index[b+1].
    for bit in (1,0):
        plane = [[((value >> bit) ^ (value >> (bit+1))) & 1 for value in row] for row in indices]
        generic(encoder,plane,3,contexts,skip=skip)
    flags = 6 | (8 if skip_enabled else 0)
    grid = u32(len(indices[0]))+u32(2)+s32(-512 if skip_enabled else 0)+s32(0)+u16(512)+u16(0)
    return page(1,8,4) + pattern + segment(3,23,region(8,4)+bytes([flags])+grid+encoder.finish(),(2,))


def write(name, data):
    # Fully materialise before atomic replacement; failure preserves old asset.
    candidate = ROOT / (name + ".candidate")
    candidate.write_bytes(data)
    candidate.replace(ROOT / name)


if __name__ == "__main__":
    for selected in range(4):
        write(f"generic-template-{selected}.bin",generic_fixture(selected))
    for selected in range(2):
        write(f"refinement-template-{selected}.bin",refinement_fixture(selected))
    write("text-arithmetic-globals.bin",arithmetic_dictionary())
    write("text-arithmetic.bin",arithmetic_text())
    write("text-retained-globals.bin",retained_dictionary())
    write("text-retained.bin",arithmetic_text(2))
    write("text-huffman-globals.bin",huffman_dictionary())
    write("text-huffman.bin",huffman_text())
    write("halftone-grid.bin",halftone_fixture(False))
    write("halftone-skip.bin",halftone_fixture(True))
