"""Selected object-stream links use current descriptors, not historical Length contexts."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent
for kind, old_size, old_xref in (("length", 653, 465), ("extends", 724, 536)):
    original = (root.parent / "I09" / ("object-flate-required-indirect-length.pdf" if kind == "length" else "object-flate-required-extends.pdf")).read_bytes()
    assert len(original) == old_size and original.endswith(f"startxref\n{old_xref}\n%%EOF\n".encode())
    for valid in (True, False):
        if kind == "length":
            body = b"200" if valid else b"1"
        else:
            body = b"<< /Type /" + (b"ObjStm" if valid else b"Page") + b" /N 0 /First 0 /Length 0 >>\nstream\n\nendstream"
        data = original + b"8 0 obj\n" + body + b"\nendobj\n"
        origin = len(data)
        data += b"xref\n8 1\n" + f"{old_size:010d} 00000 n\r\n".encode()
        data += f"trailer\n<< /Size 9 /Root 1 0 R /Info 5 0 R /Prev {old_xref} >>\nstartxref\n{origin}\n%%EOF\n".encode()
        name = "current-" + kind + ("-valid" if valid else "-invalid")
        receipt = dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest().upper(),
                       originalBytes=old_size, originalXref=old_xref, latestXref=origin,
                       replacementObject=8, replacementOffset=old_size, generation=0,
                       physicalRows=10, effectiveKeys=9, selectedContainer=6,
                       link="8 0 R", latestValue=body.decode("ascii"),
                       expected="object stream; box100x100" if valid else "MalformedInput/PDF-001/Open",
                       qualification="current effective descriptor replacement; negatives no validity oracle claim, original historical Length fixtures are separate")
        for suffix, content in ((".pdf", data), (".provenance.json", (json.dumps(receipt, indent=2) + "\n").encode())):
            path = root / (name + suffix)
            temporary = path.with_suffix(path.suffix + ".candidate")
            temporary.write_bytes(content)
            assert temporary.read_bytes() == content
            temporary.replace(path)
        print(json.dumps(receipt))
