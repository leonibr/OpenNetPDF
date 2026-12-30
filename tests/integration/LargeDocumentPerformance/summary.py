"""Validate repeated results and report medians from fresh-process measurements."""

from collections import Counter
import json
from pathlib import Path
from statistics import median
import sys

root = Path(sys.argv[1])
baseline = Path(sys.argv[2]) if len(sys.argv) == 3 else None
if baseline and (baseline / "fixtures.sha256").read_bytes() != (root / "fixtures.sha256").read_bytes():
    raise ValueError("The baseline and candidate fixture hashes differ.")
print("| Fixture | Operation | Median ms | Managed bytes | New peak RSS bytes |")
print("| --- | --- | ---: | ---: | ---: |")
for fixture in ("compact", "illustrated", "attachment-heavy"):
    path = root / f"{fixture}.jsonl"
    results = [json.loads(line) for line in path.read_text().splitlines()]
    counts = Counter(result["Operation"] for result in results)
    if set(counts) != {"strict-open", "preview", "lazy-index", "selected-text", "validate"} \
            or len(set(counts.values())) != 1:
        raise ValueError(f"{path}: incomplete measurement series")
    expected = results[0]
    if expected["Operation"] != "strict-open" or expected["TextSha256"] is None:
        raise ValueError(f"{path}: missing strict-open reference")
    if baseline:
        prior = [json.loads(line) for line in (baseline / path.name).read_text().splitlines()]
        keys = ("Operation", "PageCount", "LastPage", "TextSha256")
        before = [[sample[key] for key in keys] for sample in prior]
        after = [[sample[key] for key in keys] for sample in results]
        if before != after:
            raise ValueError(f"{path}: the candidate changed the sample count, geometry, or selected text")
    for result in results:
        for key in ("PageCount", "LastPage"):
            if result[key] != expected[key]:
                raise ValueError(f"{path}: mismatched {key}")
        if result["TextSha256"] is not None and result["TextSha256"] != expected["TextSha256"]:
            raise ValueError(f"{path}: mismatched selected text")
    for operation in dict.fromkeys(result["Operation"] for result in results):
        samples = [result for result in results if result["Operation"] == operation]
        ms, managed, rss = (median(result[key] for result in samples)
                            for key in ("Milliseconds", "AllocatedBytes", "NewPeakBytes"))
        print(f"| {path.stem} | {operation} | {ms:.2f} | {managed:,.0f} | {rss:,.0f} |")
