"""Independent fixed-byte malformed member-index example; no product parser."""
from pathlib import Path
import hashlib
import json

base = Path(__file__).resolve().parent
source = base/'object-measurement-object-small.pdf'
original = source.read_bytes()
assert hashlib.sha256(original).hexdigest().upper() == 'E874557C13612158676AA90953E4C52BD5A89EA964B1439DF9852084B78359DD'
start = original.index(b'stream\n', original.index(b'7 0 obj\n'))+7
assert original[start+3*7:start+4*7] == bytes([2,0,0,0,6,0,1])
malformed = bytearray(original); changed = start+3*7+6; malformed[changed] = 3
assert [i for i,(a,b) in enumerate(zip(original,malformed)) if a!=b] == [changed]
target = base/'object-index-refusal.pdf'; candidate = target.with_suffix('.pdf.tmp')
candidate.write_bytes(malformed); assert candidate.read_bytes() == malformed; candidate.replace(target)
receipt = {'scope':'Intentionally malformed required Page3 member index equals container N3; not a valid PDF oracle',
           'sourceSha256':hashlib.sha256(original).hexdigest().upper(),'bytes':len(malformed),
           'sha256':hashlib.sha256(malformed).hexdigest().upper(),'indexStart':start,'changedOffset':changed,
           'originalMemberIndex':1,'malformedMemberIndex':3,'containerId':6,'containerN':3,'requiredObjectId':3,
           'allOtherBytesUnchanged':True}
target = base/'object-index-refusal.provenance.json'; candidate = target.with_suffix('.json.tmp')
candidate.write_bytes((json.dumps(receipt,indent=2)+'\n').encode('utf-8'))
assert json.loads(candidate.read_bytes()) == receipt; candidate.replace(target)
print(json.dumps(receipt))
