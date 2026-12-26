#!/usr/bin/env python3
"""Download the credited photos and fonts for the report samples."""

import argparse
from pathlib import Path
from urllib.request import Request, urlopen

PHOTOS = {
    "wind.jpg": 30037320,
    "solar.jpg": 16659262,
    "crops.jpg": 2886937,
    "greenhouse.jpg": 2234006,
}

FONT_REVISION = "ba5b6e57f9ba58c967fbe54dafb5eaa12fcc77c9"
FONTS = {
    "lato": ("Lato-Regular.ttf", "Lato-Bold.ttf"),
    "spectral": ("Spectral-Regular.ttf",),
    "ibmplexmono": ("IBMPlexMono-Regular.ttf",),
}


def download(url):
    request = Request(url, headers={"User-Agent": "OpenNetPDF-ReportSamples/1.0"})
    with urlopen(request, timeout=30) as response:
        return response.read()


def strip_jpeg_metadata(data):
    """Keep the JPEG scan unchanged and remove EXIF and embedded ICC metadata."""
    if not data.startswith(b"\xff\xd8"):
        raise ValueError("Expected a JPEG photo.")

    result = bytearray(data[:2])
    offset = 2
    while offset + 4 <= len(data) and data[offset] == 0xFF:
        marker = data[offset + 1]
        if marker == 0xDA:
            result.extend(data[offset:])
            return result

        length = int.from_bytes(data[offset + 2:offset + 4], "big")
        end = offset + 2 + length
        if length < 2 or end > len(data):
            break
        payload = data[offset + 4:end]
        if marker != 0xE1 and not (marker == 0xE2 and payload.startswith(b"ICC_PROFILE\0")):
            result.extend(data[offset:end])
        offset = end

    raise ValueError("JPEG photo does not have a valid scan header.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("assets_directory", type=Path)
    args = parser.parse_args()
    assets = args.assets_directory
    fonts = assets / "fonts"
    fonts.mkdir(parents=True, exist_ok=True)

    for name, photo_id in PHOTOS.items():
        photo_url = f"https://images.pexels.com/photos/{photo_id}/pexels-photo-{photo_id}.jpeg"
        photo = download(photo_url + "?auto=compress&cs=tinysrgb&w=1500")
        (assets / name).write_bytes(strip_jpeg_metadata(photo))

    for family, names in FONTS.items():
        source = f"https://raw.githubusercontent.com/google/fonts/{FONT_REVISION}/ofl/{family}"
        (fonts / f"{family}-OFL.txt").write_bytes(download(source + "/OFL.txt"))
        for name in names:
            (fonts / name).write_bytes(download(source + "/" + name))


if __name__ == "__main__":
    main()
