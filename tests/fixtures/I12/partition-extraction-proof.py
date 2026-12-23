"""Lossless per-profile proof archive; original bytes remain immutable and unarchived whole."""
from pathlib import Path
from decimal import Decimal
import hashlib
import json

here=Path(__file__).resolve().parent
original=here/'extraction-measurement-domain-proof-v2.json'
sha=lambda data:hashlib.sha256(data).hexdigest().upper()
assert sha(original.read_bytes())=='C646990298047C35DEE927D51142C53A0F12950EE9292403D46B4E7BE189A8B4'
proof=json.loads(original.read_bytes(),parse_float=Decimal)

def encode(value):
    if value is None:return 'null'
    if value is True:return 'true'
    if value is False:return 'false'
    if isinstance(value,str):return json.dumps(value,ensure_ascii=False,separators=(',',':'))
    if isinstance(value,int):return str(value)
    if isinstance(value,Decimal):
        assert value.is_finite()
        return format(value.normalize(),'f')
    if isinstance(value,list):return '['+','.join(encode(x)for x in value)+']'
    if isinstance(value,dict):return '{'+','.join(encode(k)+':'+encode(v)for k,v in value.items())+'}'
    raise TypeError(type(value))

directory=here/'extraction-proof-parts'
assert not directory.exists()
directory.mkdir()
parts=[]
def write(name,value,role,profile,ordinal):
    data=(encode(value)+'\n').encode('utf-8')
    assert 0<len(data)<=4194304
    path=directory/name;path.write_bytes(data)
    parts.append(dict(path='extraction-proof-parts/'+name,role=role,profile=profile,ordinal=ordinal,
        bytes=len(data),sha256=sha(data),glyphExtent=dict(start=0,count=len(value['expectedGlyphs'])) if role=='profile' else None,
        matchExtent=dict(start=0,count=len(value['expectedMatches'])) if role=='profile' else None))

write('shared.json',{k:v for k,v in proof.items()if k!='profiles'},'shared',None,0)
for ordinal,profile in enumerate(proof['profiles'],1):
    write(profile['profile']+'.json',profile,'profile',profile['profile'],ordinal)
canonical=encode(proof).encode('utf-8')
index=dict(representation='I12-lossless-per-profile-proof-v1',
    originalProof=dict(file=original.name,bytes=original.stat().st_size,sha256=sha(original.read_bytes()),qualification='Retained original provenance; oversize original is not archived byte-for-byte'),
    canonicalEncoding='UTF8 JSON no BOM/no final newline, original object field order and array order; strings standard JSON escaped without ASCII forcing; finite exact Decimal numbers normalized to non-exponent decimal form. No binary floating conversion. Numeric trailing zero spelling is canonicalized without loss of numeric value.',
    canonicalCombinedSemanticBytes=len(canonical),canonicalCombinedSemanticSha256=sha(canonical),
    rootFieldOrder=list(proof),profileOrder=[p['profile']for p in proof['profiles']],
    expectedDomains=[dict(profile=p['profile'],glyphCount=len(p['expectedGlyphs']),matchCount=len(p['expectedMatches']),
                         glyphDigest=p['expectedGlyphDigest'],matchDigest=p['expectedMatchDigest'],inputSha256=p['inputSha256'])for p in proof['profiles']],
    parts=parts,partBytesTotal=sum(p['bytes']for p in parts),fileLimitBytes=4194304,archiveAggregateLimitBytes=67108864,
    producerSha256=sha(Path(__file__).read_bytes()))
out=here/'extraction-proof-partition-index.json';assert not out.exists()
out.write_text(json.dumps(index,indent=2)+'\n',encoding='utf-8')
assert out.stat().st_size<=4194304 and index['partBytesTotal']+out.stat().st_size<=67108864
shared=json.loads((directory/'shared.json').read_bytes(),parse_float=Decimal)
profiles=[json.loads((directory/(name+'.json')).read_bytes(),parse_float=Decimal)for name in index['profileOrder']]
reassembled={key:profiles if key=='profiles'else shared[key]for key in index['rootFieldOrder']}
assert reassembled==proof and encode(reassembled).encode('utf-8')==canonical
print(json.dumps(dict(indexSha256=sha(out.read_bytes()),semanticSha256=sha(canonical),parts=len(parts),partBytesTotal=index['partBytesTotal'],maxPartBytes=max(p['bytes']for p in parts),losslessEqual=True)))
