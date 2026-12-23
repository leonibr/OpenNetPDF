"""Unexecuted I14 fixture-authoring candidate. Not a test, oracle or collector.

Execution requires a later explicit fixture-generation dispatch. Successful publication
would identify candidate bytes only; it never grants admission or capture permission.
"""

import argparse
import hashlib
import io
import json
import platform
import sys
from pathlib import Path


FILE_LIMIT = 4_194_304
TOTAL_LIMIT = 67_108_864
DOMAINS = (("gray-small", 64, "L"), ("rgb-small", 64, "RGB"),
           ("gray-large", 1024, "L"), ("rgb-large", 1024, "RGB"))
PINS = (
    ("C:/Python310/python.exe", 98_544,
     "8EAA62B6CA393AC1B8651B39F51DE8E8BF8D22ACA2627222D078E1C98ED875AD"),
    ("C:/Users/AshleyMarques/AppData/Roaming/Python/Python310/site-packages/PIL/__init__.py",
     2_118, "67EB17066B48015983C2AC01748E8BE115A35B172056F437BF8486D0DC4A7965"),
    ("C:/Users/AshleyMarques/AppData/Roaming/Python/Python310/site-packages/PIL/_imaging.cp310-win_amd64.pyd",
     2_489_344, "93C38C01B4420F5D8E19B11E2D652B7E5ED7EC015B7995432209E13DBA722B94"),
)


def digest(data):
    return hashlib.sha256(data).hexdigest().upper()


def bounded_file(path):
    with path.open("rb") as stream:
        data = stream.read(FILE_LIMIT + 1)
    if len(data) > FILE_LIMIT:
        raise ValueError("Source/provenance file exceeds its bound")
    return data


def literal_raster(side, mode):
    """Independent row construction from the architect's four literals, not Core code."""
    if mode == "L":
        row = b"".join(bytes([level]) * (side // 4) for level in (16, 80, 160, 240))
        return row * side
    if mode != "RGB":
        raise ValueError("Unknown synthetic channel order")
    red, green, blue, yellow = bytes((240, 16, 16)), bytes((16, 240, 16)), bytes((16, 16, 240)), bytes((240, 240, 16))
    top = red * (side // 2) + green * (side // 2)
    bottom = blue * (side // 2) + yellow * (side // 2)
    return top * (side // 2) + bottom * (side // 2)


class BoundedEncoderBuffer(io.BytesIO):
    def write(self, data):
        if self.tell() + len(data) > FILE_LIMIT:
            raise ValueError("Encoded candidate exceeds its bound")
        return super().write(data)


def jfif_candidate(data):
    """Explicit metadata emission only; this is not entropy/profile validation."""
    if len(data) < 20 or data[:4] != b"\xff\xd8\xff\xe0" or data[4:6] != b"\x00\x10":
        raise ValueError("Encoder did not emit the selected immediate APP0 extent")
    if data[6:11] != b"JFIF\x00" or data[11:13] not in (b"\x01\x01", b"\x01\x02"):
        raise ValueError("Unexpected JFIF identifier/version")
    if data[18:20] != b"\x00\x00":
        raise ValueError("Unexpected JFIF thumbnail")
    # Version1.02 is the selected declaration. Preserve the original bytes separately.
    # Whether these particular generated files satisfy the complete profile is pending.
    return data[:11] + b"\x01\x02" + data[13:]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output-directory", required=True,
                        help="Fresh candidate-only directory; existing paths are rejected")
    args = parser.parse_args()
    if sys.version_info[:3] != (3, 10, 1):
        raise ValueError("Pinned Python version required")
    observed_tools = []
    for location, length, sha in PINS:
        path = Path(location)
        data = bounded_file(path)
        if len(data) != length or digest(data) != sha:
            raise ValueError("Pinned tool identity differs; do not repin silently")
        observed_tools.append({"path": location, "bytes": length, "sha256": sha})
    if not Path(sys.executable).samefile(Path(PINS[0][0])):
        raise ValueError("Different Python entry executable")

    # Existing dependency only; no package installation. Imports happen only on dispatch.
    from PIL import Image, features
    import PIL
    import PIL._imaging
    if PIL.__version__ != "11.3.0" or features.version_feature("libjpeg_turbo") != "3.1.1":
        raise ValueError("Pinned encoder version differs")
    if not Path(PIL.__file__).samefile(Path(PINS[1][0])) or not Path(PIL._imaging.__file__).samefile(Path(PINS[2][0])):
        raise ValueError("Different imported encoder modules")

    directory = Path(args.output_directory)
    if directory.exists():
        raise FileExistsError("Preserve prior attempts; use a fresh directory")
    directory.mkdir(parents=False, exist_ok=False)
    total = 0
    artifacts = []

    def publish(name, data):
        nonlocal total
        if Path(name).name != name or not data or len(data) > FILE_LIMIT or len(data) > TOTAL_LIMIT - total:
            raise ValueError("Artifact publication exceeds its closed bounds")
        total += len(data)  # Admit attempted bytes before I/O; failure aborts this attempt.
        with (directory / name).open("xb") as stream:
            if stream.write(data) != len(data):
                raise OSError("Incomplete artifact write; preserve this failed attempt")
            stream.flush()
        result = {"path": name, "bytes": len(data), "sha256": digest(data)}
        artifacts.append(result)
        return result

    root = Path(__file__).resolve().parents[3]
    policy_paths = (
        ("docs/architecture/decisions/I14-offline-measurement-recipes.md",
         "5FBEA4157AE970B13E2F461364C1E3B5D66D5BBA0AE046C49386949D1614F994"),
        ("docs/architecture/decisions/I14-cc0-derivative-fixture-policy.md",
         "23BC590C224179E1D28C6351420CA834A48881BDC58EC383891E10901336C15E"),
    )
    authorities = []
    for relative, expected_hash in policy_paths:
        body = bounded_file(root / relative)
        if digest(body) != expected_hash:
            raise ValueError("Governing source changed; obtain a new reviewed candidate")
        authorities.append({"path": relative, "bytes": len(body), "sha256": digest(body)})
    # Retain actual installed software notices, distinct from self-authored CC0 data.
    import importlib.metadata
    distribution = importlib.metadata.distribution("Pillow")
    notices = []
    for member in distribution.files or ():
        if "licenses/" in str(member).replace("\\", "/"):
            path = Path(distribution.locate_file(member))
            if path.is_file():
                notices.append(publish("tool-license-" + path.name, bounded_file(path)))
    if not notices:
        raise ValueError("Actual encoder license notice missing")
    publish("producer-source.py", bounded_file(Path(__file__)))
    cc0 = bounded_file(root / "Temp/I14-cc0-derivative-fixture-preparation/upstream/LICENSES/CC0-1.0.txt")
    if digest(cc0) != "A2010F343487D3F7618AFFE54F789F5487602331C0A8D03F49E9A7C547CF0499":
        raise ValueError("Pinned CC0 legal text missing or changed")
    publish("CC0-1.0.txt", cc0)  # Reuse legal text only, never a derivative raster/JPEG.
    publish("SOURCE-RIGHTS.txt", b"Synthetic literal raster domains authored for the Ashley Marques PDF-library project; released as candidate data under CC0 1.0.\nTool/software licenses remain distinct. No upstream endorsement or independent oracle claim.\n")
    rows = []
    for name, side, mode in DOMAINS:
        raw = literal_raster(side, mode)
        raw_id = publish(name + ".raw", raw)
        with Image.frombytes(mode, (side, side), raw) as image:
            with BoundedEncoderBuffer() as buffer:
                image.save(buffer, format="JPEG", quality=95, subsampling=0,
                           optimize=False, progressive=False, exif=b"", icc_profile=None, dpi=(1, 1))
                encoded = buffer.getvalue()
        original = publish(name + "-encoder-original.jpg", encoded)
        final = publish(name + ".jpg", jfif_candidate(encoded))
        rows.append({"domain": name, "origin": "SelfAuthoredSyntheticCc0", "rowOrder": "TopRowFirst",
                     "channelOrder": "Gray8" if mode == "L" else "RGB8", "declaredWidth": side,
                     "declaredHeight": side, "rawSource": raw_id, "encoderOriginal": original,
                     "candidateJpeg": final, "requestedJfif": "1.02",
                     "normalization": {"offsets": [11, 12], "originalHex": encoded[11:13].hex(), "finalHex": "0102"},
                     "profileAdmission": None, "independentDecodedPixels": None, "roiTolerance": None,
                     "pdfOutput": None, "capacityAdmission": None, "evidenceReason": "UnverifiedCandidate"})
    manifest = {"kind": "I14 synthetic fixture preparation candidates; not collector records",
                "scope": "Generated byte identities only; no positive admission or readiness",
                "tools": observed_tools, "versions": {"python": sys.version, "pillow": PIL.__version__,
                "jpegApi": features.version_codec("jpg"), "libjpegTurbo": features.version_feature("libjpeg_turbo"),
                "platform": platform.platform()}, "toolIdentityScope": "Pinned critical modules, not a complete runtime dependency inventory",
                "settings": {"quality": 95, "subsampling": 0, "optimize": False, "progressive": False,
                             "exif": "empty", "icc_profile": None, "dpi": [1, 1]},
                "rights": "Self-authored synthetic CC0 data, not Web derivative cards",
                "authorities": authorities, "domains": rows, "artifacts": list(artifacts),
                "manifestSelfExcluded": True, "captureAuthorized": False, "independentReviewRequired": True,
                "limitations": ["Lossy encoding is not raw-raster equality", "Determinism/profile/pixels not independently validated",
                                "No PDF, performance, output-capacity or library behavior evidence"]}
    publish("candidate-manifest.json", (json.dumps(manifest, indent=2, sort_keys=True) + "\n").encode("utf-8"))
    # No cleanup/retry removes partial evidence; any exception leaves this attempt incomplete.


if __name__ == "__main__":
    main()
