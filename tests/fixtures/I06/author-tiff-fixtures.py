"""Self-authored internal fixtures; no distribution license is selected.

Stored DEFLATE blocks (RFC1950/1951), independent ASCII and TIFF difference
arithmetic. This script never imports the library or copies emitted PDF bytes.
"""
from pathlib import Path
import hashlib
import json
import struct
import zlib

ROOT = Path(__file__).parent


def difference_rows(text, depth, colors, columns):
    samples = colors * columns
    row_bytes = (samples * depth + 7) // 8
    assert len(text) % row_bytes == 0
    rows = []
    for start in range(0, len(text), row_bytes):
        bit_text = "".join(f"{byte:08b}" for byte in text[start:start + row_bytes])
        values = [int(bit_text[i * depth:(i + 1) * depth], 2) for i in range(samples)]
        deltas = [(value - (values[i - colors] if i >= colors else 0)) % (2 ** depth)
                  for i, value in enumerate(values)]
        encoded_bits = "".join(f"{value:0{depth}b}" for value in deltas) + bit_text[samples * depth:]
        rows.append(int(encoded_bits, 2).to_bytes(row_bytes, "big"))
    return b"".join(rows)


def write_fixture(name, reconstructed, predicted, parameters, notes):
    assert len(predicted) <= 8192
    member = b"\x78\x01\x01" + struct.pack("<HH", len(predicted), len(predicted) ^ 65535)
    member += predicted + struct.pack(">I", zlib.adler32(predicted))
    assert zlib.decompress(member) == predicted
    if name == "tiff-truncated-codec-rectangle":
        member = member[:-2]
        probe = zlib.decompressobj()
        probe.decompress(member)
        assert not probe.eof
    objects = [b"<< /Type /Catalog /Pages 2 0 R >>",
               b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
               b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>",
               b"<< /Length " + str(len(member)).encode() + b" /Filter /FlateDecode /DecodeParms << " + parameters.encode() + b" >> >>\nstream\n" + member + b"\nendstream"]
    pdf = bytearray(b"%PDF-1.7\n")
    offsets = []
    for i, obj in enumerate(objects, 1):
        offsets.append(len(pdf))
        pdf += str(i).encode() + b" 0 obj\n" + obj + b"\nendobj\n"
    xref = len(pdf)
    pdf += b"xref\n0 5\n0000000000 65535 f \n"
    for offset in offsets:
        pdf += f"{offset:010d} 00000 n \n".encode()
    pdf += b"trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n" + str(xref).encode() + b"\n%%EOF\n"
    path = ROOT / (name + ".pdf")
    path.write_bytes(pdf)
    receipt = dict(file=path.name, bytes=len(pdf), sha256=hashlib.sha256(pdf).hexdigest().upper(),
                   objectOffsets=offsets, startxref=xref, memberHex=member.hex(),
                   predictedHex=predicted.hex(), reconstructedHex=reconstructed.hex(),
                   parameters=parameters, expectedBox=[0, 0, 100, 100], notes=notes,
                   provenance="AM self-authored literal fixture; internal test permission; distribution license undecided",
                   sources=["ISO32000-1 7.4.4.3/Table8", "RFC1950", "RFC1951 3.2.4"])
    (ROOT / (name + "-provenance.json")).write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    import sys
    text = b"10 10 m\n90 10 l\n90 90 l\n10 90 l\nh\nf\n"
    cases = {"eight": (8, 1, 36), "one": (1, 1, 288), "two": (2, 1, 144),
             "four": (4, 1, 72), "sixteen": (16, 1, 18),
             "colors-three": (8, 3, 12), "colors-six": (8, 6, 6),
             "row-reset": (8, 1, 6), "defaults": (8, 1, 36), "null-defaults": (8, 1, 36),
             "padding-one": (1, 1, 15), "padding-two": (2, 1, 7), "padding-four": (4, 1, 3)}
    name = sys.argv[1] if len(sys.argv) > 1 else "eight"
    overrides = {
        "colors-zero": "/Predictor 2 /Colors 0 /Columns 36",
        "columns-negative": "/Predictor 2 /Columns -1",
        "bits-three": "/Predictor 2 /BitsPerComponent 3 /Columns 96",
        "colors-boolean": "/Predictor 2 /Colors true /Columns 36",
        "predictor-zero": "/Predictor 0",
        "predictor-negative": "/Predictor -2",
        "huge-columns": "/Predictor 2 /Columns 9223372036854775807",
        "huge-colors": "/Predictor 2 /Colors 9223372036854775807",
        "unknown-key": "/Predictor 2 /Columns 36 /EarlyChange 1",
        "unimplemented": "/Predictor 3 /Columns 36",
        "plain-with-columns": "/Predictor 1 /Columns 36",
        "wrong-predictor-type": "/Predictor /Two",
        "all-defaults": "/Predictor 2",
        "partial-row": "/Predictor 2 /Columns 36",
        "empty": "/Predictor 2 /Columns 36",
        "long-comment": "/Predictor 2 /Columns 5505"
    }
    depth, colors, columns = cases.get(name, (8, 1, 36))
    if name == "all-defaults": columns = 1
    if name == "empty": text = b""
    if name == "long-comment": text = b"%" + b"a" * 5501 + b"\nn\n"; columns = 5505
    if name.startswith("padding-"):
        text = b"\nS" if depth == 1 else b"\nn"
    differences = difference_rows(text, depth, colors, columns)
    if name == "partial-row": differences = differences[:-1]; text = text[:-1]
    params = f"/Predictor 2 /Colors {colors} /BitsPerComponent {depth} /Columns {columns}"
    if name == "defaults": params = "/Predictor 2 /Columns 36"
    if name == "null-defaults": params = "/Predictor 2 /Columns 36 /Colors null /BitsPerComponent null"
    if name in overrides: params = overrides[name]
    write_fixture("tiff-" + name + "-rectangle", text, differences,
                  params,
                  ("One required operator with nonzero unused low padding. Zeroing padding changes S to R (depth1), or n to l (depth2), or n to backtick (depth4), changing required public parsing."
                   if name.startswith("padding-") else
                   "Six required operators. Wrong sample width/stride, row carry, or missing prediction changes required tokens, not only ignored comments."))
    if name.startswith("padding-"):
        padding = len(text) * 8 - depth * colors * columns
        mask = 255 ^ ((1 << padding) - 1)
        changed = differences[:-1] + bytes([differences[-1] & mask])
        wrong = text[:-1] + bytes([text[-1] & mask])
        write_fixture("tiff-" + name + "-zero", wrong, changed, params,
                      "Sensitivity control: only encoded padding bits zeroed; expected reconstructed required final token differs.")
