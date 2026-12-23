"""Additive search literals and complete wrapper/provenance binding verification."""
import hashlib
import json
import re
from pathlib import Path

here=Path(__file__).resolve().parent
root=here.parents[2]
sha=lambda b:hashlib.sha256(b).hexdigest().upper()
manifests=[here/'literal-pdfs.json',here/'additional-literal-pdfs.json']
rows=[]; checks=0; search=[]
font=(root/'tests/fixtures/I11/ABeeZee-Regular.ttf').read_bytes()
for manifest in manifests:
    data=json.loads(manifest.read_bytes())
    for fixture in data['fixtures']:
        path=here/fixture['file'];pdf=path.read_bytes()
        assert len(pdf)==fixture['bytes'] and sha(pdf)==fixture['sha256'];checks+=2
        start=int(re.search(rb'startxref\n(\d+)\n%%EOF\n$',pdf).group(1))
        xref=pdf[start:];header=re.match(rb'xref\n0 (\d+)\n',xref);assert header
        count=int(header.group(1));entries=xref[header.end():].splitlines()[:count]
        offsets=[int(e[:10]) for e in entries[1:]]
        bodies={}
        for number,offset in enumerate(offsets,1):
            prefix=f'{number} 0 obj\n'.encode();assert pdf[offset:].startswith(prefix);checks+=1
            end=offsets[number] if number<len(offsets) else start
            body=pdf[offset+len(prefix):end];assert body.endswith(b'\nendobj\n');body=body[:-8]
            if b'\nstream\n' in body:
                dictionary,payload=body.split(b'\nstream\n',1)
                length=int(re.search(rb'/Length (\d+)',dictionary).group(1))
                assert payload[length:]==b'\nendstream';checks+=1
                bodies[number]=payload[:length]
        assert bodies[8]==font;checks+=1
        glyphs=fixture['expectedGlyphs']
        units=fixture['expectedText'].encode('utf-16-be')
        entries=[]
        for query in ('A','AB','ABA','BA','fi','\U0001f600','é','X','H'):
            needle=query.encode('utf-16-be');matches=[]
            for at in range(0,len(units)-len(needle)+1,2):
                if units[at:at+len(needle)]!=needle:continue
                begin=at//2;length=len(needle)//2
                indices=[i for i,g in enumerate(glyphs) if g['utf16Start']<begin+length and g['utf16Start']+g['utf16Length']>begin]
                matches.append({'utf16Start':begin,'utf16Length':length,'glyphIndices':indices,'metricQuads':[glyphs[i]['metricQuad'] for i in indices]})
            entries.append({'query':query,'matches':matches})
        search.append({'file':fixture['file'],'pdfSha256':fixture['sha256'],'queries':entries})
        rows.append({'file':fixture['file'],'objectCount':count-1,'xrefOffset':start,'fontExact':True,'streamObjects':sorted(bodies)})
search_path=here/'search-associations.json';assert not search_path.exists()
search_path.write_text(json.dumps({'method':'Ordinal overlapping UTF16-code-unit literal matching, no inferred spaces; whole contributing glyph metric quads retained even when a match occupies part of a one-to-many mapping','manifests':[{'file':p.name,'sha256':sha(p.read_bytes())} for p in manifests],'fixtures':search},indent=2)+'\n',encoding='utf-8')
bindings=[]
paths=list(here.iterdir())+[root/'docs/architecture/decisions/I12-operative-candidate.md',root/'docs/implementation/evidence/I12-preimplementation-gate-verdict.md',root/'tests/fixtures/I11/font-literals.json',root/'tests/fixtures/I11/ABeeZee-Regular.ttf']
paths+=list((root/'tests/PdfLibrary.Core.Tests/bin/Release/net10.0').glob('UglyToad.PdfPig*.dll'))
for path in sorted(paths):
    if path.is_file():bindings.append({'path':path.relative_to(root).as_posix(),'bytes':path.stat().st_size,'sha256':sha(path.read_bytes())})
target=here/'fixture-package-proof.json';assert not target.exists()
target.write_text(json.dumps({'scope':'Additive literal kickoff preparation: no I12 activation or Core implementation/PASS','bindings':bindings,'wrapperChecks':checks,'wrappers':rows,'oracleLimits':['Identity-H Tw disagreement retained','Omitted nested Form resources root-page fallback disagreement retained','Descriptor metric quads independently worked; ink oracle is not equivalent'],'futureProductTdd':'Public behavior, malformed/unsupported taxonomy, budgets, lifetime, cycles and source failures remain unimplemented and untested'},indent=2)+'\n',encoding='utf-8')
print(json.dumps({'proofSha256':sha(target.read_bytes()),'bindings':len(bindings),'wrapperChecks':checks,'wrappers':len(rows),'searchSha256':sha(search_path.read_bytes())}))
