"""Approved fixed internal fixture construction, never arbitrary PDF processing.

Invoke in a parent process with a 30-second timeout. Requires existing pypdf6.10.0;
does not install it. Output above 64KiB is refused. Distribution license undecided.
"""
from io import BytesIO
from pathlib import Path
from pypdf import PdfWriter
import pypdf
import hashlib

assert pypdf.__version__ == "6.10.0"
writer = PdfWriter()
writer.pdf_header = "%PDF-1.7"
writer.add_blank_page(width=612, height=792)
writer.metadata = None
writer.encrypt(user_password="fixture-user", owner_password="fixture-owner", algorithm="RC4-128")
output = BytesIO()
writer.write(output)
data = output.getvalue()
if len(data) > 64 * 1024:
    raise RuntimeError("Approved fixture output bound exceeded")
Path(__file__).with_name("encrypted-rc4.pdf").write_bytes(data)
print("bytes", len(data), "sha256", hashlib.sha256(data).hexdigest().upper())
