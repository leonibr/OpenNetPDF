"""Author fixed OFL derivatives for the existing I43 font-admission profiles.

Run with fontTools 4.61.1 available; no network or runtime font conversion occurs.
The original font files are read-only inputs. Sans/Text have fixed basic ASCII;
Arabic has the marked joining demonstration, a refused BEH, space and witness H. Repertoires never
depend on live field values. Production admission and Full/Subset choices remain.
"""

from io import BytesIO
from pathlib import Path

from fontTools.ttLib import TTFont
from fontTools import subset


HERE = Path(__file__).resolve().parent
FIXTURES = HERE.parent
IDENTITIES = {1, 2, 3, 4, 6, 16, 17, 18, 20, 21, 22, 25}
ASCII = range(0x20, 0x7f)
ARABIC = [0x20, 0x48, 0x0628, 0x0644, 0x0647, 0x0651]


def publish(path, data):
    candidate = path.with_name(path.name + ".candidate")
    candidate.write_bytes(data)
    candidate.replace(path)


def derivative(source, output, family, style, *, cff=False, repertoire=None,
               omit_legacy_identities=False):
    font = TTFont(FIXTURES / source, lazy=True, recalcBBoxes=False, recalcTimestamp=False)
    try:
        postscript = family + "-" + style
        identities = {
            1: family, 2: style, 3: "AM;" + postscript, 4: family + " " + style,
            6: postscript, 16: family, 17: style, 18: family + " " + style,
            20: postscript, 21: family, 22: style, 25: family,
        }
        names = font["name"]
        if omit_legacy_identities:
            # The full Windows Unicode names remain. Preserve every nonidentity
            # record, including original copyrights, trademarks and licenses.
            names.names = [record for record in names.names if not (
                record.nameID in IDENTITIES and record.platformID == 1 and record.platEncID == 3)]
        for record in names.names:
            if record.nameID in identities:
                record.string = identities[record.nameID].encode(record.getEncoding(), errors="strict")
        if cff:
            # Unicode format 4/12 maps retain every Unicode-to-GID mapping. The
            # redundant legacy MacRoman map is outside this fixed input profile.
            font["cmap"].tables = [table for table in font["cmap"].tables
                                   if not (table.platformID == 1 and table.platEncID == 0 and table.format == 6)]
            cff_font = font["CFF "].cff
            cff_font.fontNames = [postscript]
            top = cff_font.topDictIndex[0]
            top.FamilyName = family
            top.FullName = family + " " + style
        if "DSIG" in font:
            if font.getTableData("DSIG") != bytes.fromhex("0000000100000000"):
                raise ValueError("Only an exact empty DSIG may be omitted from a derivative.")
            del font["DSIG"]
        if repertoire is not None:
            # A fixed authored input repertoire, never live-value subsetting or
            # a runtime Full fallback. Retain GIDs, original hints, .notdef ink,
            # composite closure, actual layout closure and CFF subroutine closure.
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
            subsetter.populate(unicodes=repertoire)
            subsetter.subset(font)
        output_bytes = BytesIO()
        font.save(output_bytes, reorderTables=True)
        publish(HERE / output, output_bytes.getvalue())
        print(output)
    finally:
        font.close()


def main():
    derivative("I27/SourceSans3-Regular.otf", "AMFormSans-Regular.otf", "AMFormSans", "Regular", cff=True, repertoire=ASCII)
    derivative("I27/SourceSans3-Bold.otf", "AMFormSans-Bold.otf", "AMFormSans", "Bold", cff=True, repertoire=ASCII)
    derivative("../wwwroot/fonts/abeezee-regular.ttf", "AMFormText-Regular.ttf", "AMFormText", "Regular", repertoire=ASCII)
    derivative("I27/ABeeZee-Italic.ttf", "AMFormText-Italic.ttf", "AMFormText", "Italic", repertoire=ASCII)
    derivative("I28/Amiri-Regular.ttf", "AMFormArabic-Regular.ttf", "AMFormArabic", "Regular", repertoire=ARABIC)
    derivative("I29/AMKorean-Regular.ttf", "AMFormKorean-Regular.ttf", "AMFormKorean", "Regular", omit_legacy_identities=True)
    for source, output in [
        ("I27/SourceSans-LICENSE.md", "AMFormSans-OFL.txt"),
        ("I29/AMKorean-OFL.txt", "AMFormKorean-OFL.txt"),
        ("I27/ABeeZee-OFL.txt", "AMFormText-OFL.txt"),
        ("I28/Amiri-OFL.txt", "AMFormArabic-OFL.txt"),
    ]:
        publish(HERE / output, (FIXTURES / source).read_bytes())


if __name__ == "__main__":
    main()
