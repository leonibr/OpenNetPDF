# Fixed I29 source candidates

These are full static TrueType derivative fixtures, distributed under SIL OFL 1.1.
They are source candidates, not evidence of product admission, glyph correctness,
coverage, rendering, output size, performance or release acceptance. The complete
corresponding upstream notice is adjacent to each font; preserve it on redistribution.

| Derivative file | Full source and pinned version | Source bytes / GIDs | Derivative bytes |
| --- | --- | --- | --- |
| AMJapanese-Regular.ttf | M PLUS1p Regular 1.062 | 1,758,688 / 8,676 | 1,758,724 |
| AMChinese-Regular.ttf | LXGW WenKai GB Lite Regular 1.530 | 14,191,220 / 26,057 | 14,191,328 |
| AMKorean-Regular.ttf | NanumGothic Regular 3.020 | 2,054,744 / 13,297 | 2,055,088 |

Japanese source: Google Fonts revision
`47d54ca1ebb14fd864695f1d39dc734f39017c33`,
[ofl/mplus1p/MPLUS1p-Regular.ttf](https://github.com/google/fonts/blob/47d54ca1ebb14fd864695f1d39dc734f39017c33/ofl/mplus1p/MPLUS1p-Regular.ttf).
Its complete notice is `AMJapanese-OFL.txt` (no reserved font name declared).

Korean source: the same Google Fonts revision,
[ofl/nanumgothic/NanumGothic-Regular.ttf](https://github.com/google/fonts/blob/47d54ca1ebb14fd864695f1d39dc734f39017c33/ofl/nanumgothic/NanumGothic-Regular.ttf).
Its complete notice is `AMKorean-OFL.txt`, including all Nanum/Naver reserved names.

Chinese source: official
[v1.530 release asset LXGWWenKaiGBLite-Regular.ttf](https://github.com/lxgw/LxgwWenkaiGB-Lite/releases/tag/v1.530).
Its complete notice is `AMChinese-OFL.txt`, including LXGW/Klee copyrights, all
reserved Chinese/Latin names and the additional web-font permission. That permission
is not relied on as a downloadable-PDF-subset naming exception.

The exact cached originals and notices selected by the Architect were reused from
`%TEMP%/am-i29-font-research`. No runtime acquisition or font discovery is performed.

Modifications: structured OpenType `name` records for family, subfamily, unique ID,
full name, PostScript name and corresponding typographic/WWS/compatible identities
(IDs 1/2/3/4/6/16/17/18/20/21/22 where present) use AMJapanese, AMChinese or
AMKorean, style Regular, and PostScript names AMJapanese-Regular,
AMChinese-Regular and AMKorean-Regular, in every existing language/platform record.
Unicode names are encoded as UTF-16BE. Copyright, trademark, author, license,
permission and other nonidentity records remain intact. This is structured name
editing, never a blanket binary substitution. Outlines, glyph counts, mappings and
layout tables are retained in full; these are not reduced subsets.

Nanum's source DSIG was exactly eight bytes: version 1, zero signatures, zero flags.
That empty table alone was removed under the approved fixture-only rule. The sfnt
directory, table checksums and head checkSumAdjustment were rebuilt as required
when authoring the derivatives. No populated signature was stripped. Production
DSIG/admission policy remains unchanged; this says nothing about PDF authenticity.

These modified fonts remain under OFL 1.1. The original font authors and projects
do not endorse these derivatives or this library. The font license does not select
the library's license or the license of generated documents.

Inspected original metadata: all three are static glyf/loca, 1000 units/em and
fsType 0; Japanese OS/2 is v1, Chinese/Korean v4. Chinese has static vhea/vmtx;
Korean includes legacy Mac cmap6. Generic Unicode cmap/name support, version-aware
OS/2, bounded unselected cmap14/vertical metadata and actual Unicode subsetting are
real Core prerequisites, not waived by this fixture inspection. A font filename
must not become an admission allowlist. No product parser, admission, output
validation, automated checks, renderer or benchmark ran during fixture authoring.
