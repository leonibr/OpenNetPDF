"""Independent latest descriptors shadow older bodies before required resolution."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
original = (root / "classic-page-original.pdf").read_bytes()
assert len(original) == 346 and original.endswith(b"startxref\n203\n%%EOF\n")
data = original
pages = len(data)
# Reference generation agrees with the free descriptor, so the free-kind guard
# is observed rather than an earlier stale-generation mismatch.
data += b"2 0 obj\n<< /Type /Pages /Kids [3 1 R] /Count 1 >>\nendobj\n"
xref = len(data)
data += b"xref\n2 2\n" + f"{pages:010d} 00000 n\r\n".encode() + b"0000000000 00001 f\r\n"
data += f"trailer\n<< /Size 4 /Root 1 0 R /Prev 203 >>\nstartxref\n{xref}\n%%EOF\n".encode()


def atomic(path, content):
    candidate = path.with_suffix(path.suffix + ".candidate")
    candidate.write_bytes(content)
    assert candidate.read_bytes() == content
    candidate.replace(path)


atomic(root / "classic-required-free-page.pdf", data)
receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
               originalBytes=346, originalXref=203, pages=pages, latestXref=xref,
               requiredReference="3 1 R", latestPageKind="Free", latestGeneration=1,
               physicalRows=6, effectiveKeys=4,
               qualification="intentional required-page failure: latestfree agreesgeneration; oldlivePage3 cannot resurrect")
atomic(root / "classic-required-free-page.provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())
print(json.dumps(receipt))

# Unknown binary entry types denote a null descriptor, not a missing descriptor.
# Generation zero matches the retained Pages reference to isolate null shadowing.
origin = len(original)
payload = b"\x03\x00\x00\x00\x00\x00\x00" + b"\x01" + origin.to_bytes(4, "big") + b"\x00\x00"
null_page = original + (
    f"4 0 obj\n<< /Type /XRef /Size 5 /Root 1 0 R /Prev 203 /W [1 4 2] /Index [3 2] /Length 14 >>\nstream\n").encode()
encoded_begin = len(null_page)
null_page += payload + b"\nendstream\nendobj\n" + f"startxref\n{origin}\n%%EOF\n".encode()
atomic(root / "stream-required-null-page.pdf", null_page)
null_receipt = dict(bytes=len(null_page), sha256=hashlib.sha256(null_page).hexdigest().upper(),
                    originalBytes=346, originalXref=203, latestXref=origin,
                    encodedBegin=encoded_begin, C=14, D=14, indexHex=payload.hex().upper(),
                    requiredReference="3 0 R", latestPageKind="Null", latestGeneration=0,
                    physicalRows=6, effectiveKeys=5,
                    qualification="intentional required-page failure: unknown type3 shadows old live Page3; no valid-PDF oracle claim")
atomic(root / "stream-required-null-page.provenance.json", (json.dumps(null_receipt, indent=2) + "\n").encode())
print(json.dumps(null_receipt))

# The old Pages dictionary still references generation zero, while only the new
# generation-one Page is available. Neither old body nor object-ID cache repairs it.
stale = original + b"3 1 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 120 140] /Resources << >> >>\nendobj\n"
stale_xref = len(stale)
stale += b"xref\n3 1\n0000000346 00001 n\r\n"
stale += f"trailer\n<< /Size 4 /Root 1 0 R /Prev 203 >>\nstartxref\n{stale_xref}\n%%EOF\n".encode()
atomic(root / "classic-required-stale-page.pdf", stale)
stale_receipt = dict(bytes=len(stale), sha256=hashlib.sha256(stale).hexdigest().upper(),
                     originalBytes=346, originalXref=203, latestXref=stale_xref,
                     latestPageOffset=346, requiredReference="3 0 R", latestGeneration=1,
                     physicalRows=5, effectiveKeys=4, qualification="intentional stale required reference; no valid-PDF oracle claim")
atomic(root / "classic-required-stale-page.provenance.json", (json.dumps(stale_receipt, indent=2) + "\n").encode())
print(json.dumps(stale_receipt))
