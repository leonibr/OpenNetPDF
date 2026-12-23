"""Canonical expected domains from independent literals, never product observations."""
from pathlib import Path
import hashlib
import json
import re
from decimal import Decimal, ROUND_HALF_EVEN

here = Path(__file__).resolve().parent
sha = lambda data: hashlib.sha256(data).hexdigest().upper()
base = json.loads((here/'literal-pdfs.json').read_bytes())['fixtures']
additional = json.loads((here/'additional-literal-pdfs.json').read_bytes())['fixtures']
long = json.loads((here/'extraction-measurement-input-proof.json').read_bytes())['profiles']
find = lambda rows,name: next(r for r in rows if r['file']==name)
profiles = [('simple-short',find(base,'simple-truetype-basic.pdf'),'A',[2]),
            ('identity-short',find(base,'type0-cross-byte-last-wins.pdf'),'XD',[2]),
            ('form-short',find(additional,'simple-nested-repeated-form-resource-scope.pdf'),'XA',[0,2])]
profiles += [(r['profile'],r,r['query'],r['expectedMatchStarts']) for r in long]

def source_offsets(data):
    xref = int(re.search(rb'startxref\n(\d+)\n%%EOF\n$',data).group(1))
    lines = data[xref:].splitlines()
    n = int(lines[1].split()[1])
    offsets = [int(r[:10]) for r in lines[3:3+n-1]]
    result = {}
    for number,(a,b) in enumerate(zip(offsets,offsets[1:]+[xref]),1):
        obj = data[a:b]
        marker = obj.find(b'\nstream\n')
        if marker < 0: continue
        body_at = a+marker+8
        length = int(re.search(rb'/Length\s+(\d+)',obj[:marker]).group(1))
        body = data[body_at:body_at+length]
        if b' Tj' not in body: continue
        # These closed inputs each show one literal/hex string per stream, no TJ arrays.
        token = re.search(rb'(\([^)]*\)|<[0-9A-Fa-f]+>)\s+Tj',body)
        assert token is not None
        result[number] = body_at if b'/Subtype /Form' in obj[:marker] else body_at+token.start(1)
    return result

def number(value):
    return format(Decimal(str(value)).quantize(Decimal('.000001'),rounding=ROUND_HALF_EVEN),'f')

def glyph_line(g):
    fields = [str(g[k]) for k in ('characterCode','utf16Start','utf16Length')]
    fields += [number(x) for key in ('baseline','advance') for x in g[key]]
    fields += [number(x) for corner in g['metricQuad'] for x in corner]
    fields += [str(g[k]) for k in ('renderingMode','sourceObject','sourceGeneration','sourceOffset')]
    return '|'.join(fields)+'\n'

rows = []
for profile,row,query,starts in profiles:
    data=(here/row['file']).read_bytes()
    offsets=source_offsets(data)
    glyphs=[dict(g,sourceOffset=offsets[g['sourceObject']]) for g in row['expectedGlyphs']]
    glyph_bytes=''.join(glyph_line(g) for g in glyphs).encode('ascii')
    matches=[]; match_lines=[]
    for start in starts:
        indices=[i for i,g in enumerate(glyphs) if g['utf16Start']<start+len(query) and g['utf16Start']+g['utf16Length']>start]
        quads=[glyphs[i]['metricQuad'] for i in indices]
        matches.append(dict(utf16Start=start,utf16Length=len(query),glyphIndices=indices,metricQuads=quads))
        match_lines.append('|'.join([str(start),str(len(query)),','.join(map(str,indices))]+[number(x) for q in quads for c in q for x in c])+'\n')
    rows.append(dict(profile=profile,file=row['file'],inputBytes=len(data),inputSha256=sha(data),
        expectedText=row['expectedText'],expectedTextUtf8Sha256=sha(row['expectedText'].encode('utf-8')),
        expectedUtf16Units=len(row['expectedText'].encode('utf-16-be'))//2,expectedGlyphs=glyphs,
        expectedGlyphDigest=sha(glyph_bytes),query=query,queryUtf8Sha256=sha(query.encode('utf-8')),
        expectedMatches=matches,expectedMatchDigest=sha(''.join(match_lines).encode('ascii'))))
proof=dict(scope='Primary literal canonical domains, no product-produced expected digest',
    encoding='ASCII pipe-separated lines ending LF; invariant integers; finite coordinates round half-even to six fixed decimal places. Glyph fields: code,start,length,baselineXY,advanceXY,quad BL/BR/TR/TL XY,mode,sourceObject,sourceGeneration,absolute sourceOffset (page string token or Form stream anchor). Match fields: start,length,comma-separated glyph indices,all associated metric quad XY. Text/query hashes are UTF8 without BOM or appended newline.',
    qualification='Six-place canonical digest representation does not replace exact public geometry assertions; typographic bounds, not ink. Source offsets independently read literal xref/stream/string framing.',
    priorProofSha256=sha((here/'extraction-measurement-domain-proof.json').read_bytes()),correction='Initial proof assumed string token anchors for Forms; canonical candidate permits stream anchors. Form anchors independently derived from literal framing. No product behavior change.',authorSha256=sha(Path(__file__).read_bytes()),inputs=[dict(file=p.name,sha256=sha(p.read_bytes())) for p in [here/'literal-pdfs.json',here/'additional-literal-pdfs.json',here/'extraction-measurement-input-proof.json']],profiles=rows)
out=here/'extraction-measurement-domain-proof-v2.json'
assert not out.exists()
out.write_text(json.dumps(proof,indent=2)+'\n',encoding='utf-8')
print(json.dumps(dict(proofSha256=sha(out.read_bytes()),profiles=[dict(profile=r['profile'],glyphs=len(r['expectedGlyphs']),matches=len(r['expectedMatches']),glyphDigest=r['expectedGlyphDigest'],matchDigest=r['expectedMatchDigest']) for r in rows])))
