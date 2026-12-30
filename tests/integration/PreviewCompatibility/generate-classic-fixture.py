"""Generate the classic-xref fixture with pypdf 7.4.2."""

import sys
from pathlib import Path

from pypdf import PdfReader, PdfWriter

here = Path(__file__).resolve().parent
source = here / "../../fixtures/I08/mupdf-embedded-truetype.pdf"
reader = PdfReader(source, strict=True)
writer = PdfWriter()
writer.pdf_header = "%PDF-1.4"
writer.add_page(reader.pages[2])
writer.add_blank_page(width=216, height=288)
writer.add_metadata({"/Title": "Preview compatibility"})
with Path(sys.argv[1]).open("wb") as stream:
    writer.write(stream)
