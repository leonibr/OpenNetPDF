"""Required overlap and cycle classification literal supplement, no product calls."""
import hashlib,json,re
from pathlib import Path
here=Path(__file__).resolve().parent
sha=lambda b:hashlib.sha256(b).hexdigest().upper()
source=here/'author-literal-pdfs.py';ns={'__file__':str(source)}
assert sha(source.read_bytes())=='537D1CE15D402BB2A351B738004110FE2D9EC92824E47C5DE03129160E178490'
exec(compile(source.read_text().split('\nfixtures=[]')[0],str(source),'exec'),ns)
metrics=ns['ascii_metrics'];mapping={65:'A',66:'B'};widths={c:metrics[c]['advance'] for c in mapping};gids={c:metrics[c]['gid'] for c in mapping}
data,_=ns['wrapper'](b'BT /F1 10 Tf 1 0 0 1 40 700 Tm (ABA) Tj\n',mapping,widths,gids,simple=True,content_parts=b'(BA) Tj ET\n')
_,glyphs=ns['glyphs']([65,66,65,66,65],mapping,widths,simple=True)
for g in glyphs[3:]:g['sourceObject']=11
overlap=here/'simple-overlapping-search.pdf';assert not overlap.exists();overlap.write_bytes(data)
original=here/'simple-nested-repeated-form-resource-scope.pdf'
pdf=original.read_bytes();start=int(re.search(rb'startxref\n(\d+)',pdf).group(1));section=pdf[start:].splitlines();count=int(section[1].split()[1]);offsets=[int(row[:10]) for row in section[3:3+count-1]]
objects=[]
for at,end in zip(offsets,offsets[1:]+[start]):objects.append(pdf[at:end].split(b'obj\n',1)[1].rsplit(b'\nendobj\n',1)[0])
objects[11]=ns['stream'](b'/Loop Do\n','/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 200 200] /Matrix [1 0 0 1 3 4] /Resources << /XObject << /Loop 12 0 R >> >> ')
out=bytearray(b'%PDF-1.7\n%\xe2\xe3\xcf\xd3\n');offsets=[0]
for i,obj in enumerate(objects,1):offsets.append(len(out));out.extend(f'{i} 0 obj\n'.encode()+obj+b'\nendobj\n')
xref=len(out);out.extend(f'xref\n0 {len(objects)+1}\n0000000000 65535 f \n'.encode())
for at in offsets[1:]:out.extend(f'{at:010} 00000 n \n'.encode())
out.extend(f'trailer\n<< /Size {len(objects)+1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n'.encode())
cycle=here/'simple-form-active-cycle.pdf';assert not cycle.exists();cycle.write_bytes(out)
record={'scope':'Specific A674 original gate supplements; no Core execution or activation',
    'predecessorProofSha256':sha((here/'fixture-package-proof.json').read_bytes()),'generatorSha256':sha(Path(__file__).read_bytes()),
    'fixtures':[{'file':overlap.name,'bytes':len(data),'sha256':sha(data),'expectedText':'ABABA','expectedGlyphs':ns['plain'](glyphs),'searchAssociations':[{'query':'ABA','matches':[{'utf16Start':0,'utf16Length':3,'glyphIndices':[0,1,2],'metricQuads':ns['plain']([g['metricQuad'] for g in glyphs[:3]])},{'utf16Start':2,'utf16Length':3,'glyphIndices':[2,3,4],'metricQuads':ns['plain']([g['metricQuad'] for g in glyphs[2:]])}]},{'query':'XYZ','matches':[]}]},
    {'file':cycle.name,'bytes':len(out),'sha256':sha(out),'classificationMethod':'Primary governing active-path cycle rule, not external parser recovery','expectedClassification':'Reject cyclic Form traversal; do not expose partial extraction as success','activePath':[{'object':11,'generation':0},{'object':12,'generation':0},{'object':12,'generation':0}],'oracleStatus':'Not opened: negative classification is specification-derived; no malformed native oracle','fontProgram':'Unchanged accepted46016 bytes; only content/resource graph differs'}],
    'formStateLiteral':'Positive prior Outer/Inner BT local matrices do not leak to invoking text matrices; inherited page CTM and bothFormMatrices are explicit. Existing repeated sameobject11 is not cycle; this supplement only12 reentered whileactive is cycle.'}
target=here/'scope-supplement.json';assert not target.exists();target.write_text(json.dumps(record,indent=2)+'\n',encoding='utf-8')
print(json.dumps({'manifestSha256':sha(target.read_bytes()),'overlapSha256':sha(data),'cycleSha256':sha(out)}))
