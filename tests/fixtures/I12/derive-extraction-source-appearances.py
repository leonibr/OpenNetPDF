"""Independent literal stream appearances plus source-qualified output/search charges."""
from pathlib import Path
import hashlib
import json
import re

here=Path(__file__).resolve().parent
root=here.parents[2]
sha=lambda data:hashlib.sha256(data).hexdigest().upper()
manifest_path=here/'extraction-measurement-profiles-v2.json'
manifest=json.loads(manifest_path.read_bytes())
buffer=lambda n,s:(64+n*s+7)&~7
rows=[]
for row in manifest['profiles']:
    data=(root/row['input']).read_bytes()
    xref=int(re.search(rb'startxref\n(\d+)\n%%EOF\n$',data).group(1))
    lines=data[xref:].splitlines();count=int(lines[1].split()[1])
    offsets=[int(r[:10])for r in lines[3:3+count-1]]
    streams=[];decoded_total=0
    repeats=128 if row['profile']=='form-repeated' else 2 if row['profile']=='form-short' else 0
    for number,(a,b) in enumerate(zip(offsets,offsets[1:]+[xref]),1):
        obj=data[a:b];marker=obj.find(b'\nstream\n')
        if marker<0:continue
        header=obj[:marker]
        assert b'/Filter' not in header, 'These fixed literals are plain; do not substitute C for decoded U on filtered data.'
        length=int(re.search(rb'/Length\s+(\d+)',header).group(1))
        body_at=a+marker+8;body=data[body_at:body_at+length]
        assert data[body_at+length:].startswith(b'\nendstream\nendobj\n')
        role='page' if number==4 else 'Form' if number in (11,12) else 'CMap' if number in (10,14) else 'embeddedFont' if number==8 else 'CIDToGIDMap'
        if role=='page':open_weight=1;extract_weight=1
        elif role=='Form':open_weight=repeats;extract_weight=repeats
        elif role=='CMap':open_weight=0;extract_weight=(repeats if repeats else 1)
        else:open_weight=0;extract_weight=0
        workflow_weight=open_weight+2*extract_weight
        decoded_total += length*workflow_weight
        streams.append(dict(object=number,role=role,encodedBytes=length,decodedBytes=length,bodySha256=sha(body),
            plainNoPredictor=True,openAppearances=open_weight,perExtractionAppearances=extract_weight,
            workflowAppearances=workflow_weight,workflowDecodedDeclaration=length*workflow_weight))
    n=row['expectedGlyphs'];u=row['expectedUtf16Units'];m=row['expectedMatches'];q=len(row['query'])
    glyph_cap=4;glyph_growth=[]
    while True:
        glyph_growth.append(dict(capacity=glyph_cap,admittedBytes=64+256*glyph_cap))
        if glyph_cap>=n:break
        glyph_cap*=2
    char_cap=16;char_growth=[]
    while True:
        char_growth.append(dict(capacity=char_cap,admittedBytes=buffer(char_cap,2)))
        if char_cap>=u:break
        char_cap*=2
    final_copy=256+256*n+128+2*u
    search=256+buffer(q,4)+buffer(n,4)+buffer(m,128)
    rows.append(dict(profile=row['profile'],inputSha256=row['inputSha256'],streams=streams,
        workflowDecodedLifetimeDeclaration=decoded_total,
        sourceQualifiedCharges=dict(glyphGrowth=glyph_growth,textGrowth=char_growth,
            allGrowthAdmissions=sum(g['admittedBytes'] for g in glyph_growth+char_growth),
            finalDetachedCopyAdmissionPerResult=final_copy,twoCallerRetainedResultModel=2*final_copy,
            searchAdmission=search,searchParts=dict(fixed=256,prefix=buffer(q,4),contributingGlyphIndices=buffer(n,4),matchesAndViews=buffer(m,128))),
        callerInputCapacity=row['callerInputCapacity']))
paths=['src/PdfLibrary.Core/PdfDocument.cs','src/PdfLibrary.Core/ReaderBudget.cs','src/PdfLibrary.Core/BlankPageParser.cs',
       'src/PdfLibrary.Core/TextExtractionParser.cs','src/PdfLibrary.Core/TextContentExtraction.cs',
       'src/PdfLibrary.Core/TextFormTraversal.cs','src/PdfLibrary.Core/TextFontParser.cs',
       'src/PdfLibrary.Core/VectorContentParser.cs','src/PdfLibrary.Core/ConcatenatedTextContent.cs','src/PdfLibrary.Core/TextSearch.cs']
record=dict(scope='Source-qualified decode appearances and output/search admission components; not full parser storage peak or private counters',
    manifestSha256=sha(manifest_path.read_bytes()),authorSha256=sha(Path(__file__).read_bytes()),
    method='Literal xref and owned stream framing derive C/U. Open traverses page/Form content but Show skips font maps when extractCurrentPage=false. Each extraction reparses page and Forms; each Tf invalidates lazy font and each first Show reparses its CMap. No unused FontFile2 or CIDToGIDMap body decode is attributed.',
    qualifications=['All fixture streams plain, predictor P/R not invented. Lifetime declarations include Open and both extractions.',
                    'Growth admissions conservatively remain charged until operation restoration, not physical retained heap.',
                    'Final detached model is source budget, not runtime object size. Two caller-owned results are outside restored document transient accounting.',
                    'Search preserves detached glyph sharing; no per-match quad copy. All these glyphs have nonempty one-unit Unicode.',
                    'Full index/parser/syntax/resource/frame/lease/native phase storage and work-loop witness remains outstanding; sums here are components, not whole-operation peaks.'],
    bindings=[dict(path=p,bytes=(root/p).stat().st_size,sha256=sha((root/p).read_bytes())) for p in paths],profiles=rows)
out=here/'extraction-source-appearance-witness.json';assert not out.exists()
out.write_text(json.dumps(record,indent=2)+'\n',encoding='utf-8')
print(json.dumps(dict(witnessSha256=sha(out.read_bytes()),sourceBindings=len(paths),profiles=[dict(profile=r['profile'],decodedLifetimeDeclaration=r['workflowDecodedLifetimeDeclaration'],detachedCopy=r['sourceQualifiedCharges']['finalDetachedCopyAdmissionPerResult'],searchAdmission=r['sourceQualifiedCharges']['searchAdmission'])for r in rows])))
