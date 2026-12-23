"""Local duplicate, required null Root, and unrelated shadowed body controls."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
original = (root / "classic-page-original.pdf").read_bytes()
assert len(original) == 346


def save(name, data, **worked):
    receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(), **worked)
    for suffix, content in ((".pdf", data), (".provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())):
        path = root / (name + suffix)
        temporary = path.with_suffix(path.suffix + ".candidate")
        temporary.write_bytes(content)
        assert temporary.read_bytes() == content
        temporary.replace(path)
    print(json.dumps(receipt))


duplicate = original + b"xref\n3 1\n0000000115 00000 n\r\n3 1\n0000000115 00000 n\r\n"
duplicate += b"trailer\n<< /Size 4 /Root 1 0 R /Prev 203 >>\nstartxref\n346\n%%EOF\n"
save("current-local-duplicate", duplicate, originalBytes=346, originalXref=203,
     latestXref=346, repeatedCurrentKey=3, physicalRowsDeclared=6,
     expected="MalformedInput/PDF-001/Open", qualification="intentional same-physical-section duplicate, not cross-revision repetition")

payload = b"\x03\0\0\0\0\0\0\x01" + (346).to_bytes(4, "big") + b"\0\0"
null_root = original + b"4 0 obj\n<< /Type /XRef /Size 5 /Root 1 0 R /Prev 203 /W [1 4 2] /Index [1 1 4 1] /Length 14 >>\nstream\n"
begin = len(null_root)
null_root += payload + b"\nendstream\nendobj\nstartxref\n346\n%%EOF\n"
save("current-required-null-root", null_root, originalBytes=346, originalXref=203,
     latestXref=346, encodedBegin=begin, indexHex=payload.hex().upper(), C=14, D=14,
     physicalRows=6, effectiveKeys=5, requiredReference="1 0 R",
     expected="MalformedInput/PDF-001/Open", qualification="unknown-null Root descriptor matching generation0 cannot inherit old Root")

unrelated = original + b"5 0 obj\n(" + b"A" * 1024 + b")\nendobj\n"
middle = len(unrelated)
unrelated += b"xref\n5 1\n0000000346 00000 n\r\n" + f"trailer\n<< /Size 6 /Root 1 0 R /Prev 203 >>\nstartxref\n{middle}\n%%EOF\n".encode()
latest = len(unrelated)
unrelated += b"xref\n5 1\n0000000000 00001 f\r\n" + f"trailer\n<< /Size 6 /Root 1 0 R /Prev {middle} >>\nstartxref\n{latest}\n%%EOF\n".encode()
save("current-shadowed-unrelated-body", unrelated, originalBytes=346, originalXref=203,
     middleXref=middle, latestXref=latest, oldUnrelatedOffset=346, oldLiteralRawBytes=1026,
     latestUnrelatedKind="Free", latestGeneration=1, physicalRows=6, effectiveKeys=5,
     expected="box100x100 under MaxTokenBytes64", qualification="valid positive; unrelated shadowed1026-byte token is not eagerly parsed")
