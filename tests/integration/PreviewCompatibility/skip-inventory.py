"""Record preview test counts and skipped cases from archived CI TRX files."""

import argparse
from collections import Counter
import json
from pathlib import Path
import xml.etree.ElementTree as ET


def summarize(path):
    root = ET.parse(path)
    outcomes = Counter()
    skips = Counter()
    for test in root.findall(".//{*}UnitTestResult"):
        outcome = test.attrib["outcome"]
        outcomes[outcome] += 1
        if outcome == "NotExecuted":
            name = test.attrib["testName"]
            reason = " ".join((test.findtext(".//{*}Message") or "").split())
            skips[name, reason] += 1

    counters = root.find(".//{*}Counters")
    if counters is None or sum(outcomes.values()) != int(counters.attrib["total"]):
        raise ValueError(f"Missing test results or counters in {path}")
    return {
        "outcomes": dict(sorted(outcomes.items())),
        "skips": [
            {"case": name, "reason": reason, "count": count}
            for (name, reason), count in sorted(skips.items())
        ],
    }


def verify_reviewed(report, path):
    reviewed = json.loads(path.read_text(encoding="utf-8"))
    categories = {
        "measurement": "non-R1 measurement/source-evidence tooling unavailable",
        "taggedStructure": "paused PDF-055 tagged-structure behavior",
    }
    expected = Counter(
        (suite, name, category)
        for group, category in categories.items()
        for suite, name, count in reviewed[group]
        for _ in range(count)
    )
    for agent, suites in report["runs"].items():
        actual = Counter()
        for suite, data in suites.items():
            outcomes = data["outcomes"]
            if set(outcomes) - {"Passed", "NotExecuted"} or outcomes.get("Passed", 0) < reviewed["suites"][suite]:
                raise ValueError(f"{agent} {suite}: failed or missing source tests: {outcomes}")
            for row in data["skips"]:
                category = next((value for value in categories.values() if value in row["reason"]), row["reason"])
                actual[suite, row["case"], category] += row["count"]
        if actual != expected:
            raise ValueError(f"{agent}: added skips {dict(actual - expected)}; missing skips {dict(expected - actual)}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path, help="Directory containing the CI results-* artifacts.")
    parser.add_argument("--commit", required=True)
    parser.add_argument("--ci-run", required=True)
    parser.add_argument("--reviewed", type=Path, help="Fail unless skips match the reviewed disposition list.")
    args = parser.parse_args()
    report = {"commit": args.commit, "ciRun": args.ci_run, "runs": {}}
    for agent in ("ubuntu-latest", "windows-latest"):
        report["runs"][agent] = {
            suite: summarize(args.directory / f"results-{agent}" / f"{suite}.trx")
            for suite in ("Core", "Web")
        }
    if args.reviewed:
        verify_reviewed(report, args.reviewed)
    print(json.dumps(report, indent=2))


if __name__ == "__main__":
    main()
