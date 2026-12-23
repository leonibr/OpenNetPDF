"""Six append-only literal revision measurement inputs, independent of reader code."""
import hashlib
import json
from pathlib import Path

root = Path(__file__).resolve().parent

def sha(data):
    return hashlib.sha256(data).hexdigest().upper()

def atomic(path, data):
    candidate = path.with_suffix(path.suffix + ".candidate")
    candidate.write_bytes(data)
    assert candidate.read_bytes() == data
    candidate.replace(path)

def title(value):
    return b"<< /Title <FEFF" + value.encode("utf-16-be").hex().upper().encode() + b"> >>"

page = b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 120 140] /Resources << >> >>"
profiles = []
for name, representation, depth in (("ordinary-small", "ordinary", 1), ("revision-small", "revision", 2),
        ("hybrid-small", "hybrid", 2), ("ordinary-deep", "ordinary", 1),
        ("revision-deep", "revision", 32), ("hybrid-deep", "hybrid", 32)):
    data = bytearray(b"%PDF-1.7\n")
    offsets = {}
    sections = []
    effective = {}
    for number, body in ((1, b"<< /Type /Catalog /Pages 2 0 R >>"),
            (2, b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), (3, page),
            (4, title("Latest revision" if depth == 1 else "Original revision"))):
        offsets[number] = len(data)
        data += f"{number} 0 obj\n".encode() + body + b"\nendobj\n"
        effective[str(number)] = dict(kind="ordinary", offset=offsets[number], generation=0)
    effective["0"] = dict(kind="free", offset=0, generation=65535)
    origin = len(data)
    rows = b"0000000000 65535 f\r\n" + b"".join(f"{offsets[n]:010d} 00000 n\r\n".encode() for n in range(1,5))
    data += b"xref\n0 5\n" + rows
    data += f"trailer\n<< /Size 5 /Root 1 0 R /Info 4 0 R >>\nstartxref\n{origin}\n%%EOF\n".encode()
    sections.append(dict(kind="primary-classic", origin=origin, rows=5, size=5, previous=None,
        rowBytes=len(rows), rowSha256=sha(rows), encodedBytes=0, decodedBytes=0,
        startxrefPosition=data.rfind(b"startxref\n"), eofPosition=data.rfind(b"%%EOF")))
    previous = origin
    members = []
    for revision in range(1, depth):
        page_offset = len(data)
        data += b"3 0 obj\n" + page + b"\nendobj\n"
        effective["3"] = dict(kind="ordinary", offset=page_offset, generation=0)
        if representation == "revision":
            info_offset = len(data)
            data += b"4 0 obj\n" + title("Latest revision") + b"\nendobj\n"
            origin = len(data)
            rows = f"{page_offset:010d} 00000 n\r\n{info_offset:010d} 00000 n\r\n".encode()
            data += b"xref\n3 2\n" + rows
            data += f"trailer\n<< /Size 5 /Root 1 0 R /Info 4 0 R /Prev {previous} >>\nstartxref\n{origin}\n%%EOF\n".encode()
            sections.append(dict(kind="primary-classic", origin=origin, rows=2, size=5, previous=previous,
                rowBytes=len(rows), rowSha256=sha(rows), encodedBytes=0, decodedBytes=0,
                startxrefPosition=data.rfind(b"startxref\n"), eofPosition=data.rfind(b"%%EOF")))
            effective["4"] = dict(kind="ordinary", offset=info_offset, generation=0)
        else:
            container = len(data)
            payload = b"4 0 " + title("Latest revision")
            assert len(payload) == 83
            data += f"6 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length {len(payload)} >>\nstream\n".encode()
            begin = len(data)
            data += payload + b"\nendstream\nendobj\n"
            members.append(dict(container=container, encodedBegin=begin, first=4, count=1,
                encodedBytes=83, decodedBytes=83, payloadSha256=sha(payload), objectNumber=4, memberIndex=0))
            supplement = len(data)
            payload = b"\x02" + (6).to_bytes(4,"big") + b"\0\0" + b"\x01" + container.to_bytes(4,"big") + b"\0\0" + b"\x01" + supplement.to_bytes(4,"big") + b"\0\0"
            data += b"7 0 obj\n<< /Type /XRef /Size 8 /W [1 4 2] /Index [4 1 6 2] /Length 21 >>\nstream\n"
            begin = len(data)
            data += payload + b"\nendstream\nendobj\n"
            origin = len(data)
            rows = f"{page_offset:010d} 00000 n\r\n{container:010d} 00000 n\r\n{supplement:010d} 00000 n\r\n".encode()
            data += b"xref\n3 1\n" + rows[:20] + b"6 2\n" + rows[20:]
            data += f"trailer\n<< /Size 8 /Root 1 0 R /Info 4 0 R /Prev {previous} /XRefStm {supplement} >>\nstartxref\n{origin}\n%%EOF\n".encode()
            sections.append(dict(kind="supplemental-unfiltered", origin=supplement, rows=3, size=8,
                containingPrimary=origin, encodedBegin=begin, encodedBytes=21, decodedBytes=21,
                encodedSha256=sha(payload), payloadSha256=sha(payload), payloadHex=payload.hex().upper(),
                widths=[1,4,2], ranges=[4,1,6,2], filters=[], parameterSlots=[], stageOutputs=[],
                containingStartxrefPosition=data.rfind(b"startxref\n"), containingEofPosition=data.rfind(b"%%EOF")))
            sections.append(dict(kind="primary-classic", origin=origin, rows=3, size=8, previous=previous,
                supplement=supplement, rowBytes=60, rowSha256=sha(rows), encodedBytes=0, decodedBytes=0,
                startxrefPosition=data.rfind(b"startxref\n"), eofPosition=data.rfind(b"%%EOF")))
            effective.update({"4":dict(kind="compressed",container=6,memberIndex=0,generation=0),
                "6":dict(kind="ordinary",offset=container,generation=0),"7":dict(kind="ordinary",offset=supplement,generation=0)})
        previous = origin
    physical = sum(section["rows"] for section in sections)
    receipt = dict(profile=name, representation=representation, bytes=len(data), sha256=sha(data),
        primarySections=depth, supplementalSections=len(members), examinedEntries=physical, effectiveEntries=len(effective),
        latestSize=8 if representation == "hybrid" else 5, latestSection=previous,
        latestRoot=[1,0], latestInfo=[4,0], selectedObjectNumbers=[1,2,3,4],
        selectionOrder="newest primary classic, its supplement if absent, then older primary" if members else "newest primary then older primary",
        sectionsOldestFirst=sections, effectiveMap=effective, objectStreams=members,
        declaredDecodedLifetime=21*len(members)+(83 if members else 0),
        expectedTitle="Latest revision", expectedBox=[0,0,120,140], expectedOperators=0,
        qualification="declared worked maps/counts; private visited/merge/decode/peak counters unavailable")
    assert len(data) <= 262144
    atomic(root / ("revision-measurement-"+name+".pdf"), bytes(data))
    atomic(root / ("revision-measurement-"+name+".provenance.json"), (json.dumps(receipt,indent=2)+"\n").encode())
    profiles.append(receipt)
    print(json.dumps({key:receipt[key] for key in ("profile","bytes","sha256","primarySections","supplementalSections","examinedEntries","effectiveEntries","declaredDecodedLifetime")}))
atomic(root / "revision-measurement-profiles.json", (json.dumps(dict(profiles=profiles),indent=2)+"\n").encode())
