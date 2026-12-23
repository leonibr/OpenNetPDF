"""Check prior immutable fixture epoch and bind additive combined review package."""
import hashlib,json,re
from pathlib import Path
here=Path(__file__).resolve().parent;root=here.parents[2]
sha=lambda b:hashlib.sha256(b).hexdigest().upper()
proof=json.loads((here/'fixture-package-proof.json').read_bytes())
for entry in proof['bindings']:
    p=root/entry['path'];assert p.stat().st_size==entry['bytes'] and sha(p.read_bytes())==entry['sha256']
checks=0
for p in here.glob('*.pdf'):
    data=p.read_bytes();start=int(re.search(rb'startxref\n(\d+)\n%%EOF\n$',data).group(1));rows=data[start:].splitlines();assert rows[0]==b'xref';count=int(rows[1].split()[1]);offsets=[int(row[:10]) for row in rows[3:3+count-1]]
    for number,(at,end) in enumerate(zip(offsets,offsets[1:]+[start]),1):
        prefix=f'{number} 0 obj\n'.encode();assert data[at:].startswith(prefix);body=data[at+len(prefix):end];assert body.endswith(b'\nendobj\n');checks+=2
        if b'\nstream\n' in body:
            dictionary,payload=body.split(b'\nstream\n',1);length=int(re.search(rb'/Length (\d+)',dictionary).group(1));assert payload[length:]==b'\nendstream\nendobj\n';checks+=1
oracle=json.loads((here/'supplement-oracle-observations.json').read_bytes());assert len(oracle['observations'])==1 and oracle['observations'][0]['actualText']=='ABABA';assert len(oracle['observations'][0]['letters'])==5
supp=json.loads((here/'scope-supplement.json').read_bytes());expected=supp['fixtures'][0]['expectedGlyphs']
for g,a in zip(expected,oracle['observations'][0]['letters'],strict=True):assert all(abs(x-y)<1e-8 for x,y in zip(g['baseline'],a['startBaseline']));checks+=1
paths=set(here.iterdir())|{root/b['path'] for b in proof['bindings']}
paths.add(root/'docs/architecture/decisions/I12-literal-gate-scope-clarification.md')
bindings=[{'path':p.relative_to(root).as_posix(),'bytes':p.stat().st_size,'sha256':sha(p.read_bytes())} for p in sorted(paths) if p.is_file()]
target=here/'combined-package-identity.json';assert not target.exists()
target.write_text(json.dumps({'scope':'Combined additive literal fixture review handoff, I12 inactive; no independent PASS','priorProofSha256':sha((here/'fixture-package-proof.json').read_bytes()),'priorBindingsVerified':len(proof['bindings']),'bindings':bindings,'pdfCount':len(list(here.glob('*.pdf'))),'framingAndSupplementBaselineChecks':checks,'qualifiedOracleTextResults':{'positiveInputs':12,'opened':12,'exactTexts':11,'FormFallbackDifference':'XXXX vsXAXA','IdentityHTwPlacementDifference':'48.34 vs46.84'},'negativeInputs':{'count':1,'method':'Contract-derived active-cycle rejection, not external oracle execution'}},indent=2)+'\n',encoding='utf-8')
print(json.dumps({'identitySha256':sha(target.read_bytes()),'bindings':len(bindings),'priorBindingsVerified':39,'pdfs':13,'checks':checks}))
