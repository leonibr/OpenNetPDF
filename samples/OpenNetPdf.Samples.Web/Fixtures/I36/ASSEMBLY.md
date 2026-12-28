# Original attachment assembly fixtures

`create-assembly-fixtures.py` authors two PDF 1.7 files with one original text
payload and an empty collection schema. It generates byte offsets directly and
does not parse, render or verify library output. No third-party material is used.

- `assembly-initial-unresolved.pdf`: Collection.D references object 99, which has
  no body. Source collection inspection uses container fallback; explicit
  cross-document collection import must refuse the unrelocatable reference.
- `assembly-initial-activation.pdf`: Collection.D is `local` encoded as the exact
  UTF-16BE BOM string `<FEFF006C006F00630061006C>`, absent from the source tree.
  The demo destination's authored key uses that same raw encoding.
  Retaining the hint would activate an initial selection that was inert in the
  source, so explicit collection import must refuse it.

These are fixed UnsupportedFeature/PDF-023 import controls, not evidence that the
reader, importer, transaction handling or diagnostics have passed verification.
