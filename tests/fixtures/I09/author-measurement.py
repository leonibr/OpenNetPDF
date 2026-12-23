"""Six independently literal equivalent profiles; stdlib zlib only, no product writer."""
import hashlib,json,platform,zlib
from pathlib import Path
root=Path(__file__).resolve().parent
digest=lambda data:hashlib.sha256(data).hexdigest().upper()
square=b'10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n'
assert len(square)==36 and digest(square)=='A9603AE08BCEAD2BAD237DCC9F32BF6C8670BB048BB739D7A0206FEF0A9F18CF'
required=[(5,b'<< /Title (\xfe\xff'+ 'object stream'.encode('utf-16-be')+b') >>'),(3,b'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>'),(2,b'<< /Type /Pages /Kids [3 0 R] /Count 1 >>')]
profiles=[]
for population in (3,1000):
    values=required+[(number,b'null') for number in range(8,1005)] if population==1000 else required
    assert len(values)==population
    pairs=[];body=bytearray()
    for number,value in values:
        pairs.append((number,len(body)));body+=value+b'\n'
    # Last member has no artificial trailing separator; full decoded extent remains literal.
    body=body[:-1]
    header=''.join(f'{number} {offset} ' for number,offset in pairs).encode()
    decoded=header+body
    for representation in ('ordinary','object-unfiltered','object-flate'):
        prefix='ordinary' if representation=='ordinary' else 'object' if representation=='object-unfiltered' else 'flate'
        profile=prefix+('-small' if population==3 else '-1000')
        pdf=bytearray(b'%PDF-1.7\n');offsets={}
        def ordinary(number,value):
            offsets[number]=len(pdf);pdf.extend(f'{number} 0 obj\n'.encode()+value+b'\nendobj\n')
        ordinary(1,b'<< /Type /Catalog /Pages 2 0 R >>')
        ordinary(4,b'<< /Length 36 >>\nstream\n'+square+b'endstream')
        encoded=None
        if representation=='ordinary':
            for number,value in values:ordinary(number,value)
        else:
            encoded=zlib.compress(decoded) if representation=='object-flate' else bytes(decoded)
            if representation=='object-flate':
                inflater=zlib.decompressobj();assert inflater.decompress(encoded)==decoded and inflater.eof and not inflater.unused_data and not inflater.unconsumed_tail
            filt=b' /Filter /FlateDecode' if representation=='object-flate' else b''
            ordinary(6,f'<< /Type /ObjStm /N {population} /First {len(header)} /Length {len(encoded)}'.encode()+filt+b' >>\nstream\n'+encoded+b'\nendstream')
        xref=len(pdf);offsets[7]=xref
        size=8 if population==3 else 1005
        rows=[(0,0,65535)]*size
        for number,offset in offsets.items():rows[number]=(1,offset,0)
        if representation!='ordinary':
            for member,(number,offset) in enumerate(pairs):rows[number]=(2,6,member)
        index=b''.join(bytes([kind])+value.to_bytes(4,'big')+generation.to_bytes(2,'big') for kind,value,generation in rows)
        assert len(index)==size*7
        pdf+=f'7 0 obj\n<< /Type /XRef /Size {size} /Root 1 0 R /Info 5 0 R /W [1 4 2] /Length {len(index)} >>\nstream\n'.encode()+index+b'\nendstream\nendobj\nstartxref\n'+str(xref).encode()+b'\n%%EOF\n'
        for number,offset in offsets.items():assert pdf[offset:].startswith(f'{number} 0 obj\n'.encode())
        receipt=dict(profile=profile,representation=representation,bytes=len(pdf),sha256=digest(pdf),correspondingMemberCount=population,indexedEntryCount=size,Size=size,W=[1,4,2],Index=None,indexEncodedBytes=len(index),indexDecodedBytes=len(index),indexPayloadSha256=digest(index),indexRows=rows,startxref=xref,objectOffsets=offsets,objectStreamN=None if encoded is None else population,objectStreamFirst=None if encoded is None else len(header),objectEncodedBytes=None if encoded is None else len(encoded),objectDecodedBytes=None if encoded is None else len(decoded),objectPayloadSha256=None if encoded is None else digest(decoded),objectEncodedSha256=None if encoded is None else digest(encoded),headerPairs=None if encoded is None else pairs,requiredObjects=[2,3,5],declaredDistinctMemberDecodes=0 if encoded is None else 3,declaredRepeatedDecodedBytes=0 if encoded is None else 3*len(decoded),declaredDecodedLifetimeBytes=len(index)+36+(0 if encoded is None else 3*len(decoded)),expectedTitle='object stream',mediaBox=[0,0,100,100],contentBytes=36,contentSha256=digest(square),authorRuntime=platform.python_version(),zlibRuntime=zlib.ZLIB_RUNTIME_VERSION,scope='Independent literal values, header offsets/index/framing and stdlib complete member inverse. Declared redecodes/lifetime are source/fixture arithmetic, not observed private counters.')
        profiles.append(receipt)
        for name,data in [(f'object-measurement-{profile}.pdf',bytes(pdf)),(f'object-measurement-{profile}.provenance.json',(json.dumps(receipt,indent=2)+'\n').encode())]:
            target=root/name;temporary=target.with_suffix(target.suffix+'.tmp');temporary.write_bytes(data);temporary.replace(target)
target=root/'measurement-profiles.json';temporary=target.with_suffix('.json.tmp');temporary.write_bytes((json.dumps(profiles,indent=2)+'\n').encode());temporary.replace(target)
print(json.dumps([{name:row[name] for name in ('profile','bytes','sha256','objectStreamFirst','objectEncodedBytes','objectDecodedBytes','declaredDecodedLifetimeBytes')} for row in profiles],indent=2))
