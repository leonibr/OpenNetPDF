# I27 fixed licensed input assets

Downloaded from official upstream sources on 2026-10-18. Original standalone files
are preserved unchanged; no product admission, rendering, signature trust or hash
identity claim is made. Complete upstream notices accompany these assets.

- `SourceSans3-Regular.otf` and `SourceSans3-Bold.otf`: Adobe source-sans release
  `3.052R`, paths `OTF/SourceSans3-Regular.otf` and `OTF/SourceSans3-Bold.otf`.
  Sources: https://raw.githubusercontent.com/adobe-fonts/source-sans/3.052R/OTF/SourceSans3-Regular.otf
  and https://raw.githubusercontent.com/adobe-fonts/source-sans/3.052R/OTF/SourceSans3-Bold.otf
  Complete license: `SourceSans-LICENSE.md`, obtained from
  https://raw.githubusercontent.com/adobe-fonts/source-sans/3.052R/LICENSE.md
  Preserve copyright and Reserved Font Name Source.
- `ABeeZee-Italic.ttf`: googlefonts/abeezee commit
  `b9bd3f3522d91aca81eb668f56d40c2c62a90125`, `fonts/ttf/ABeeZee-Italic.ttf`:
  https://raw.githubusercontent.com/googlefonts/abeezee/b9bd3f3522d91aca81eb668f56d40c2c62a90125/fonts/ttf/ABeeZee-Italic.ttf
  Complete OFL notice: `ABeeZee-OFL.txt`, obtained from the same commit's `OFL.txt`.
  The Regular face reuses existing embedded resource `sample-abeezee.ttf` and its
  existing complete notice. Preserve ABeeZee copyright and Reserved Font Name.

Resource logical names requested for integration:
`sample-i27-sourcesans-regular.otf`, `sample-i27-sourcesans-bold.otf`,
`sample-i27-abeezee-italic.ttf`. Source Sans assets are334924/343596 bytes;
both have2478 glyphs and2477 long hmetrics, admitted by the Architect's standard
trailing-lsb layout policy. Metadata inspection is not product validation.

Collection fixtures are separately authored in memory, not upstream-distributed
TTC/OTC files. Modified primary names must use AMGlyph/AMTest in structured
identity records, retaining all original copyright and complete notices. Original
standalone assets must never be overwritten. `OpenTypeFontSample.Collections.cs`
authors these containers at request time with explicit absolute table offsets,
table checksums and zero padding. Structured name records and CFF Name INDEX /
FullName / FamilyName identity strings use the RFN-safe names, while copyright and
license strings remain original. Reconstructed collection faces omit DSIG only after
inspecting exact length8/version1/numSignatures0/flags0; other descriptors fail fixture preparation. The
explicit DSIG refusal control instead uses a nonzero container descriptor. Shared
presets select one byte-identical same-tag table extent across the two faces.
These are source-authored recipes, not executed product validation. Malformed
controls must not enter native renderers. OFL applies to the
font material and does not select the library's distribution license.
