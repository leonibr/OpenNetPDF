"""Current source locator for phase accounting; no private counter or peak assertion."""
from pathlib import Path
import hashlib
import json
import re

root=Path(__file__).resolve().parents[3]
sha=lambda b:hashlib.sha256(b).hexdigest().upper()
bindings=[];sites=[]
for path in sorted((root/'src/PdfLibrary.Core').glob('*.cs')):
    data=path.read_bytes();relative=path.relative_to(root).as_posix()
    bindings.append(dict(path=relative,bytes=len(data),sha256=sha(data)))
    for number,line in enumerate(data.decode('utf-8-sig').splitlines(),1):
        if re.search(r'\b(?:budget|Budget)\.(?:Storage|ReleaseStorage|RestoreStorage|ReleaseParsingStorage|Work|Check)\(',line):
            sites.append(dict(path=relative,line=number,expression=line.strip()))
records=['docs/implementation/evidence/I12-extraction-phase-accounting.md',
         'tests/fixtures/I12/extraction-source-appearance-witness.json',
         'tests/fixtures/I12/extraction-measurement-profiles-v2.json',
         'tests/fixtures/I12/extraction-measurement-digest-verification-v2.json',
         'tests/fixtures/I12/extraction-measurement-admission.json']
for relative in records:
    data=(root/relative).read_bytes();bindings.append(dict(path=relative,bytes=len(data),sha256=sha(data)))
record=dict(scope='Full phase-category source pin/charge locator plus independent recipe components; not exact executed-site/private-counter/physical-peak proof',
    producerSha256=sha(Path(__file__).read_bytes()),bindings=bindings,chargeSites=sites,
    qualification='Syntax/cache/index resource counts are input-dependent and conservatively admitted by current source. No fabricated single aggregate peak is substituted for actual public admission. Preserve caller/Core/tool/native/heap distinctions in phase ledger.')
target=root/'tests/fixtures/I12/extraction-phase-source-witness.json';assert not target.exists()
target.write_text(json.dumps(record,indent=2)+'\n',encoding='utf-8')
print(json.dumps(dict(bindings=len(bindings),chargeSites=len(sites),witnessSha256=sha(target.read_bytes()),ledgerSha256=sha((root/records[0]).read_bytes()))))
