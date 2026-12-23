"""Offline authoring of original small ICC LUT teaching descriptors.

Uses ICC.1:2001-04 6.5 and ICC.1:2004-10 10.8..10.11 layouts.
No product parser, color conversion or validation is invoked.
"""
from pathlib import Path
import struct
from generate import words, typed, xyz, localized, description

ROOT = Path(__file__).resolve().parent


def corner_values(inputs, outputs, maximum, constant=False):
    # First input dimension varies least rapidly. Values are an original
    # axis-repetition design, not measurements of a device or gamut transform.
    return [0 if constant else ((point >> (inputs - 1 - channel % inputs)) & 1) * maximum
            for point in range(1 << inputs) for channel in range(outputs)]


def lut(inputs, outputs, precision, constant=False):
    matrix = struct.pack(">9i", 65536, 0, 0, 0, 65536, 0, 0, 0, 65536)
    header = bytes((inputs, outputs, 2, 0)) + matrix
    maximum = 255 if precision == 1 else 65535
    corners = corner_values(inputs, outputs, maximum, constant)
    if precision == 1:
        return typed("mft1", header + bytes(range(256)) * inputs
                     + bytes(corners) + bytes(range(256)) * outputs)
    input_table = struct.pack(">2H", 0, 65535) * inputs
    output_table = struct.pack(">2H", 0, 65535) * outputs
    return typed("mft2", header + struct.pack(">2H", 2, 2) + input_table
                 + struct.pack(">" + "H" * len(corners), *corners) + output_table)


def multi_stage(inputs, outputs, reverse):
    payload = bytearray()
    offsets = [0] * 5  # B, matrix, M, CLUT, A, relative to tag start.

    def append(stage, data):
        payload.extend(bytes((-len(payload)) % 4))
        offsets[stage] = 32 + len(payload)
        payload.extend(data)

    identity = typed("curv", words(0))
    append(0, identity * (inputs if reverse else outputs))
    # PCS side has three components, so the matrix and M stages are legal.
    append(1, struct.pack(">12i", 65536, 0, 0, 0, 65536, 0, 0, 0, 65536, 0, 0, 0))
    append(2, identity * (inputs if reverse else outputs))
    corners = corner_values(inputs, outputs, 65535)
    append(3, bytes([2] * inputs + [0] * (16 - inputs)) + bytes((2, 0, 0, 0))
           + struct.pack(">" + "H" * len(corners), *corners))
    append(4, identity * (outputs if reverse else inputs))
    return typed("mBA " if reverse else "mAB ", bytes((inputs, outputs, 0, 0))
                 + words(*offsets) + payload)


def profile(major, components, model):
    label = f"AM original {model} {components}-channel LUT teaching descriptor"
    tags = [("desc", localized(label) if major == 4 else description(label)),
            ("cprt", localized("Original repository sample data") if major == 4
             else typed("text", b"Original repository sample data\0")),
            ("wtpt", xyz(0xF6D6, 0x10000, 0xD32D))]
    if model == "mab":
        forward = multi_stage(components, 3, False)
        reverse = multi_stage(3, components, True)
    else:
        precision = 1 if model == "lut8" else 2
        forward = lut(components, 3, precision)
        reverse = lut(3, components, precision)
    if components == 4:
        # A selected output profile needs all three intents plus the gamut tag.
        for intent in range(3):
            tags += [(f"A2B{intent}", forward), (f"B2A{intent}", reverse)]
        tags += [("gamt", lut(3, 1, 2, constant=True))]
    else:
        tags += [("A2B0", forward), ("B2A0", reverse)]
    header = bytearray(128)
    header[8:12] = bytes((major, 0x20 if major == 4 else 0x40, 0, 0))
    header[12:24] = (b"prtr" if components == 4 else b"scnr") + {
        1: b"GRAY", 3: b"RGB ", 4: b"CMYK"}[components] + b"XYZ "
    header[24:36] = struct.pack(">6H", 2026, 10, 18, 0, 0, 0)
    header[36:40] = b"acsp"
    header[68:80] = words(0xF6D6, 0x10000, 0xD32D)
    directory = bytearray(words(len(tags)))
    payload = bytearray()
    # Exact tag-data sharing is legal; reuse the same immutable intent payloads.
    shared = {}
    start = 132 + len(tags) * 12
    for signature, data in tags:
        offset = shared.get(data)
        if offset is None:
            offset = start + len(payload)
            shared[data] = offset
            payload += data
            payload += bytes((-len(payload)) % 4)
        directory += signature.encode("ascii") + words(offset, len(data))
    result = header + directory + payload
    result[0:4] = words(len(result))
    return result


def main():
    designs = [(2, 1, "lut8", "gray-lut8"), (2, 3, "lut16", "rgb-lut16"),
               (4, 4, "lut16", "cmyk-lut16"), (4, 1, "mab", "gray-mab"),
               (4, 3, "mab", "rgb-mab"), (4, 4, "mab", "cmyk-mab")]
    for major, components, model, name in designs:
        target = ROOT / f"{name}.icc"
        candidate = target.with_suffix(".icc.tmp")
        candidate.write_bytes(profile(major, components, model))
        candidate.replace(target)


if __name__ == "__main__":
    main()
