"""Literal stored-zlib latest index; shared original/update bytes independent of Core."""
import hashlib
import json
import zlib
from pathlib import Path

root = Path(__file__).resolve().parent
unfiltered = (root / "stream-info-revision.pdf").read_bytes()
prefix = unfiltered[:576]
assert prefix.endswith(b"endobj\n")
payload = bytes.fromhex("01000001E1000001000002400000")
encoded = b"\x78\x01\x01" + len(payload).to_bytes(2, "little") + (65535-len(payload)).to_bytes(2, "little") + payload + zlib.adler32(payload).to_bytes(4, "big")
inverse = zlib.decompressobj()
assert inverse.decompress(encoded) + inverse.flush() == payload
assert inverse.eof and not inverse.unused_data and not inverse.unconsumed_tail
dictionary = b"5 0 obj\n<< /Type /XRef /Size 6 /Root 1 0 R /Info 4 0 R /W [1 4 2] /Index [4 2] /Prev 306 /Filter /FlateDecode /Length 25 >>\nstream\n"
data = prefix + dictionary + encoded + b"\nendstream\nendobj\nstartxref\n576\n%%EOF\n"


def atomic(path, content):
    candidate = path.with_suffix(path.suffix + ".candidate")
    candidate.write_bytes(content)
    assert candidate.read_bytes() == content
    candidate.replace(path)


atomic(root / "stream-flate-info-revision.pdf", data)
receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
               prefixBytes=576, originalXref=306, xref=576, encodedBegin=576+len(dictionary),
               encodedBytes=len(encoded), decodedBytes=len(payload),
               decodedSha256=hashlib.sha256(payload).hexdigest().upper(),
               encodedSha256=hashlib.sha256(encoded).hexdigest().upper(),
               physicalRows=7, effectiveKeys=6, storedAdler32=f"{zlib.adler32(payload):08X}",
               qualification="one final stored member; independent full inverse has trueEOF and no tails")
atomic(root / "stream-flate-info-revision.provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())
print(json.dumps(receipt))
