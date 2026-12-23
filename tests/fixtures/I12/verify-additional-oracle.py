"""Compare pinned literal expectations with independent public oracle observations."""
import hashlib
import json
from pathlib import Path

here = Path(__file__).resolve().parent
sha = lambda p: hashlib.sha256(p.read_bytes()).hexdigest().upper()
manifest_path = here / 'additional-literal-pdfs.json'
oracle_path = here / 'additional-oracle-observations.json'
manifest = json.loads(manifest_path.read_bytes())
oracle = json.loads(oracle_path.read_bytes())
assert oracle['manifestSha256'] == sha(manifest_path)
results = []
for expected, actual in zip(manifest['fixtures'], oracle['observations'], strict=True):
    assert expected['file'] == actual['file']
    assert sha(here / expected['file']) == expected['sha256'] == actual['inputSha256']
    letters = actual.get('letters', [])
    differences = []
    if len(letters) != len(expected['expectedGlyphs']):
        differences.append({'kind': 'GlyphCount', 'expected': len(expected['expectedGlyphs']), 'actual': len(letters)})
    spans = []
    start = 0
    for index, (glyph, letter) in enumerate(zip(expected['expectedGlyphs'], letters)):
        units = len(letter['value'].encode('utf-16-be')) // 2
        spans.append({'glyphIndex': index, 'utf16Start': start, 'utf16Length': units})
        if letter['value'] != glyph['unicode'] or start != glyph['utf16Start'] or units != glyph['utf16Length']:
            differences.append({'kind': 'UnicodeSpan', 'glyphIndex': index, 'expected': glyph, 'actualSpan': spans[-1], 'actualUnicode': letter['value']})
        start += units
        if any(abs(a-b) > 1e-8 for a,b in zip(glyph['baseline'], letter['startBaseline'])):
            differences.append({'kind': 'StartBaseline', 'glyphIndex': index, 'expected': glyph['baseline'], 'actual': letter['startBaseline']})
    results.append({'file': expected['file'], 'textMatch': actual['exactTextMatch'], 'glyphCount': len(letters), 'actualUtf16Spans': spans, 'differences': differences,
        'metricQuadStatus': 'Primary-rule Decimal worked literal only; PdfPig ink rectangle is not an equivalent metric-quad oracle'})
receipt = {'scope': 'Literal/oracle comparison; no I12 implementation or full fixture gate acceptance',
    'bindings': [{'path': p.name, 'sha256': sha(p)} for p in (manifest_path, oracle_path, Path(__file__))],
    'tolerance': 1e-8, 'results': results,
    'knownOracleDifference': 'PdfPig uses nearest-invoker Form resources: actualXXXX versus contractXAXA using root-page fallback for omitted Inner resources. Literal remains unchanged.',
    'unproved': ['Independent descriptor-metric quadrilateral oracle', 'External oracle agreement for corrected root-page Form fallback', 'Product GetPageText and Search behavior; I12 is inactive']}
target = here / 'additional-oracle-comparison.json'
assert not target.exists()
target.write_text(json.dumps(receipt, indent=2, ensure_ascii=True)+'\n', encoding='utf-8')
print(json.dumps({'receiptSha256': sha(target), 'fixtures': len(results), 'exactTexts': sum(r['textMatch'] for r in results), 'baselineOrSpanDifferences': sum(len(r['differences']) for r in results)}))
