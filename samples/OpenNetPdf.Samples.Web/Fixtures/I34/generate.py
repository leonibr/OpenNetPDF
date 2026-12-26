"""Author original fixed ICC descriptors from the pinned v2/v4 grammars.

This does not invoke the PDF library or validate generated output. Profiles are
teaching descriptors, not measurements of a real monitor or printing condition.
"""
from pathlib import Path
import struct

ROOT = Path(__file__).resolve().parent


def words(*values):
    return struct.pack(">" + "I" * len(values), *values)


def typed(signature, body):
    return signature.encode("ascii") + bytes(4) + body


def xyz(x, y, z):
    return typed("XYZ ", struct.pack(">iii", x, y, z))


def localized(text):
    encoded = text.encode("utf-16-be")
    return typed("mluc", words(1, 12) + b"enUS" + words(len(encoded), 28) + encoded)


def description(text):
    encoded = text.encode("ascii") + b"\0"
    return typed("desc", words(len(encoded)) + encoded + bytes(8 + 70))


def curve(gamma):
    return typed("curv", words(1) + struct.pack(">H", gamma))


def parametric(kind, *coefficients):
    return typed("para", struct.pack(">HH", kind, 0)
                 + struct.pack(">" + "i" * len(coefficients), *coefficients))


def profile(major, rgb, forward_only=False):
    label = f"AM original v{major} {'RGB' if rgb else 'Gray'} teaching descriptor"
    if forward_only:
        label += " forward-only"
    tags = [("desc", localized(label) if major == 4 else description(label)),
            ("cprt", localized("Original repository sample data") if major == 4
             else typed("text", b"Original repository sample data\0")),
            ("wtpt", xyz(0xF6D6, 0x10000, 0xD32D))]
    if rgb:
        if forward_only:
            # Singular columns still sum exactly to the encoded D50 white.
            tags += [("rXYZ", xyz(0x7B6B, 0x8000, 0x6996)),
                     ("gXYZ", xyz(0x7B6B, 0x8000, 0x6997)), ("bXYZ", xyz(0, 0, 0))]
            tags += [("rTRC", typed("curv", words(3) + struct.pack(">3H", 0, 65535, 32768))),
                     ("gTRC", curve(0)), ("bTRC", typed("curv", words(0)))]
        else:
            tags += [("rXYZ", xyz(0xF6D6, 0, 0)), ("gXYZ", xyz(0, 0x10000, 0)),
                     ("bXYZ", xyz(0, 0, 0xD32D))]
        if major == 4 and not forward_only:
            # Three exact identity curves with different native formula kinds.
            tags += [("rTRC", parametric(1, 65536, 65536, 0)),
                     ("gTRC", parametric(2, 65536, 65536, 0, 0)),
                     ("bTRC", parametric(4, 65536, 65536, 0, 65536, 32768, 0, 0))]
        elif not forward_only:
            tags += [(name, curve(256)) for name in ("rTRC", "gTRC", "bTRC")]
    else:
        tags += [("kTRC", parametric(0, 144179) if major == 4 else curve(563))]
    header = bytearray(128)
    header[8:12] = bytes((major, 0x20 if major == 4 else 0x40, 0, 0))
    header[12:24] = b"mntr" + (b"RGB " if rgb else b"GRAY") + b"XYZ "
    header[24:36] = struct.pack(">6H", 2026, 10, 18, 0, 0, 0)
    header[36:40] = b"acsp"
    header[68:80] = words(0xF6D6, 0x10000, 0xD32D)
    directory = bytearray(words(len(tags)))
    payload = bytearray()
    data_start = 132 + 12 * len(tags)
    for signature, data in tags:
        directory += signature.encode("ascii") + words(data_start + len(payload), len(data))
        payload += data
        payload += bytes((-len(payload)) % 4)
    complete = header + directory + payload
    complete[0:4] = words(len(complete))
    return complete


def source_lab():
    content = b"q /LabSpace cs 150 -120 140 scn 40 60 m 240 60 l 240 200 l 40 200 l h f Q\n"
    objects = [b"<< /Type /Catalog /Pages 2 0 R >>",
               b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
               b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 250] "
               b"/Resources << /ColorSpace << /LabSpace 4 0 R >> >> /Contents 5 0 R >>",
               b"[/Lab << /WhitePoint [0.9642 1 0.8249] /Range [-80 80 -90 90] >>]",
               b"<< /Length " + str(len(content)).encode("ascii") + b" >>\nstream\n" + content + b"endstream"]
    document = bytearray(b"%PDF-1.7\n")
    offsets = [0]
    for number, body in enumerate(objects, 1):
        offsets.append(len(document))
        document += f"{number} 0 obj\n".encode("ascii") + body + b"\nendobj\n"
    start = len(document)
    document += f"xref\n0 {len(offsets)}\n0000000000 65535 f \n".encode("ascii")
    for offset in offsets[1:]:
        document += f"{offset:010d} 00000 n \n".encode("ascii")
    document += f"trailer\n<< /Size {len(offsets)} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n".encode("ascii")
    return document


def main():
    for major in (2, 4):
        for rgb in (False, True):
            destination = ROOT / f"v{major}-{'rgb' if rgb else 'gray'}.icc"
            candidate = destination.with_suffix(".icc.tmp")
            candidate.write_bytes(profile(major, rgb))
            candidate.replace(destination)
        destination = ROOT / f"v{major}-rgb-forward.icc"
        candidate = destination.with_suffix(".icc.tmp")
        candidate.write_bytes(profile(major, True, forward_only=True))
        candidate.replace(destination)
    destination = ROOT / "lab-source-out-of-range.pdf"
    candidate = destination.with_suffix(".pdf.tmp")
    candidate.write_bytes(source_lab())
    candidate.replace(destination)


if __name__ == "__main__":
    main()
