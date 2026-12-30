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


PDF_CASES = {
    "C06": ("merge", MERGED_PAGES),
    "C08": ("table", TABLE_PAGES),
    "C12": ("paragraph", [
        (240, 120, "First line.\nSecond line.\nThird line."),
        (240, 120, "Fourth line.\nFifth line."),
    ]),
}
MODES = ("sync", "async")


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


CONSUMER_FILES = (
    "PreviewCompatibility.dll",
    "PreviewCompatibility.deps.json",
    "PreviewCompatibility.runtimeconfig.json",
)
LIBRARY_FILES = ("OpenNetPdf.dll", "OpenNetPdf.Layout.dll")
EXPECTED_CASES = {(f"C{i:02d}", mode) for i in range(1, 13)
                  if i != 9 for mode in MODES} | {("C09", "sync")}


def check_consumer(output, version):
    report = json.loads((output / "consumer.json").read_text(encoding="utf-8"))
    for key in ("CoreAssembly", "LayoutAssembly"):
        if (report[key] or "").split("+", 1)[0] != version:
            raise ValueError(f"Incorrect loaded {key} version: {report[key]}")
    actual_cases = [(case["Id"], case["Mode"]) for case in report["Cases"]]
    if len(actual_cases) != len(EXPECTED_CASES) or set(actual_cases) != EXPECTED_CASES:
        raise ValueError(f"Missing or duplicate consumer cases: {actual_cases}")
    for case in report["Cases"]:
        if case["Passed"] and case["Id"] in PDF_CASES:
            stem, expected_pages = PDF_CASES[case["Id"]]
            try:
                check_pdf(output / f"{stem}-{case['Mode']}.pdf", expected_pages)
            except (ValueError, OSError, pypdf.errors.PyPdfError) as error:
                case.update(Passed=False, Error=str(error))
    return report


def run_binary_upgrade(work, inputs, candidate, args, baseline_hashes):
    bundle = work / "binary-upgrade"
    bundle.mkdir()
    for name in CONSUMER_FILES:
        artifact = args.baseline / "consumer-bin" / name
        if sha256(artifact) != baseline_hashes.get(name):
            raise ValueError(f"Published consumer checksum mismatch: {name}")
        shutil.copy2(artifact, bundle)
    for name in LIBRARY_FILES:
        shutil.copy2(candidate / name, bundle)

    output = args.output / "binary-upgrade"
    output.mkdir()
    subprocess.run(
        ["dotnet", str(bundle / "PreviewCompatibility.dll"),
         str(inputs), str(output), str(args.baseline)],
        cwd=bundle, check=True,
    )
    report = check_consumer(output, args.version)
    report.update(
        BaselineConsumer=baseline_hashes,
        ReplacementAssemblies={name: sha256(bundle / name) for name in LIBRARY_FILES},
        Outputs={path.name: sha256(path) for path in sorted(output.glob("*.pdf"))},
    )
    (output / "results.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    return report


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
        for stem, _ in PDF_CASES.values():
            for mode in MODES:
                name = f"{stem}-{mode}.pdf"
                digest = evidence["Outputs"].get(name)
                if digest is None:
                    raise ValueError(f"Expected {name} in the published baseline. Regenerate the baseline.")
                if sha256(baseline / name) != digest:
                    raise ValueError(f"Baseline PDF checksum mismatch: {name}")
    args.output.mkdir(parents=True, exist_ok=False)
    feed = str(args.feed.resolve()) if args.feed else "https://api.nuget.org/v3/index.json"
    for fixture, expected in FIXTURES.items():
        if sha256(fixture) != expected:
            raise ValueError(f"Fixture checksum mismatch: {fixture}")

    binary_upgrade = None
    consumer_hashes = None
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

        # The guide check rebuilds this project with different source examples.
        built = work / "bin" / "Release" / "net10.0"
        if not args.baseline:
            baseline_bundle = args.output / "consumer-bin"
            baseline_bundle.mkdir()
            for name in CONSUMER_FILES:
                shutil.copy2(built / name, baseline_bundle)
            consumer_hashes = {name: sha256(baseline_bundle / name) for name in CONSUMER_FILES}
        if args.binary_upgrade:
            baseline_hashes = evidence.get("BaselineConsumer")
            if not baseline_hashes or set(baseline_hashes) != set(CONSUMER_FILES):
                raise ValueError("Regenerate the published baseline to archive its compiled consumer.")
            binary_upgrade = run_binary_upgrade(work, inputs, built, args, baseline_hashes)

        guides = verify_guides(work, inputs, args.output, version)

    report = check_consumer(args.output, args.version)
    if consumer_hashes:
        report["BaselineConsumer"] = consumer_hashes
    if binary_upgrade:
        report["BinaryUpgrade"] = binary_upgrade
    report.update(
        Packages=archives, Guides=guides, Fixtures=fixture_hashes,
        Feed=feed, Sdk=sdk, OS=platform.platform(), IndependentReader=f"pypdf {pypdf.__version__}",
        Outputs={path.name: sha256(path) for path in sorted(args.output.glob("*.pdf"))},
    )
    if args.baseline:
        original = {(item["Id"], item["Mode"]): item for item in evidence["Cases"]}
        if len(original) != len(evidence["Cases"]) or set(original) != EXPECTED_CASES:
            raise ValueError("The published baseline has a different case inventory.")
        report["ChangedCases"] = [
            {"Published": original[case["Id"], case["Mode"]], "Candidate": case}
            for case in report["Cases"] if case != original[case["Id"], case["Mode"]]
        ]
    (args.output / "results.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    for case in report["Cases"]:
        status = "PASS" if case["Passed"] else f"FAIL: {case['Error']}"
        print(f"{case['Id']} {case['Mode']}: {status}")
    if binary_upgrade:
        failures = [case for case in binary_upgrade["Cases"] if not case["Passed"]]
        print(f"Binary upgrade: {len(binary_upgrade['Cases']) - len(failures)} passed")
        for case in failures:
            print(f"{case['Id']} {case['Mode']}: FAIL: {case['Error']}")
        if failures:
            return 1
    return 0 if all(case["Passed"] for case in report["Cases"]) else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--version", required=True)
    parser.add_argument("--feed", type=Path, help="Local package folder. Defaults to NuGet.org.")
    parser.add_argument("--baseline", type=lambda value: Path(value).resolve(),
                        help="Published preview report directory with the PDFs to reopen in C10.")
    parser.add_argument("--output", type=lambda value: Path(value).resolve(), required=True,
                        help="New directory for reports and generated PDFs.")
    parser.add_argument("--binary-upgrade", action="store_true",
                        help="Run the archived published consumer with the candidate assemblies.")
    args = parser.parse_args()
    if args.binary_upgrade and not args.baseline:
        parser.error("--binary-upgrade requires --baseline.")
    if pypdf.__version__ != "7.4.2":
        parser.error("The independent reader must be pypdf 7.4.2.")
    if not args.baseline and (args.feed or args.version != "0.1.0-alpha.1"):
        parser.error("--baseline is required for a comparison run.")
    return run(args)


if __name__ == "__main__":
    raise SystemExit(main())
