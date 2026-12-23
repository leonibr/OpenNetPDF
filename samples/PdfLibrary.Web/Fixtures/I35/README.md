# Original navigation teaching sources

These files were authored specifically for the shared web sample by the local
`generate.py` script. No external PDF corpus, copied specification pages, fonts,
images or third-party fixture license is embedded. This factual origin note does
not select the library's distribution license.

The generator only writes original PDF grammar, stream lengths and cross-reference
offsets. It does not execute this library, parse its output, render a page or run
verification. Assets are fixed, small and embedded under `sample-navigation/`;
the web consumer never reads a caller-provided filename.

- `destinations-native.pdf`: two pages, a legacy destination dictionary with an
  inner `/D` destination, a UTF-16BE name-tree key `章/東京`, one `/Dest` link and
  one `/A /GoTo` string reference.
- `links-native-style.pdf`: a direct GoTo and inert HTTPS URI, native borders,
  red color, `/H /P` highlight, and a resource-free normal appearance Form drawing
  a red rectangular outline. The original first rectangle is `[20,40,120,80]`,
  with native QuadPoints `[20,40,120,40,120,80,20,80]`. The scaled consumer's
  independent expected QuadPoints are `[40,20,240,20,240,40,40,40]`.
  The semantic API does not expose the AP/border bytes; future native output and
  render checks are necessary to establish their preservation.
- `destination-missing.pdf`: the explicit target resolves to the catalog rather
  than an actual page. The reference is deliberately present in the xref so that
  the failure concerns navigation target type, not a missing source object.
- `destination-duplicate.pdf`: duplicate actual legacy `/dup` keys.
- `labels-missing-zero.pdf`, `labels-unsorted.pdf`: invalid page-label number-tree
  entry order/initial range.
- `outline-cycle.pdf`: self-linked outline siblings; `outline-javascript.pdf`:
  an otherwise simple outline with a forbidden JavaScript action. That action is
  data for refusal only and must never execute.
- `link-rectangle.pdf`: a zero-area rectangle; `link-launch.pdf`: an unsupported
  Launch action; `link-next.pdf`: an otherwise allowed URI action with a forbidden
  additional chained action. No command, file or browser is opened by these demos.

Authoring references: ISO 32000-1:2008, 7.9.6/7.9.7, 12.3.2 (Table151),
12.3.3 (Tables152–153), 12.4.2 (Table159), 12.5.6.5 (Table173), 12.6.4.2,
12.6.4.7 (Table206). Relevant primary pages were read from the existing cached
standard; no product or fixture output was checked. All executable, native output,
visual, interoperability, security and performance verification remains deferred.
