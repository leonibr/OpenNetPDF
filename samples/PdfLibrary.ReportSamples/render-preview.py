#!/usr/bin/env python3
"""Validate the generated reports and render a contact sheet and page previews."""

import argparse
from pathlib import Path

import pymupdf

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("report_directory", type=Path)
args = parser.parse_args()
report_directory = args.report_directory
names = ["the-grid-at-dusk.pdf", "how-a-leaf-learns-summer.pdf"]

with pymupdf.open() as preview:
    canvas = preview.new_page(width=1230, height=1070)
    for row, name in enumerate(names):
        document = pymupdf.open(report_directory / name)
        assert len(document) == 3, name
        fonts = set()
        photos = 0
        for index, page in enumerate(document):
            assert "FICTIONAL" in page.get_text().upper(), (name, index, "missing watermark")
            watermarks = [trace for trace in page.get_texttrace() if trace.get("opacity", 1) < 0.8
                          and "FICTIONAL" in "".join(chr(ch[0]) for ch in trace["chars"])]
            assert watermarks, (name, index, "missing translucent watermark")
            spans = [s for block in page.get_text("dict", flags=pymupdf.TEXTFLAGS_TEXT)["blocks"]
                     for line in block["lines"] for s in line["spans"]]
            assert spans
            fonts.update(s["font"] for s in spans)
            photos += len(page.get_images())
            outside = [(s["text"], s["bbox"]) for s in spans if pymupdf.Rect(s["bbox"]) not in page.rect]
            assert not outside, (name, index, outside)
            page_preview = report_directory / f"{Path(name).stem}-page-{index + 1}.png"
            page.get_pixmap(matrix=pymupdf.Matrix(1.3, 1.3)).save(page_preview)
            x = 18 + index * 408
            y = 12 + row * 530
            canvas.show_pdf_page(pymupdf.Rect(x, y, x + 380, y + 500), document, index)
        assert len(fonts) >= 3, (name, fonts)
        assert photos >= 2, (name, photos)
        print(f"{name}: {len(document)} pages, {len(fonts)} font faces, {photos} photo placements")
        document.close()
    canvas.get_pixmap().save(report_directory / "redesign-preview.png")
