"""Run the package-only preview compatibility checks in a fresh consumer project."""

import argparse
import hashlib
import json
import platform
import re
import shutil
import subprocess
import tempfile
import xml.etree.ElementTree as ET
from pathlib import Path

import pypdf

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
FIXTURES = {
    HERE / "classic.pdf": "1e596d0f651bc8e1cc076ea226605c7dadd8503805b7588b4bde2a73122fe82c",
    ROOT / "tests/fixtures/I08/mupdf-embedded-truetype.pdf":
        "2d18656fc1d0774f523a8fa75dc2ebe6875168edf12a727864f3fd3f78187a9a",
    ROOT / "tests/fixtures/I08/mupdf-default-images.pdf":
        "aa0289470de545b7dbf7876ddeb99fd8822f6a9e9c8ded6e58c465235cf67fd7",
    ROOT / "tests/fixtures/I11/ABeeZee-Regular.ttf":
        "2901c8df256648cc2bb2e3afb381cb8d28e65ed3dbe11de20695ae4d5ffdeda9",
}
MERGED_PAGES = [
    (216, 288, ""), (210, 280, "Third page"), (300, 220, "Second page"),
    (300, 220, "Second page"), (240, 320, "First page"),
]

TABLE_PAGES = [
    (240, 172, "Item\nRow 1\nRow 2\nRow 3\nPage 1 of 2"),
    (240, 172, "Item\nRow 4\nRow 5\nRow 6\nPage 2 of 2"),
]


def sha256(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def check_pdf(path, expected):
    reader = pypdf.PdfReader(path, strict=True)
    pages = [
        (tuple(page.mediabox), page.extract_text().strip())
        for page in reader.pages
    ]
    expected = [((0, 0, width, height), text) for width, height, text in expected]
    if pages != expected:
        raise ValueError(f"Expected pages {expected}, got {pages}")


def verify_guides(work, inputs, output, version):
    guide = ROOT / "docs/guides/common-workflows.md"
    examples = re.findall(r"```csharp\n(.*?)\n```", guide.read_text(encoding="utf-8"), re.S)
    classic = inputs / "classic.pdf"
    merge = output / "guide-merge.pdf"
    table = output / "guide-table.pdf"
    cases = [
        ("preview", [classic], "Provisional: 2 pages, first page 210 x 280 pt\nValidated: 2 pages"),
        ("extract", [classic, "Third page"], "Third page\nMatches: 1"),
        ("merge", [classic, inputs / "mupdf-embedded-truetype.pdf", merge], ""),
        ("table", [inputs / "ABeeZee-Regular.ttf", table], ""),
    ]
    verified = []
    for code, (name, arguments, expected) in zip(examples, cases, strict=True):
        (work / "Program.cs").write_text(code + "\n", encoding="utf-8")
        actual = subprocess.check_output(
            ["dotnet", "run", "--no-restore", "-c", "Release", version, "--", *map(str, arguments)],
            cwd=work, text=True,
        ).strip()
        if actual != expected:
            raise ValueError(f"Unexpected {name} example output: {actual!r}")
        verified.append(name)
    check_pdf(merge, [(216, 288, ""), (210, 280, "Third page"),
                      (240, 320, "First page"), (240, 320, "First page")])
    check_pdf(table, TABLE_PAGES)
    return verified


def run(args):
    baseline = args.baseline or args.output
    fixture_hashes = {path.name: digest for path, digest in FIXTURES.items()}
    if args.baseline:
        evidence = json.loads((baseline / "results.json").read_text(encoding="utf-8"))
        if evidence["Feed"] != "https://api.nuget.org/v3/index.json" or set(evidence["Packages"]) != {
            "OpenNetPdf/0.1.0-alpha.1", "OpenNetPdf.Layout/0.1.0-alpha.1",
        }:
            raise ValueError("Expected baseline evidence from the published 0.1.0-alpha.1 packages.")
        if evidence["Fixtures"] != fixture_hashes:
            raise ValueError("The published baseline used different fixtures.")
        for name in ("merge-sync.pdf", "merge-async.pdf", "table-sync.pdf", "table-async.pdf"):
            if sha256(baseline / name) != evidence["Outputs"].get(name):
                raise ValueError(f"Baseline PDF checksum mismatch: {name}")
    args.output.mkdir(parents=True, exist_ok=False)
    feed = str(args.feed.resolve()) if args.feed else "https://api.nuget.org/v3/index.json"
    for fixture, expected in FIXTURES.items():
        if sha256(fixture) != expected:
            raise ValueError(f"Fixture checksum mismatch: {fixture}")

    with tempfile.TemporaryDirectory(prefix="opennetpdf-preview-") as directory:
        work = Path(directory)
        inputs = work / "inputs"
        inputs.mkdir()
        for fixture in FIXTURES:
            shutil.copy2(fixture, inputs)
        for name in ("Program.cs", "PreviewCompatibility.csproj"):
            shutil.copy2(HERE / name, work)
        shutil.copy2(ROOT / "global.json", work)
        config = ET.Element("configuration")
        sources = ET.SubElement(config, "packageSources")
        ET.SubElement(sources, "clear")
        ET.SubElement(sources, "add", key="preview", value=feed)
        ET.ElementTree(config).write(work / "NuGet.Config", encoding="utf-8", xml_declaration=True)

        packages = work / "packages"
        version = f"-p:PreviewPackageVersion={args.version}"
        sdk = subprocess.check_output(["dotnet", "--version"], cwd=work, text=True).strip()
        subprocess.run(
            ["dotnet", "restore", "--configfile", "NuGet.Config", "--packages", str(packages),
             "--no-http-cache", version],
            cwd=work, check=True,
        )
        assets = json.loads((work / "obj/project.assets.json").read_text(encoding="utf-8"))
        expected = {f"OpenNetPdf/{args.version}", f"OpenNetPdf.Layout/{args.version}"}
        if set(assets["libraries"]) != expected:
            raise ValueError(f"Unexpected restore result: {list(assets['libraries'])}")
        archives = {}
        for name in sorted(expected):
            package, release = name.lower().split("/")
            path = packages / package / release / f"{package}.{release}.nupkg"
            archives[name] = sha256(path)
        subprocess.run(
            ["dotnet", "run", "--no-restore", "-c", "Release", version, "--",
             str(inputs), str(args.output), str(baseline)],
            cwd=work, check=True,
        )

        guides = verify_guides(work, inputs, args.output, version)

    report = json.loads((args.output / "consumer.json").read_text(encoding="utf-8"))
    for key in ("CoreAssembly", "LayoutAssembly"):
        if (report[key] or "").split("+", 1)[0] != args.version:
            raise ValueError(f"Incorrect loaded {key} version: {report[key]}")
    actual_cases = [(case["Id"], case["Mode"]) for case in report["Cases"]]
    expected_cases = {(f"C{i:02d}", mode) for i in range(1, 11) if i != 9 for mode in ("sync", "async")}
    expected_cases.add(("C09", "sync"))
    if len(actual_cases) != len(expected_cases) or set(actual_cases) != expected_cases:
        raise ValueError(f"Missing or duplicate consumer cases: {actual_cases}")
    for case in report["Cases"]:
        if case["Passed"] and case["Id"] in {"C06", "C08"}:
            try:
                if case["Id"] == "C06":
                    check_pdf(args.output / f"merge-{case['Mode']}.pdf", MERGED_PAGES)
                else:
                    check_pdf(args.output / f"table-{case['Mode']}.pdf", TABLE_PAGES)
            except (ValueError, OSError, pypdf.errors.PyPdfError) as error:
                case.update(Passed=False, Error=str(error))
    report.update(
        Packages=archives, Guides=guides, Fixtures=fixture_hashes,
        Feed=feed, Sdk=sdk, OS=platform.platform(), IndependentReader=f"pypdf {pypdf.__version__}",
        Outputs={path.name: sha256(path) for path in sorted(args.output.glob("*.pdf"))},
    )
    if args.baseline:
        original = {(item["Id"], item["Mode"]): item for item in evidence["Cases"]}
        if len(original) != len(evidence["Cases"]) or set(original) != expected_cases:
            raise ValueError("The published baseline has a different case inventory.")
        report["ChangedCases"] = [
            {"Published": original[case["Id"], case["Mode"]], "Candidate": case}
            for case in report["Cases"] if case != original[case["Id"], case["Mode"]]
        ]
    (args.output / "results.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    for case in report["Cases"]:
        status = "PASS" if case["Passed"] else f"FAIL: {case['Error']}"
        print(f"{case['Id']} {case['Mode']}: {status}")
    return 0 if all(case["Passed"] for case in report["Cases"]) else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--version", required=True)
    parser.add_argument("--feed", type=Path, help="Local package folder. Defaults to NuGet.org.")
    parser.add_argument("--baseline", type=lambda value: Path(value).resolve(),
                        help="Published preview report directory with the PDFs to reopen in C10.")
    parser.add_argument("--output", type=lambda value: Path(value).resolve(), required=True,
                        help="New directory for reports and generated PDFs.")
    args = parser.parse_args()
    if pypdf.__version__ != "7.4.2":
        parser.error("The independent reader must be pypdf 7.4.2.")
    if not args.baseline and (args.feed or args.version != "0.1.0-alpha.1"):
        parser.error("--baseline is required for a comparison run.")
    return run(args)


if __name__ == "__main__":
    raise SystemExit(main())
