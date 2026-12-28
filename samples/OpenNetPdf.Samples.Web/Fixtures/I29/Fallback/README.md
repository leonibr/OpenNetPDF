# Complementary whole-context fallback fixtures

Both full-outline fixtures derive from the repository's unchanged pinned Amiri
Regular1.003 source in `Fixtures/I28/Amiri-Regular.ttf`. The complete upstream
[Amiri OFL](Amiri-OFL.txt) applies, including its copyrights. No endorsement is
claimed; these are modified fonts distributed under that OFL, not library licensing.

`AMArabicBase-Regular.ttf` removes U+064E ARABIC FATHA from every Unicode cmap.
`AMArabicMark-Regular.ttf` removes U+0628 ARABIC LETTER BEH from every Unicode cmap.
They collectively cover BEH+FATHA, but neither alone maps that whole grapheme/joining
context. The fixed `fallback-context` recipe must refuse rather than split it.
These intentionally incomplete maps are not general Arabic fonts.

The asset-authoring script rebuilds cmap4/cmap12 consistently, preserves original
glyph IDs, all outlines, shaping tables, metrics, embedding rights and capital H,
renames structured family/full/PostScript/unique and related identity records to
AMArabicBase/AMArabicMark, and rebuilds directory/table and whole-font checksums.
Copyright/trademark/license records remain. No signatures are stripped. Other table
payloads remain unchanged, apart from head's required checksum adjustment.

No product parser, registration, shaping, output, rendering or conformance check has
run. Source map modifications explain the fixed demo; they do not prove production
admission or literal glyph/position results. Verification remains deferred. Runtime
uses embedded fixed resources and never executes the authoring script or downloads
fonts. The script uses Python's standard library; it adds no product dependency.
