# Fixed I28 shaping assets

Source-authored fixtures; Core font admission, shaping and verification remain pending.
Only official, version-pinned upstream downloads were used. No native font renderer,
product parser, build, test, output check or performance measurement ran.

- `AMSerif-Regular.ttf` derives from Adobe Source Serif 4 tag `4.005R`,
  [`TTF/SourceSerif4-Regular.ttf`](https://raw.githubusercontent.com/adobe-fonts/source-serif/4.005R/TTF/SourceSerif4-Regular.ttf).
  The original has 261868 bytes. The derivative has 261824 bytes. The original
  complete notice is [`SourceSerif4-OFL.txt`](SourceSerif4-OFL.txt), downloaded from
  [the tag's LICENSE.md](https://raw.githubusercontent.com/adobe-fonts/source-serif/4.005R/LICENSE.md).
  Copyright 2014–2023 Adobe; Reserved Font Name “Source”; retain the full notice.
- `Amiri-Regular.ttf` is the unchanged 612944-byte official
  [Amiri tag `1.003`, `fonts/Amiri-Regular.ttf`](https://raw.githubusercontent.com/aliftype/amiri/1.003/fonts/Amiri-Regular.ttf).
  [`Amiri-OFL.txt`](Amiri-OFL.txt) retains the entire
  [upstream notice](https://raw.githubusercontent.com/aliftype/amiri/1.003/OFL.txt):
  Copyright 2010–2022 The Amiri Project Authors. No reserved-name declaration appears
  in that notice. Do not replace or abbreviate either upstream license file.

The Source Serif derivative changes structured `name` identities for the RFN-safe
family `AMSerif`, subfamily `Regular`, full name `AMSerif Regular`, PostScript name
`AMSerif-Regular` and unique ID `4.005;AM;AMSerif-Regular`. Applicable typographic,
compatible-full, WWS and variation-prefix identity records use the same identities;
copyright, trademark, license and other notice records remain intact.
The original format-0 name table is rebuilt, preserving platform/encoding/language
records while replacing identity string storage. No binary blind string replacement
was used. The exact eight-byte DSIG payload (version 1, zero signatures, zero flags)
and its directory entry are removed under the fixture-only Architect exception.
Remaining table payloads are unchanged except `name` and `head.checkSumAdjustment`.
The SFNT table directory is rebuilt with sorted tags, recalculated offsets, padded
table placement, table checksums and whole-font `head.checkSumAdjustment`.
These are required font-format fields, not a workflow hash manifest. Production
registration has no permission to strip DSIG or rename rejected fonts.

Architect source metadata for the originals: 1464/6710 glyphs, UPEM 1000,
OS/2 versions 3/4, fsType 0 and GSUB/GPOS version 1.0, respectively. This describes
source candidates and does not prove admission, coverage, embedding eligibility,
shaping output or rendering. Full and eligible Subset recipes share these exact
two resources; no per-preset payload duplicates or runtime downloads are used.
