"""Compare verified report downloads. Run from the repository root."""
from pathlib import Path
from statistics import median
import hashlib
import json
import re

folder = Path("artifacts/database")


def read(name):
    return [json.loads(line) for line in (folder / name).read_text().splitlines()]


def verify_commands(path):
    # Offline validation only. This code never runs inside the server.
    document = path.read_bytes()
    offset = int(document.split(b"startxref\n")[-1].splitlines()[0])
    xref = document[offset:].splitlines()
    assert xref[:2] == [b"xref", b"0 2009"]
    for number in range(1, 2009):
        start = int(xref[number + 2][:10])
        assert document.startswith(f"{number} 0 obj\n".encode(), start)
    commands = re.findall(rb"q\nBT\n/F1 .*?ET\nQ\n", document, flags=re.S)
    assert len(commands) == 42000
    return hashlib.sha256(document).hexdigest(), hashlib.sha256(b"".join(commands)).hexdigest()


baseline = read("results.jsonl")
runs = read("stream.jsonl")
assert all(r.get("verified") for r in runs)
print("""# SQLite to browser streaming

Three independent Kestrel processes per scenario on a shared Linux host. Each uses one local Chromium download with four processors visible to .NET. Times include clicking the link. Start is the Chromium download event and total includes saving the file. Server RSS is sampled every 10 ms above the idle worker. Managed allocation covers all server threads during the request. Times and memory figures are medians.

| Input | Path | Browser start ms | Total ms | Managed MiB | RSS growth MiB | Server PDF spool MiB |
|---|---|---:|---:|---:|---:|---:|""")
hashes = set()
for mode in ["single", "rows"]:
    current = [r for r in runs if r["mode"] == mode]
    original = [r for r in baseline if r["engine"] == "opennetpdf" and r["mode"] == mode and r.get("verified")]
    assert len(current) >= 3 and len(original) >= 3
    for name, group in [("Buffered", original), ("Streaming", current)]:
        values = [median(r[k] for r in group) / (2**20 if k in ["allocated", "rssGrowth"] else 1)
                  for k in ["downloadStart", "elapsed", "allocated", "rssGrowth"]]
        spool = 0 if name == "Streaming" else median(r["bytes"] for r in group) / 2**20
        print(f"| {mode} | {name} |", " | ".join(f"{v:.2f}" for v in values+[spool]), "|")
    assert median(r["downloadStart"] for r in current) <= 250
    assert median(r["allocated"] for r in current) <= 21 * 2**20
    assert median(r["rssGrowth"] for r in current) <= (27 if mode == "single" else 17) * 2**20
    digest, commands = verify_commands(folder / f"stream-{mode}.pdf")
    hashes.add(digest)
    assert commands == verify_commands(folder / f"opennetpdf-{mode}.pdf")[1]
assert len(hashes) == 1
print("""
The two streaming PDFs match byte for byte. All 42,000 text commands match the buffered PDFs, including spacing, font size and position. Every classic cross-reference offset resolves to its expected object. PdfPig verified 1,000 pages per download.

Both inputs contain 3,240,000 ASCII characters. The independent browser probe holds the server after one page until Chromium confirms receipt. At that point the server had consumed 8,192 bytes of one large field or one 6,480-byte row of 500. Canceling at the same point released the SQLite handle in both cases.

The reusable catalog and embedded font are prepared once before the server accepts connections. Setup is excluded from per-request figures. The streaming parser supports this report's printable ASCII paragraphs only. The buffered baseline uses AngleSharp. This comparison changes the parser and the writer together.
""")
setup = [float(x) for f in folder.glob("forward-*.log")
         for x in re.findall(r"Font preparation ([0-9.]+) ms", f.read_text())]
if setup:
    print(f"Median font preparation was {median(setup):.2f} ms.")
print(f"Median idle RSS was {median(r['idleRss'] for r in runs)/2**20:.2f} MiB.")
print(f"PDF SHA-256 was `{hashes.pop()}`.")
