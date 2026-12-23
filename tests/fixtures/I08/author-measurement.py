"""Independent equivalent classic/plain/Flate index profiles; no product writer."""
from pathlib import Path
import hashlib
import json
import platform
import zlib

root = Path(__file__).resolve().parent
square = b"10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n"
assert len(square) == 36
receipts = []
for count in (7, 1000):
    for representation in ("classic", "xref", "flate"):
        name = representation + ("-small" if count == 7 else "-1000")
        pdf = bytearray(b"%PDF-1.7\n")
        offsets = {}
        objects = [(1, b"<< /Type /Catalog /Pages 2 0 R >>"),
                   (2, b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
                   (3, b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>"),
                   (4, b"<< /Length 36 >>\nstream\n" + square + b"endstream"),
                   (5, b"<< /Title (" + b"\xfe\xff" + "xref index".encode("utf-16-be") + b") >>")]
        objects += [(number, b"<< >>") for number in range(7, count)]
        for number, value in objects:
            offsets[number] = len(pdf)
            pdf += str(number).encode("ascii") + b" 0 obj\n" + value + b"\nendobj\n"
        offsets[6] = len(pdf)
        binary = None
        encoded = None
        if representation == "classic":
            pdf += b"6 0 obj\n<< >>\nendobj\n"
            startxref = len(pdf)
            pdf += b"xref\n0 " + str(count).encode("ascii") + b"\n0000000000 65535 f\r\n"
            for number in range(1, count):
                pdf += f"{offsets[number]:010d} 00000 n\r\n".encode("ascii")
            pdf += f"trailer\n<< /Size {count} /Root 1 0 R /Info 5 0 R >>\n".encode("ascii")
        else:
            startxref = offsets[6]
            binary = b"\0\0\0\0\0\xff\xff" + b"".join(b"\1" + offsets[number].to_bytes(4, "big") + b"\0\0" for number in range(1, count))
            assert len(binary) == 7 * count
            encoded = zlib.compress(binary, level=6) if representation == "flate" else binary
            filter_text = " /Filter /FlateDecode" if representation == "flate" else ""
            pdf += f"6 0 obj\n<< /Type /XRef /Size {count} /Root 1 0 R /Info 5 0 R /W [1 4 2] /Length {len(encoded)}{filter_text} >>\nstream\n".encode("ascii")
            pdf += encoded + b"\nendstream\nendobj\n"
            if representation == "flate":
                decoder = zlib.decompressobj()
                assert decoder.decompress(encoded) + decoder.flush() == binary
                assert decoder.eof and not decoder.unused_data and not decoder.unconsumed_tail
        pdf += f"startxref\n{startxref}\n%%EOF\n".encode("ascii")
        assert len(pdf) <= 262144 and all(0 < offset < 2**32 for offset in offsets.values())
        digest = lambda data: hashlib.sha256(data).hexdigest().upper()
        record = {"profile": name, "representation": representation, "indexedEntryCount": count, "Size": count,
                  "W": None if binary is None else [1, 4, 2], "Index": None, "bytes": len(pdf), "sha256": digest(pdf),
                  "startxref": startxref, "objectOffsets": offsets, "contentBytes": 36, "contentSha256": digest(square),
                  "indexEncodedBytes": None if encoded is None else len(encoded), "finalDecodedBytes": None if binary is None else len(binary),
                  "indexPayloadSha256": None if binary is None else digest(binary),
                  "indexEncodedSha256": None if encoded is None else digest(encoded),
                  "classicTableRowBytes": 20 * count if binary is None else None,
                  "orderedFilters": ["FlateDecode"] if representation == "flate" else [],
                  "parameterSlots": [None] if representation == "flate" else [],
                  "stageOutputs": [len(binary)] if representation == "flate" else [],
                  "expectedTitle": "xref index", "mediaBox": [0, 0, 100, 100], "pathBounds": [10, 10, 30, 30],
                  "pythonVersion": platform.python_version(), "zlibRuntime": zlib.ZLIB_RUNTIME_VERSION,
                  "adler32": None if binary is None else f"{zlib.adler32(binary):08X}"}
        for suffix, content in ((".pdf", bytes(pdf)), (".provenance.json", (json.dumps(record, indent=2) + "\n").encode("utf-8"))):
            target = root / ("measurement-" + name + suffix)
            candidate = target.with_suffix(target.suffix + ".tmp")
            candidate.write_bytes(content)
            candidate.replace(target)
        receipts.append(record)
        print(json.dumps({key: record[key] for key in ("profile", "bytes", "sha256", "indexEncodedBytes", "finalDecodedBytes")}))
candidate = root / "measurement-profiles.json.tmp"
candidate.write_bytes((json.dumps(receipts, indent=2) + "\n").encode("utf-8"))
candidate.replace(root / "measurement-profiles.json")
