"""Write a comparison from the JSON files produced by the three harnesses."""
import json
from pathlib import Path
from statistics import median

root = Path('artifacts/combined')
names = {'baseline':'OpenNetPDF e0adfec','strict':'OpenNetPDF strict','preview':'OpenNetPDF preview',
         'opennetpdf':'OpenNetPDF original builder','managed-file':'OpenNetPDF managed writer',
         'stream-managed':'OpenNetPDF streaming JIT','stream-aot':'OpenNetPDF streaming AOT',
         'itext-abeezee':'iText embedded ABeeZee','itext':'iText','pdfium':'PDFium / Docnet',
         'pdfsharp':'PDFsharp','pdfpig':'PdfPig','gembox':'GemBox','spire':'Spire','aspose':'Aspose'}

def row(*values):
    print('|',' | '.join(map(str,values)),'|')

def header(*titles):
    print()
    row(*titles)
    row('---',*['---:']*(len(titles)-1))

def load(path):
    return json.loads(path.read_text())

print("""# OpenNetPDF combined experiment

Linux x64 · .NET 10 Release · local SQLite and Chromium. Timings are medians on a shared machine.
Small differences can reflect scheduling. Some runs overlapped on separate CPU sets.

## Opening and creation

Warmed operations, milliseconds. Compact and vector creation have 31 samples,
image and report inputs have 7, and the large attachment has 5. The original
reader and the combined strict reader validate on open. Preview returns page
geometry with validation pending. Other libraries vary in how much work they
defer. Their timings measure the open and page-count call, with no rendering.
The vector test creates two Letter pages with 100 rectangles per page.
A dash means no applicable operation. Rejected inputs receive no score.""")
cases = ['compact','illustrated','report','large','create']
labels = ['Compact 2 pp','Images 2 pp','Report 3 pp','500 MB','Vector creation']
if (root/'read/baseline-pair.json').exists():
    cases.insert(2,'pair')
    labels.insert(2,'Report excerpt 2 pp')
for metric in ('Ms','AllocatedBytes'):
    if metric!='Ms':
        print('\n### Managed bytes per operation\n\nNative allocations are excluded. Output sizes are the final vector PDF sizes in bytes.')
    header('Engine',*labels,*(['PDF B'] if metric!='Ms' else []))
    for lib in ('baseline','strict','preview','pdfium','pdfpig','pdfsharp','itext','aspose','gembox','spire'):
        cells = []
        for case in cases:
            if case=='create' and lib in ('preview','pdfium'):
                cells.append('—')
                continue
            info = load(root/'read'/f'{lib}-{case}.json')
            if info['Error']:
                cells.append('Rejected')
                continue
            value = median(sample[metric] for sample in info['Samples'])
            cells.append(f'{value:,.3f}' if metric=='Ms' else f'{value:,.0f}')
        if metric!='Ms':
            cells.append('—' if lib in ('preview','pdfium') else f"{info['Bytes']:,}")
        row(names[lib],*cells)
print("""
## Database to browser

Each cell shows **one field / ordered rows**. The larger input has 500 rows
of two pages each. The smaller trials use one row per page. All reports have
40 records per page plus a header and numbered footer. Every valid save passes
filename, type, size, page count and ordered text checks.

The original builder and managed writer use the same AngleSharp parsing,
string layout, temporary file and HTTP copy as the peer adapters. The managed
writer embeds ABeeZee. PDFsharp, GemBox and the explicitly labeled iText run
also use ABeeZee. Other adapters use their own defaults or standard fonts.
Trial marks and font subsetting can affect output size.

Streaming uses a constrained ASCII paragraph scanner, prepared font and
direct response writes. AOT also uses a smaller host. Compare these as
end-to-end implementations. Launch includes preparation, navigation and
the download. Managed bytes cover the handler. RSS is the increase in
server resident memory sampled every 10 ms during download. Short peaks
can be missed. Browser memory is excluded.""")
for pages, peers in [(2,['gembox','aspose','spire','pdfpig','pdfsharp','itext','itext-abeezee']),
                     (4,['aspose']), (20,['spire']), (1000,['pdfpig','pdfsharp','itext','itext-abeezee'])]:
    print(f'\n### {pages:,} pages')
    samples = []
    for folder in [root/str(pages),root/f'{pages}-repeat']:
        if folder.exists():
            samples.extend(map(json.loads,(folder/'matched.jsonl').read_text().splitlines()))
    header('Engine','Valid runs','Click → save ms','Launch → save ms','Managed B','RSS growth MiB','PDF B')
    for engine in ['opennetpdf','managed-file',*peers,'stream-managed','stream-aot']:
        groups=[]
        for mode in ('single','rows'):
            valid = [s for s in samples if s['engine']==engine and s['mode']==mode and s.get('verified')]
            assert len(valid)>=3, (pages,engine,mode,len(valid))
            for item in valid:
                assert (item['pages'],item['input'])==(pages,pages*3240)
                assert item['rows']==(1 if mode=='single' else 500 if pages==1000 else pages)
            groups.append(valid[:3])
        def pair(key,scale=1,digits=2):
            return ' / '.join(f'{median(x[key] for x in group)/scale:,.{digits}f}' for group in groups)
        row(names[engine],'3 / 3',pair('elapsed'),pair('cold'),pair('allocated',1,0),
            pair('rssGrowth',2**20),pair('bytes',1,0))
    assert len({x['sha256'] for x in samples if x.get('verified') and x['engine'] in
                ('managed-file','stream-managed','stream-aot')})==1
    rejected = [x['engine']+' '+x['mode'] for x in samples if not x.get('verified')]
    if rejected:
        print('\nExcluded attempts before successful reruns — '+', '.join(rejected)+'.')
if (root/'transport.json').exists() and (root/'framework.json').exists():
    print('\n## Existing 500 MB PDF from SQLite\n\nSame BLOB and hash. Three downloads per transport. No PDF writer runs here.')
    header('Transport','Save ms','Managed B','RSS growth MiB')
    for file in ('framework','transport'):
        doc=load(root/(file+'.json'))
        trials=doc['measurements']
        assert doc['payloadBytes']==500000000 and doc['sha256']==load(root/'transport.json')['sha256']
        row(doc['readMode'],f"{median(t['elapsedMs'] for t in trials):,.2f}",
            f"{median(t['managedAllocatedBytes'] for t in trials):,.0f}",
            f"{median(t['peakRssBytes']-t['startRssBytes'] for t in trials)/2**20:.2f}")
