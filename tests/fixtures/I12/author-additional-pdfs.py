"""Additive operator/content-array/Form reference fixtures; no product calls."""
import hashlib
import json
from pathlib import Path

HERE = Path(__file__).resolve().parent
original = HERE / 'author-literal-pdfs.py'
assert hashlib.sha256(original.read_bytes()).hexdigest().upper() == '537D1CE15D402BB2A351B738004110FE2D9EC92824E47C5DE03129160E178490'
namespace = {'__file__': str(original)}
# Reuse only the pinned independent wrapper/arithmetic definitions, never its publishing body.
exec(compile(original.read_text().split('\nfixtures=[]')[0], str(original), 'exec'), namespace)
wrapper, glyphs, plain, cmap, stream = [namespace[k] for k in ('wrapper','glyphs','plain','cmap','stream')]
metrics = namespace['ascii_metrics']
sha = lambda data: hashlib.sha256(data).hexdigest().upper()
mapping = {65:'A',66:'B',72:'H',32:' '}
widths = {code:metrics[code]['advance'] for code in mapping}
gids = {code:metrics[code]['gid'] for code in mapping}
rows=[]

def write(name,data,expected,notes):
    path=HERE/(name+'.pdf');assert not path.exists();path.write_bytes(data)
    text=''.join(g['unicode'] for g in expected)
    cursor=0
    for g in expected:
        g['utf16Start']=cursor;cursor+=g['utf16Length']
    # Explicit ordinal overlapping search associations, including across showing operations.
    searches=[]
    for query in ('A','AB','ABA','BA','H'):
        start=0;matches=[]
        while (at:=text.find(query,start))>=0:
            matches.append({'utf16Start':at,'utf16Length':len(query),'glyphIndices':[i for i,g in enumerate(expected) if g['utf16Start']<at+len(query) and g['utf16Start']+g['utf16Length']>at]});start=at+1
        searches.append({'query':query,'matches':matches})
    rows.append({'file':path.name,'bytes':len(data),'sha256':sha(data),'expectedText':text,'expectedGlyphs':plain(expected),'searchAssociations':searches,'notes':notes})

def worked(codes,origin,source=4):
    _,result=glyphs(codes,mapping,widths,simple=True,origin=origin)
    for g in result:g['sourceObject']=source
    return result

content=b'BT /F1 10 Tf 12 TL 1 0 0 1 40 700 Tm [(A) 120 (B)] TJ (H) \' 3 2 (A B) " ET\n'
data,_=wrapper(content,mapping,widths,gids,simple=True)
expected=worked([65],(40,700))+worked([66],(45.48,700))+worked([72],(40,688))
_,last=glyphs([65,32,66],mapping,widths,simple=True,origin=(40,676),tc=2,tw=3)
write('simple-tj-quotes',data,expected+last,'TJ subtracts1.2; quote moves line byTL12; doublequote setsTw3/Tc2 then moves line. Text has no inferred newline.')
data,_=wrapper(b'BT /F1 10 Tf 1 0 0 1 40 700 Tm (A) Tj\n',mapping,widths,gids,simple=True,content_parts=b'(BA) Tj ET\n')
write('simple-ordered-content-array',data,worked([65],(40,700))+worked([66,65],(46.68,700),11),'Contents[4,11] is one ordered text session; AB/ABA/BA search crosses stream/show boundaries.')

def assemble(objects):
    data=bytearray(b'%PDF-1.7\n%\xe2\xe3\xcf\xd3\n');offsets=[0]
    for i,body in enumerate(objects,1):offsets.append(len(data));data.extend(f'{i} 0 obj\n'.encode()+body+b'\nendobj\n')
    xref=len(data);data.extend(f'xref\n0 {len(objects)+1}\n0000000000 65535 f \n'.encode())
    for offset in offsets[1:]:data.extend(f'{offset:010} 00000 n \n'.encode())
    data.extend(f'trailer\n<< /Size {len(objects)+1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n'.encode())
    for i,at in enumerate(offsets[1:],1):assert data[at:].startswith(f'{i} 0 obj\n'.encode())
    return bytes(data)

base,offsets=wrapper(b'q 1 0 0 1 40 600 cm /Outer Do /Outer Do Q\n',mapping,widths,gids,simple=True)
xref=int(base.split(b'startxref\n')[1].splitlines()[0])
ends=offsets[2:]+[xref]
objects=[base[at:end].split(b'obj\n',1)[1].rsplit(b'\nendobj\n',1)[0] for at,end in zip(offsets[1:],ends)]
objects[1]=b'<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R >> /XObject << /Outer 11 0 R >> >> >>'
objects.append(stream(b'BT /F1 10 Tf 1 0 0 1 0 0 Tm (A) Tj ET /Inner Do\n','/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 200 200] /Matrix [1 0 0 1 10 20] /Resources << /Font << /F1 13 0 R >> /XObject << /Inner 12 0 R >> >> '))
objects.append(stream(b'BT /F1 10 Tf 1 0 0 1 0 0 Tm (A) Tj ET\n','/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 200 200] /Matrix [1 0 0 1 3 4] '))
objects.append(b'<< /Type /Font /Subtype /TrueType /BaseFont /ABeeZee-Regular /Encoding /WinAnsiEncoding /FirstChar 32 /LastChar 126 /Widths 6 0 R /FontDescriptor 7 0 R /ToUnicode 14 0 R >>')
objects.append(stream(cmap({65:'X'},simple=True)))
expected=[]
for _ in range(2):
    outer=worked([65],(50,620),11);outer[0]['unicode']='X'
    expected+=outer+worked([65],(53,624),12)
write('simple-nested-repeated-form-resource-scope',assemble(objects),expected,'Outer explicitResources F1 mapsX; Inner omittedResources must fall back ROOT PAGE F1 mapsA, not nearest invoker. RepeatedOuter emits independently; inheritedCTM+bothFormMatrices; BBox clips but extraction not visibility-filtered.')
manifest={'scope':'Additive literal gate inputs; no product implementation/acceptance','firstManifestSha256':sha((HERE/'literal-pdfs.json').read_bytes()),'generatorSha256':sha(Path(__file__).read_bytes()),'sharedDefinitionSha256':sha(original.read_bytes()),'fixtures':rows,'metricQuadQualification':'PDF descriptor typographic bounds; not tight ink oracle'}
target=HERE/'additional-literal-pdfs.json';assert not target.exists();target.write_text(json.dumps(manifest,indent=2)+'\n',encoding='utf-8')
print(json.dumps({'manifestSha256':sha(target.read_bytes()),'fixtures':[{'file':r['file'],'sha256':r['sha256'],'expectedText':r['expectedText']} for r in rows]}))
