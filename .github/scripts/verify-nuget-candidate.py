"""Validate the exact Core and Layout archives from a successful CI run."""

import hashlib
import re
import sys
import xml.etree.ElementTree as ET
import zipfile
from pathlib import Path

PACKAGE_IDS = ("OpenNetPdf", "OpenNetPdf.Layout")
REPOSITORY = "https://github.com/leonibr/OpenNetPDF"


def verify(directory: Path, commit: str) -> str:
    if not re.fullmatch(r"[0-9a-f]{40}", commit):
        raise ValueError("Expected a full Git commit SHA.")

    manifest = {}
    for line in (directory / "SHA256SUMS").read_text(encoding="ascii").splitlines():
        entry = re.fullmatch(r"([0-9a-f]{64})  (OpenNetPdf\.[\w.-]+\.nupkg)", line)
        if not entry or entry[2] in manifest:
            raise ValueError("Invalid or duplicate checksum entry.")
        manifest[entry[2]] = entry[1]

    archives = sorted(directory.glob("*.nupkg"))
    if {p.name for p in directory.iterdir()} != set(manifest) | {"SHA256SUMS"}:
        raise ValueError("Unexpected file in the candidate artifact.")
    if len(archives) != 2 or {p.name for p in archives} != manifest.keys():
        raise ValueError("Expected checksums for exactly two NuGet packages.")

    versions = {}
    for archive in archives:
        with archive.open("rb") as stream:
            if hashlib.file_digest(stream, "sha256").hexdigest() != manifest[archive.name]:
                raise ValueError(f"Checksum mismatch for {archive.name}.")
        with zipfile.ZipFile(archive) as package:
            nuspecs = [name for name in package.namelist() if name.endswith(".nuspec")]
            if len(nuspecs) != 1:
                raise ValueError(f"Expected one package manifest in {archive.name}.")
            metadata = ET.fromstring(package.read(nuspecs[0])).find("{*}metadata")
            if metadata is None:
                raise ValueError(f"Missing metadata in {archive.name}.")
            package_id = metadata.findtext("{*}id")
            version = metadata.findtext("{*}version")
            source = metadata.find("{*}repository")
            if package_id not in PACKAGE_IDS or package_id in versions:
                raise ValueError(f"Unexpected package ID in {archive.name}.")
            if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+(?:-[a-z0-9]+(?:[.-][a-z0-9]+)*)?", version or ""):
                raise ValueError(f"Invalid package version in {archive.name}.")
            if archive.name != f"{package_id}.{version}.nupkg":
                raise ValueError(f"Filename does not match manifest in {archive.name}.")
            if (metadata.findtext("{*}projectUrl") != REPOSITORY or source is None
                    or source.get("url") != REPOSITORY + ".git" or source.get("commit") != commit):
                raise ValueError(f"Repository metadata does not match the CI run in {archive.name}.")
            versions[package_id] = version

    if len(set(versions.values())) != 1:
        raise ValueError("Core and Layout package versions differ.")
    return versions["OpenNetPdf"]


def verify_published_payload(candidate: Path, published: Path) -> None:
    """Compare the original CI payload with the NuGet repository-signed package."""
    with zipfile.ZipFile(candidate) as expected, zipfile.ZipFile(published) as actual:
        if set(actual.namelist()) != set(expected.namelist()) | {".signature.p7s"}:
            raise ValueError("Published package has unexpected archive entries.")
        for name in expected.namelist():
            if name != "[Content_Types].xml" and expected.read(name) != actual.read(name):
                raise ValueError(f"Published package differs from the verified candidate: {name}.")


if __name__ == "__main__":
    if len(sys.argv) == 4 and sys.argv[1] == "--published-payload":
        verify_published_payload(Path(sys.argv[2]), Path(sys.argv[3]))
    else:
        print(verify(Path(sys.argv[1]), sys.argv[2]))
