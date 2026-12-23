# Fixed I45 Latin annotation input

`AMAnnotationSans-Regular.ttf` is a static, renamed derivative of the existing
[`I29/AMJapanese-Regular.ttf`](../I29/AMJapanese-Regular.ttf), itself derived from
M PLUS1p Regular **1.062**. The complete original M+ FONTS copyright and SIL Open
Font License are retained in [`AMAnnotationSans-OFL.txt`](AMAnnotationSans-OFL.txt).
The notice declares no reserved font name. The original source file and its
notice are unchanged; the derivative's identity avoids implying an upstream
endorsement.

[`create-annotation-font-fixture.py`](create-annotation-font-fixture.py) uses
fontTools **4.61.1** with the fixed U+0020–U+007E repertoire, full layout and
composite closure, retained original GIDs, `.notdef` ink, outlines, widths and
hints. Structured font identity records use `AMAnnotationSans`; nonidentity
name and notice records remain intact. The authoring script refuses disagreeing
source nominal Unicode format-4/12 mappings and requires agreeing format-4 maps
in its output. Format 14 describes variation selectors rather than nominal
mappings. FontTools naturally omits redundant format-12 maps and irrelevant
variation mappings for this fixed BMP repertoire.
Required SFNT offsets/checksums are font-format fields, not workflow manifests.

The selected binding registers the entire derivative using explicit basic
TrueType **Full** embedding. The unchanged caption inputs `Fixed supplied artwork`
and `First artwork` / `Second artwork`, plus the shared form values `Independent`
and `Before`, use the source's unchanged glyph outlines. Capital H retains its
original all-on-curve points and equal quarter-height stem widths. The exact
captions have no transitive rounded components. This is never live-value
subsetting, a registration retry, host-font discovery or a Core admission change.

The ASCII repertoire is an input coverage choice, not a claim about every glyph
and appearance setting. Unsupported composites and other ink boundaries remain
refusals; no glyph flags, metrics or admission rules are changed. Arabic inputs
are unaffected. Fixture authoring and inspection do not establish product
admission, correct shaping, visual fidelity or release acceptance; those require
their separately recorded evidence.
