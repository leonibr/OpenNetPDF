# Original JBIG2 arithmetic, symbol/text and halftone inputs

These small fixed inputs are authored for this repository by Ashley Marques's
project. They are original bitmap designs and original offline encoder code;
there is no imported image corpus, third-party implementation, native runtime
codec or copied standards example. This note does not select the library's
distribution license. `generate.py` authors the assets offline using only Python's
standard library. The Web application loads embedded bytes, never this script.

Grammar comes from ITU-T T.88 (2000): clauses 6.2/6.3 generic/refinement,
6.4/6.5 symbol/text, 6.6/6.7 halftone/pattern, 7.2 segment headers, Annex A integer
coding, Annex B standard Huffman tables, Annex C Gray bitplanes and Annex E
arithmetic **encoding**. The primary text used is
[ITU's T.88 recommendation](https://www.itu.int/rec/T-REC-T.88-200002-I/en).
The encoder implements the Annex E encoder flowcharts, not the product decoder.
Its normative probability constants are Table E.1. Context permutations are
fixed, as permitted by 6.2.5.7 and 6.3.5.6. Every payload has known finite length;
PDF embedding excludes file headers, end-of-page and end-of-file segments under
ISO 32000-1 7.4.7. Arithmetic blocks end with Annex E's FF AC termination marker.

All source bitmap literals below use **1 = black, 0 = white**. The public canonical
Gray1 sample output uses the opposite sample values: white1/black0. The literals
are independent design expectations, not captured output or claims of a passing
decode. Raw Web downloads contain unpacked sample bytes, not these packed bits,
a PNG, a page render or a color-managed raster.

| Assets | Authored content and exercised grammar |
| --- | --- |
| `generic-template-0.bin` … `generic-template-3.bin` | Same 8×4 source below, arithmetic generic templates0–3, nominal adaptive pixels and lossless immediate region. |
| `refinement-template-0.bin`, `refinement-template-1.bin` | 3×3 cross intermediate generic region, retained and consumed by lossless immediate refinement; the refined result is the diagonal cross below. Template0 uses both nominal adaptive points; template1 has fixed context. Region composition is REPLACE with the required page flags. |
| `text-arithmetic-globals.bin`, `text-arithmetic.bin` | Global dictionary containing the two 3×3 symbols below, arithmetic integer dimensions/export runs and generic template3; arithmetic text places symbol IDs0,1,0 at x=0,4,8, y=0 on an 11×3 page. |
| `text-huffman-globals.bin`, `text-huffman.bin` | Same two global symbols and placement; standard Huffman tables A/B/D/F/H/K, an original raw collective bitmap, symbol-code-length run table and canonical one-bit IDs. No MMR is substituted for symbol/text coding. |
| `text-retained-globals.bin`, `text-retained.bin` | First global dictionary exports the cross and retains generic contexts; a second refers to it, restores those contexts to encode the diagonal cross, exports both symbols and retains contexts. Text refers to the second dictionary and paints the same 11×3 design. |
| `halftone-grid.bin` | Four arithmetic-coded 2×2 patterns, arithmetic template3 two-bit Gray-coded grid, shared bitplane context history; 4×2 axis-aligned grid paints an 8×4 design below. |
| `halftone-skip.bin` | Same design with a 6×2 grid and x-origin−2 pixels: first and last grid columns lie entirely outside the region and are omitted by HENABLESKIP. Visible columns paint the same design. |

Generic source (8×4):

```text
10011001
01100110
11110000
00001111
```

Symbol0 / refinement reference (3×3):

```text
010
111
010
```

Symbol1 / refinement result (3×3):

```text
101
010
101
```

Text page (11×3), with one white pixel between symbols:

```text
01001010010
11100100111
01001010010
```

Patterns in increasing index: `00/00`, `10/00`, `10/01`, `11/11`. Grid indices:
`0,1,2,3` then `3,2,1,0`; origin(0,0), step(2,0), OR composition. Halftone
page (8×4):

```text
00101011
00000111
11101000
11010000
```

Selected Web resources use the `sample-jbig2/` logical prefix, with separate page
and globals streams passed to AddJbig2/AddJbig2Async. The shared consumer performs
registration, raw sample decoding, native encoded save, source reading/copying,
source closure and rewritten reopen. Fixture preparation does not itself prove
those operations work.

Deferred observables include exact source-design pixels, both public I/O paths,
FF AC termination, all template/context and integer boundaries, symbol retention,
shared globals and copied object identity, clipped/skip/bitplane behavior,
ownership, cancellation, resource limits and eventual interoperability/rendering.
No product decoder, test, build, browser, render, output-validation command or
benchmark was executed while authoring these inputs. These are representative
tiny examples, not full JBIG2 conformance or broad corpus evidence.
