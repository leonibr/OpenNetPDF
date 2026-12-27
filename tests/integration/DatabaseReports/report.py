"""Summarize browser results. Run from the repository root."""
from pathlib import Path
from statistics import median
import json
folder = Path('artifacts/database')
runs = [json.loads(line) for line in (folder/'results.jsonl').read_text().splitlines()]
print("""# Database report baseline

Cold Kestrel processes, local Chromium, SQLite, .NET 10 Release. Each input represents the same 3,240,000 ASCII HTML characters with 40,000 paragraphs. The single query reads one field. The other reads 500 fields of 6,480 characters in row order. AngleSharp builds one DOM per field. A common layout assigns 40 paragraphs per page with a header and a footer. All successful outputs contain 1,000 pages.

The first layout measurement is the time to submit page one to the writer. Ready measures time to the finished temporary file. Browser start measures the download event after clicking, including browser overhead. It approximates time to first byte. Browser total includes saving the download locally. RSS growth is measured above the idle server using 10 ms samples. Managed allocation counts cover the server request. Disk is the temporary PDF size. Browser and verification processes are excluded from server memory.

| Writer | Input | Valid runs | Layout ms | Ready ms | Browser start ms | Browser total ms | Allocated MiB | RSS growth MiB | Disk MiB |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|""")
for name in ['opennetpdf','itext','pdfsharp','pdfpig','gembox','aspose','spire']:
    for mode in ['single','rows']:
        group=[r for r in runs if r['engine']==name and r['mode']==mode]
        valid=[r for r in group if r.get('verified')]
        values=[]
        for key in ['layout','ready','downloadStart','elapsed','allocated','rssGrowth','bytes']:
            divisor=2**20 if key in ('allocated','rssGrowth','bytes') else 1
            values.append(f'{median(r[key] for r in valid)/divisor:.2f}' if valid else '—')
        print('|',name,'|',mode,'|',len(valid),'|',' | '.join(values),'|')
print("""
All figures are medians of valid runs. Fonts and compression differ by writer. The reader verifies each page's header, 40 expected records in sequence and footer using PdfPig after ignoring whitespace. An output failure has no performance score. The archived Docnet/PDFium adapter is read-only.
""")
for name in sorted({r['engine'] for r in runs if r.get('failure')}):
    for mode in ['single','rows']:
        errors = [r['failure'] for r in runs if r['engine']==name and r['mode']==mode and r.get('failure')]
        if errors:
            print('-', name, mode, errors[-1].split(' To control')[0])
