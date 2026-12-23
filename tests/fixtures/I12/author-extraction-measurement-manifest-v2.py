"""Pin current preparation inputs/source/runtime; no collector or benchmark invocation."""
from pathlib import Path
import hashlib
import json

here=Path(__file__).resolve().parent
root=here.parents[2]
sha=lambda b:hashlib.sha256(b).hexdigest().upper()
proof_path=here/'extraction-measurement-domain-proof-v2.json'
proof=json.loads(proof_path.read_bytes())
defaults_path=here/'extraction-measurement-runtime-defaults.json'
defaults=json.loads(defaults_path.read_bytes())
admission_path=here/'extraction-measurement-admission.json'
admission=json.loads(admission_path.read_bytes())
profiles=[]
for r in proof['profiles']:
    observed=next(p for p in admission['profiles'] if p['profile']==r['profile'])
    assert observed['inputSha256']==r['inputSha256'] and observed['inputBytes']==r['inputBytes']
    assert observed['glyphs']==len(r['expectedGlyphs']) and observed['matches']==len(r['expectedMatches'])
    profiles.append(dict(profile=r['profile'],representation=('Type0IdentityH' if r['profile'].startswith('identity') else 'SimpleTrueType'),
        input='tests/fixtures/I12/'+r['file'],inputBytes=r['inputBytes'],inputSha256=r['inputSha256'],
        fontSha256='2901C8DF256648CC2BB2E3AFB381CB8D28E65ED3DBE11DE20695AE4D5FFDEDA9',
        pageIndex=0,box=[0,0,612,792],expectedTextUtf8Sha256=r['expectedTextUtf8Sha256'],
        expectedUtf16Units=r['expectedUtf16Units'],expectedGlyphs=len(r['expectedGlyphs']),
        query=r['query'],queryUtf8Sha256=r['queryUtf8Sha256'],expectedMatches=len(r['expectedMatches']),
        expectedGlyphDigest=r['expectedGlyphDigest'],expectedMatchDigest=r['expectedMatchDigest'],
        openOptions=defaults['open'],extractionOptions=defaults['extraction'],searchOptions=defaults['search'],
        callerInputCapacity=r['inputBytes'],proofSha256=sha(proof_path.read_bytes()),
        traversal=dict(extractionsPerWorkflow=2,formInvocationsPerExtraction=(256 if r['profile']=='form-repeated' else 4 if r['profile']=='form-short' else 0),
                       qualification='Source/fixture declarations, not private observed counters; decoded byte appearance witness pending')))
paths=set()
for folder in ('src/PdfLibrary.Core','tools/PdfLibrary.Measurements'):
    paths.update((root/folder).glob('*.cs'))
    paths.update((root/folder).glob('*.csproj'))
for relative in ('Directory.Build.props','Directory.Build.targets','Directory.Packages.props','global.json',
    'src/PdfLibrary.Core/bin/Release/net10.0/PdfLibrary.Core.dll',
    'tools/PdfLibrary.Measurements/bin/Release/net10.0/PdfLibrary.Measurements.dll',
    'docs/architecture/decisions/I12-measurement-and-accounting-contract.md',
    'docs/architecture/decisions/I12-operative-binding-and-dispatch.md',
    'tests/fixtures/I12/combined-package-identity.json','tests/fixtures/I12/OFL.txt',
    'tests/fixtures/I12/extraction-measurement-input-proof.json','tests/fixtures/I12/author-extraction-measurement-inputs.py',
    'tests/fixtures/I12/author-extraction-measurement-domains.py', 'tests/fixtures/I12/author-extraction-measurement-domains-v2.py', 'tests/fixtures/I12/verify-extraction-measurement-digests-v2.ps1', 'tests/fixtures/I12/extraction-measurement-digest-verification-v2.json', 'tests/fixtures/I12/extraction-measurement-profiles.json','tests/fixtures/I12/prove-extraction-measurement-admission.ps1',
    'docs/implementation/evidence/I12-functional-source-identity.json',
    'docs/implementation/evidence/I12-functional-checkpoint-review.md',
    'docs/implementation/evidence/I12-legacy-cleanup-observation.json'):
    p=root/relative
    if p.exists():paths.add(p)
paths.update((root/'tests/fixtures/I12'/r['file']) for r in proof['profiles'])
paths.update((proof_path,defaults_path,admission_path,Path(__file__).resolve()))
bindings=[]
for p in sorted(paths):
    data=p.read_bytes();bindings.append(dict(path=p.relative_to(root).as_posix(),bytes=len(data),sha256=sha(data)))
record=dict(priorManifestSha256=sha((here/'extraction-measurement-profiles.json').read_bytes()),publicDigestVerificationSha256=sha((here/'extraction-measurement-digest-verification-v2.json').read_bytes()),scope='Six-profile schema8 preparation manifest; not collector certification or benchmark capture',
    profileOrder=['simple-short','identity-short','simple-long','identity-long','form-short','form-repeated'],
    canonicalEncoding=proof['encoding'],preparationHost=defaults,
    admission=dict(receiptSha256=sha(admission_path.read_bytes()),checks=admission['checks'],qualification=admission['qualification']),
    limitations=['Canonical expected digest independently derived and publicly verified by linked v2 receipt; Form stream-anchor correction is a documented preparation epoch.',
                'Entry measurements binary is current historical schema7; schema8 collector is not implemented.',
                'Preserved legacy cleanupComplete=false remains unresolved; no benchmark eligibility claim.',
                'Full per-stream decoded appearances/source accounting and independent preparation review remain pending.'],
    profiles=sorted(profiles,key=lambda p:['simple-short','identity-short','simple-long','identity-long','form-short','form-repeated'].index(p['profile'])),bindings=bindings)
out=here/'extraction-measurement-profiles-v2.json'
assert not out.exists()
out.write_text(json.dumps(record,indent=2)+'\n',encoding='utf-8')
for b in bindings:
    p=root/b['path'];assert p.stat().st_size==b['bytes'] and sha(p.read_bytes())==b['sha256']
print(json.dumps(dict(manifestSha256=sha(out.read_bytes()),bindings=len(bindings),profiles=len(profiles),sourceFiles=sum(b['path'].endswith('.cs') for b in bindings))))
