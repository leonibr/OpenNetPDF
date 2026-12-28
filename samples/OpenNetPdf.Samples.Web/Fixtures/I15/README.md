# Fixed PNG input cards

Seat: Implementer. **Implemented — verification deferred.**

Ashley Marques dedicates the original pixel arrays, PNG cards, authoring script
and literal expectations in this directory to CC0 1.0:
https://creativecommons.org/publicdomain/zero/1.0/ . No upstream artwork is used.

`author_cards.py` uses only Python's standard library to author thirteen fixed
4×2, 8-bit, noninterlaced PNG assets. It was run solely to author these inputs;
no product code, image decoder, renderer or output validation was executed.
There are no workflow hashes or identity manifests. PNG CRC and zlib Adler values
are format fields created during ordinary asset authoring.

`literal-expectations.json` records the source sample order (top row first),
filter choices and literal intended normalized color/alpha values. These are
authored expectations, not validation results. `expectedAlpha: null` means no
declared alpha plane. An empty indexed tRNS intentionally has eight 255 alpha
samples; the plain indexed card omits tRNS completely. Palette transparency
omits its fourth entry, whose expected alpha is 255. Gray/RGB tRNS match full
keys. Gray-alpha and RGBA retain fractional/zero alpha and hidden color.

The five base cards cover filters 0–4; mixed-filters uses Sub then Paeth, and
split-idat uses Up then Average with empty chunks around/between fragments of
one zlib member. gray-paeth adds a one-component Paeth case. bad-crc flips one
IHDR CRC byte only and is deliberately malformed; it has no valid decoded oracle.

The same shared web app exposes `/features/PDF-014/png`, using embedded resources
named `sample-png/<filename>.png`. It never invokes the script on request and
accepts no input paths, URLs or uploads. `reuse` selects RGBA and draws four
placements over two pages; `mixed` combines RGBA, the existing licensed JPEG
and ABeeZee font. Those existing third-party resources retain their own notices.

Deferred checks include compilation, all fixture/filter/alpha expectations,
strict CRC/zlib/framing refusal, exact quota diagnoses, ownership/cancellation,
raw/Flate plane output, mask/reuse object identity, managed reader compatibility,
HTTP behavior, rendering/color interpretation and physical resource measurements.
No PDF previews, release-readiness or correctness claims are provided.
