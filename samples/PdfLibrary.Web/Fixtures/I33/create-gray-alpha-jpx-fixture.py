"""Author the fixed, offline I33 16x16 Gray8 plus unassociated-alpha JP2."""

from pathlib import Path

from PIL import Image


HERE = Path(__file__).resolve().parent
DESTINATION = HERE / "jp2-gray-alpha-lossless.jp2"
TEMPORARY = DESTINATION.with_suffix(".jp2.tmp")


def main() -> None:
    image = Image.new("LA", (16, 16))
    image.putdata([(x * 16 + y, 255 - (x * 8 + y * 4))
                   for y in range(16) for x in range(16)])
    try:
        image.save(TEMPORARY, format="JPEG2000", no_jp2=False,
                   irreversible=False, num_resolutions=3,
                   codeblock_size=(4, 4), precinct_size=(8, 8),
                   progression="LRCP", mct=0)
        TEMPORARY.replace(DESTINATION)
    finally:
        image.close()
        TEMPORARY.unlink(missing_ok=True)


if __name__ == "__main__":
    main()
