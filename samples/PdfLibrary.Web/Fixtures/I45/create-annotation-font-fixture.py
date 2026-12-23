"""Author the fixed Latin I45 input; requires fontTools 4.61.1.

No network, runtime conversion or live-caption subsetting is involved. The I29
source stays untouched. Full registration embeds the entire authored derivative.
"""

from io import BytesIO
from pathlib import Path

import fontTools
from fontTools import subset
from fontTools.ttLib import TTFont


HERE = Path(__file__).resolve().parent
SOURCE = HERE.parent / "I29" / "AMJapanese-Regular.ttf"
NOTICE = HERE.parent / "I29" / "AMJapanese-OFL.txt"
ASCII = range(0x20, 0x7F)
FAMILY = "AMAnnotationSans"
POSTSCRIPT = FAMILY + "-Regular"
IDENTITIES = {
    1: FAMILY, 2: "Regular", 3: "1.062;AM;" + POSTSCRIPT,
    4: FAMILY + " Regular", 6: POSTSCRIPT, 16: FAMILY, 17: "Regular",
    18: FAMILY + " Regular", 20: POSTSCRIPT, 21: FAMILY, 22: "Regular",
    25: FAMILY,
}


def publish(path, data):
    candidate = path.with_name(path.name + ".candidate")
    candidate.write_bytes(data)
    candidate.replace(path)


def main():
    if fontTools.__version__ != "4.61.1":
        raise ValueError("Use the pinned fixture authoring tool fontTools 4.61.1.")
    original = TTFont(SOURCE, recalcBBoxes=False, recalcTimestamp=False)
    font = TTFont(SOURCE, recalcBBoxes=False, recalcTimestamp=False)
    try:
        expected = {cp: original.getBestCmap()[cp] for cp in ASCII}
        # Refuse conflicting nominal Unicode mappings before any redundant map
        # can be omitted. Format 14 describes variation selectors, not a second
        # nominal scalar map; its irrelevant variation mappings drop naturally.
        for table in original["cmap"].tables:
            if table.isUnicode() and table.format in (4, 12):
                for cp, glyph in expected.items():
                    if table.cmap.get(cp) != glyph:
                        raise ValueError("The source Unicode maps disagree on fixed ASCII.")
        notices = [(r.nameID, r.platformID, r.platEncID, r.langID, r.string)
                   for r in original["name"].names if r.nameID not in IDENTITIES]
        for record in font["name"].names:
            if record.nameID in IDENTITIES:
                record.string = IDENTITIES[record.nameID].encode(record.getEncoding(), errors="strict")
        names = list(font["name"].names)
        options = subset.Options()
        options.retain_gids = True
        options.notdef_glyph = True
        options.notdef_outline = True
        options.glyph_names = True
        options.hinting = True
        options.layout_features = ["*"]
        options.name_IDs = ["*"]
        options.name_languages = ["*"]
        options.name_legacy = True
        options.recalc_bounds = False
        options.recalc_timestamp = False
        options.canonical_order = True
        subsetter = subset.Subsetter(options=options)
        subsetter.populate(unicodes=ASCII)
        subsetter.subset(font)
        # Keep even labels for features outside this repertoire. fontTools may
        # prune those records despite name_IDs=["*"]. They are inert metadata.
        font["name"].names = names
        if not font["cmap"].tables or any(
                not t.isUnicode() or t.format != 4 or t.cmap != expected
                for t in font["cmap"].tables):
            raise ValueError("The authored input must retain agreeing ASCII format-4 maps only.")
        for name in subsetter.glyphs_retained:
            if font.getGlyphID(name) != original.getGlyphID(name):
                raise ValueError("A retained glyph ID changed.")
            if font["hmtx"].metrics[name] != original["hmtx"].metrics[name]:
                raise ValueError("A retained glyph's horizontal metrics changed.")
            if "vmtx" in original and font["vmtx"].metrics[name] != original["vmtx"].metrics[name]:
                raise ValueError("A retained glyph's vertical metrics changed.")
            if font["glyf"][name].compile(font["glyf"], recalcBBoxes=False) != original["glyf"][name].compile(original["glyf"], recalcBBoxes=False):
                raise ValueError("A retained glyph's outline, components or hints changed.")
        for tag in ("cvt ", "fpgm", "prep"):
            if tag in original and font.getTableData(tag) != original.getTableData(tag):
                raise ValueError("A global hint program changed.")
        if notices != [(r.nameID, r.platformID, r.platEncID, r.langID, r.string)
                       for r in font["name"].names if r.nameID not in IDENTITIES]:
            raise ValueError("A nonidentity name/notice record changed.")
        output = BytesIO()
        font.save(output, reorderTables=True)
        payload = output.getvalue()
        publish(HERE / "AMAnnotationSans-Regular.ttf", payload)
        publish(HERE / "AMAnnotationSans-OFL.txt", NOTICE.read_bytes())
        print(f"AMAnnotationSans-Regular.ttf: {len(payload)} bytes; "
              f"{len(subsetter.glyphs_retained)} retained glyphs; "
              f"{len(font['cmap'].tables)} agreeing format-4 Unicode maps")
    finally:
        font.close()
        original.close()


if __name__ == "__main__":
    main()
