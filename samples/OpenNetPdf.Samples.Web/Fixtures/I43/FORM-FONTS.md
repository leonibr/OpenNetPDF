# Fixed I43 form-font derivatives

These static fonts are fixed sample inputs under SIL OFL 1.1. Their
adjacent notices retain the complete original copyright, reserved-name and license
terms. Modified identities use AMFormSans, AMFormText, AMFormArabic and AMFormKorean;
no original author endorses these derivatives or the library.

- `AMFormSans-Regular.otf` and `AMFormSans-Bold.otf` derive from the unchanged
  I27 Adobe Source Sans 3.052R originals. Structured SFNT `name` and CFF Name INDEX,
  FamilyName and FullName identities change. The redundant MacRoman format-6 cmap
  and exact empty DSIG are omitted. A fixed U+0020–U+007E repertoire plus `.notdef`,
  layout/composite closure and CFF subroutine closure is retained. Original GIDs
  remain; unselected gaps contain no substituted artwork. The retained glyphs
  keep their outlines, widths and hints. `AMFormSans-OFL.txt` preserves Adobe's
  copyright and Reserved Font Name Source.
- `AMFormText-Regular.ttf` and `AMFormText-Italic.ttf` derive from the unchanged
  existing ABeeZee Regular and I27 ABeeZee Italic inputs, using the same fixed ASCII
  repertoire, `.notdef` and full composite/layout closure, original GIDs, hints,
  outlines and widths. Structured identities use AMFormText. The Regular `i`
  components retain their original ROUND_XY_TO_GRID flags and remain an explicit
  unsupported ink profile; the derivative does not flatten or repair that glyph.
  `AMFormText-OFL.txt` preserves ABeeZee's copyright and Reserved Font Name.
- `AMFormArabic-Regular.ttf` derives from the unchanged I28 Amiri 1.003 input.
  Its fixed repertoire is U+0020 SPACE, U+0644 LAM, U+0647 HEH and U+0651 SHADDA
  for the literal marked joining context `للّه`, plus U+0628 BEH as a retained
  unsupported composite profile and original U+0048 LATIN CAPITAL H as the
  descriptor policy's required stem witness. H is mapped metadata support, not
  a demonstration character; its actual outline and width remain.
  Original GIDs, glyph outlines, hints and
  widths remain, together with complete composite and GSUB/GPOS joining/layout
  closure for that repertoire. Surviving original positioning features/lookups
  remain intact, including the naturally retained Arabic mark-positioning script;
  no script metadata, glyph positions or new lookups are authored. Original
  ROUND_XY_TO_GRID wrappers are unchanged. The `rounded-compound` LayoutControl
  uses retained BEH to demonstrate that refusal rather than modifying its outline.
  The marked context is distinct from bare `لله`, whose original later GSUB
  substitution introduces an unsupported composite; marks are never deleted to
  make the input succeed.
  Structured identities use AMFormArabic;
  `AMFormArabic-OFL.txt` preserves the full Amiri copyright and OFL notice.
  This is a finite demonstration font, with no general Arabic-coverage claim.
- `AMFormKorean-Regular.ttf` derives from the unchanged I29 AMKorean fixture,
  itself NanumGothic 3.020. Structured identity changes; only redundant legacy
  Mac encoding-3 identity records are omitted. Full Windows Unicode identity
  records, all nonidentity notice records, GIDs, outlines, metrics, mappings and
  layout remain. `AMFormKorean-OFL.txt` preserves NHN's copyright and all Nanum/
  Naver reserved names.

These are fixture-authoring choices within the existing admitted input profiles.
Core does not strip unsupported tables or metadata, guess fonts or retry Full
when Subset refuses. Form consumers explicitly select the derivatives. Sans/Text
are finite source fonts authored once for all basic-ASCII sample inputs, never
subsets chosen from a live field value. Full registration embeds each complete
supplied derivative; it does not mean the original upstream repertoire is present.
Korean retains its complete original glyph program. Arabic/Korean use explicit
runtime Subset registration. Existing I27/I28/I29 assets, FormAuthoringSample and
unrelated consumers are unchanged; the original Amiri file remains intact.
The fixed italic caption says “slanted”.

`create-form-font-fixtures.py` uses fontTools 4.61.1 to rebuild the table directory,
SFNT checksums and `head.checkSumAdjustment` after structured editing. Original
timestamps are retained for deterministic output. It performs no network access,
product admission, rendering or measurement and creates no workflow manifests.
Use a temporary tooling directory, not a project/runtime dependency:

```powershell
$env:PYTHONPATH = (Resolve-Path Temp/r2-row2-font-tools).Path
python samples/PdfLibrary.Web/Fixtures/I43/create-form-font-fixtures.py
```

The source/version/license provenance remains in the original I27/I28/I29 README
files. The complete adjacent OFL notices apply when redistributing these assets.
The font licenses do not select the library's or generated documents' license.
