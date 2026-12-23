"""AM original internal PNG predictor fixtures; no distribution license selected."""
import runpy
import sys
import json
from pathlib import Path

# Import the independent literal PDF/stored-block author, not a product encoder.
# Python filenames use dashes; load its fixed sibling explicitly.
write_fixture = runpy.run_path(str(Path(__file__).with_name("author-tiff-fixtures.py")))["write_fixture"]
literal = b"10 10 m\n90 10 l\n90 90 l\n10 90 l\nh\nf\n"
name = sys.argv[1] if len(sys.argv) > 1 else "sub"
tie = name in ("paeth-left-tie", "paeth-upper-tie")
if tie: literal = (b"%xxxx4>\n" if name == "paeth-left-tie" else b"%xxxx:n\n") + b"      n\n"
padding = name.startswith("padding-")
special = name in ("defaults", "null-defaults", "all-defaults", "empty", "invalid-tag", "tag-only", "partial-row", "long-comment")
mixed = name.startswith("mixed-")
packing = {"one": (1, 1), "two": (2, 1), "four": (4, 1), "sixteen": (16, 1),
           "colors-three": (8, 3), "colors-six": (8, 6), "sub-reset": (8, 1),
           "padding-one": (1, 1), "padding-two": (2, 1), "padding-four": (4, 1)}
depth, colors = packing.get(name, (8, 1))
tag = 4 if tie else 0 if mixed or padding else 1 if name in packing or special else {"sub": 1, "none": 0, "up": 2, "average": 3, "paeth": 4}[name]
columns = 6 if mixed or name in ("up", "average", "paeth") else 36
if tie: columns = 8
if name == "sub-reset": columns = 6
if name == "all-defaults": columns = 1
if name == "long-comment":
    literal = b"%" + b"a" * 5501 + b"\nn\n"
    columns = len(literal)
    tag = 0
if padding:
    columns = 2
    literal = b"\nS" if depth == 1 else b"\nn"
if name == "empty": literal = b""
row_bytes = columns
columns = row_bytes * 8 // (depth * colors)
if padding: columns -= 1
stride = (colors * depth + 7) // 8
predictor = int(name.split("-")[1]) if mixed else 11
predicted = bytearray()
for start in range(0, len(literal), row_bytes):
    row = literal[start:start + row_bytes]
    if mixed: tag = [0, 1, 2, 3, 4, 0][start // row_bytes]
    if tie: tag = 0 if start == 0 else 4
    predicted.append(tag)
    for i, value in enumerate(row):
        left = row[i - stride] if i >= stride else 0
        upper = literal[start - row_bytes + i] if start else 0
        prior = left if tag == 1 else upper if tag == 2 else (left + upper) // 2 if tag == 3 else 0
        if tag == 4:
            corner = literal[start - row_bytes + i - stride] if start and i >= stride else 0
            estimate = left + upper - corner
            choices = [left, upper, corner]  # Stable tie order left, upper, corner.
            prior = min(choices, key=lambda candidate: abs(estimate - candidate))
        predicted.append((value - prior) % 256)
parameters = f"/Predictor {predictor} /Colors {colors} /BitsPerComponent {depth} /Columns {columns}"
if name == "all-defaults": parameters = "/Predictor 10"
if name == "defaults": parameters = "/Predictor 15 /Columns 36"
if name == "null-defaults": parameters = "/Predictor 10 /Columns 36 /Colors null /BitsPerComponent null"
if name == "invalid-tag": predicted[0] = 5
if name == "tag-only": predicted = bytearray([1])
if name == "partial-row": predicted = predicted[:-1]
write_fixture("png-" + name + "-rectangle", literal, predicted, parameters,
              "Independent row differences and six required operators. Sub first31/30/20 differences31/FF/F0; Up uses six6-byte reconstructed rows, requiring previous reconstructed data rather than encoded data.")
path = Path(__file__).with_name("png-" + name + "-rectangle-provenance.json")
receipt = json.loads(path.read_text())
receipt["sources"] = ["ISO32000-1 7.4.4.4/Table10", "RFC2083 section6", "RFC1950", "RFC1951 3.2.4"]
if padding: receipt["notes"] = "Tag0 preserves nonzero unused packed padding. Final required S/n changes to R/l/backtick if low padding bits wrongly cleared; parsed operator behavior proves preservation."
if tie: receipt["notes"] = "Required n at second-row byte6: left tie(32,62,52) chooses32, or upper tie(32,110,58) chooses110. Wrong corner chooses52/58 and corrupts n into130/58 respectively."
path.write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
if padding:
    unused = row_bytes * 8 - columns * depth
    wrong = literal[:-1] + bytes([literal[-1] & (255 ^ ((1 << unused) - 1))])
    write_fixture("png-" + name + "-zero", wrong, bytes([0]) + wrong, parameters,
                  "Negative sensitivity control: only unused final packed padding zeroed; required S/n changes to R/l/backtick. Not a valid vector control.")
