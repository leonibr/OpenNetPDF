# Fixed ASCII sample inputs

These four embedded copies are byte-identical to the accepted independently authored
`tests/fixtures/I07` inputs and retain their original names. `AsciiSampleInputs` checks
each exact length/SHA before use; no request selects a resource or supplies PDF bytes.
Original provenance and author scripts remain in the test fixture directory.

| Input | PDF bytes | Encoded / decoded stage lengths | SHA256 |
|---|---:|---|---|
| asciihex-square.pdf | 529 | 73→36 | 68A8647E087E064033CFEAA87FA76397908D305EDAC9F30341B2B66A2DC5E5AA |
| ascii85-square.pdf | 502 | 47→36 | BAC83A86C29751AF761281402A7FB5C044B5B09BC6479BC116B5BB6C1456A19F |
| chain-hex-flate-square.pdf | 566 | 95→47→36 | E2EE0E26BE71CF8A3608553C5B3EC8CFF6083F277A5CBC9BD1AE695B0BEF8C73 |
| chain-hex-hex-square.pdf | 622 | 147→73→36 | 236CB53C588A02F65B3338D4171CCE21DDEDE55C32C19412315EBDAFBF15CB23 |

Every final literal is `10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n`, SHA256
A9603AE08BCEAD2BAD237DCC9F32BF6C8670BB048BB739D7A0206FEF0A9F18CF,
on one100×100 page. Licensed public PdfPig positive decode/path assertions and public
Core six-versus-five operator limits establish byte/drawing sensitivity. Double-Hex's
36-byte stage cap refuses its73-byte upstream output; this is not a final-output overflow.
The existing approved offline square PNG is reused with that literal/geometry tie;
there is no new native rendering or request-time renderer.
