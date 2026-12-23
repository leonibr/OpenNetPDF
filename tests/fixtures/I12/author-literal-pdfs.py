"""Independent literal I12 fixture authoring, not product implementation or a PASS."""
import hashlib
import json
from decimal import Decimal as D
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
FONT = ROOT / "tests/fixtures/I11/ABeeZee-Regular.ttf"
LITERALS = ROOT / "tests/fixtures/I11/font-literals.json"
font = FONT.read_bytes()
digest = lambda data: hashlib.sha256(data).hexdigest().upper()
assert len(font) == 46016 and digest(font) == "2901C8DF256648CC2BB2E3AFB381CB8D28E65ED3DBE11DE20695AE4D5FFDEDA9"
assert digest(LITERALS.read_bytes()) == "1895D2233CDF861CCDA7E4DD7A9854428AF334213DDFF4399DB441F833296DFA"
literal = json.loads(LITERALS.read_bytes())
ascii_metrics = {row["unicode"]: row for row in literal["ascii"]}
identity = [D(1), D(0), D(0), D(1), D(0), D(0)]

def transform(matrix, x, y):
    a,b,c,d,e,f = matrix
    return [a*x+c*y+e,b*x+d*y+f]

def glyphs(codes, mapping, widths, size=10, origin=(40,700), ctm=None, tm=None, tc=0, tw=0, hz=1, rise=0, simple=False, rendering_mode=0):
    # Worked primary-rule affine reference, independent of product parsing/metrics.
    ctm = [D(str(value)) for value in (ctm or identity)]
    tm = [D(str(value)) for value in (tm or [1,0,0,1,*origin])]
    size,tc,tw,hz,rise = map(lambda value:D(str(value)),[size,tc,tw,hz,rise])
    cursor=D(0); utf16=0; result=[]; text=""
    for code in codes:
        value=mapping[code]; width=D(widths[code])*size/D(1000)*hz
        gap=(tc+(tw if simple and code==32 else 0))*hz
        at=lambda x,y: transform(ctm,*transform(tm,x,y))
        baseline=at(cursor,rise)
        end=at(cursor+width+gap,rise)
        low=D(-262)*size/D(1000)+rise;high=D(920)*size/D(1000)+rise
        quad=[at(cursor,low),at(cursor+width,low),at(cursor+width,high),at(cursor,high)]
        units=len(value.encode('utf-16-be'))//2
        result.append({"characterCode":code,"utf16Start":utf16,"utf16Length":units,"unicode":value,
            "baseline":baseline,"advance":[end[0]-baseline[0],end[1]-baseline[1]],"metricQuad":quad,"renderingMode":rendering_mode,"sourceObject":4,"sourceGeneration":0})
        text+=value;utf16+=units;cursor+=width+gap
    return text,result

def plain(value):
    if isinstance(value,D):return float(value)
    if isinstance(value,list):return [plain(item) for item in value]
    if isinstance(value,dict):return {key:plain(item) for key,item in value.items()}
    return value

def cmap(mapping, simple=False):
    width=2 if simple else 4
    entries='\n'.join(f'<{code:0{width}X}> <{value.encode("utf-16-be").hex().upper()}>' for code,value in mapping.items())
    return (f'/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CIDSystemInfo << /Registry (AM) /Ordering (Unicode) /Supplement 0 >> def\n/CMapName /AM-Literal-UCS def\n/CMapType 2 def\n1 begincodespacerange\n<{"00" if simple else "0000"}> <{"FF" if simple else "FFFF"}>\nendcodespacerange\n{len(mapping)} beginbfchar\n{entries}\nendbfchar\nendcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n').encode('ascii')

def stream(data, extra=''):
    return f'<< /Length {len(data)} {extra}>>\nstream\n'.encode()+data+b'\nendstream'

def wrapper(content, mapping, widths, gids, simple=False, cmap_bytes=None, w_literal=None, omit_dw=False, content_parts=None):
    width_array=' '.join(str(ascii_metrics[code]['advance']) for code in range(32,127))
    overrides=[widths.get(code,ascii_metrics[code]['advance']) for code in range(32,127)]
    if simple:
        font_dict=b'<< /Type /Font /Subtype /TrueType /BaseFont /ABeeZee-Regular /Encoding /WinAnsiEncoding /FirstChar 32 /LastChar 126 /Widths 6 0 R /FontDescriptor 7 0 R /ToUnicode 10 0 R >>'
        descendant=('['+' '.join(map(str,overrides))+']').encode()
        gid_data=b'null'
    else:
        font_dict=b'<< /Type /Font /Subtype /Type0 /BaseFont /ABeeZee-Regular /Encoding /Identity-H /DescendantFonts [6 0 R] /ToUnicode 10 0 R >>'
        w=w_literal or ' '.join(f'{code} [{value}]' for code,value in widths.items())
        descendant=f'<< /Type /Font /Subtype /CIDFontType2 /BaseFont /ABeeZee-Regular /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> {"" if omit_dw else "/DW 1000"} /W [{w}] /FontDescriptor 7 0 R /CIDToGIDMap 9 0 R >>'.encode()
        buf=bytearray(2*(max(gids)+1))
        for code,gid in gids.items():buf[code*2:code*2+2]=gid.to_bytes(2,'big')
        gid_data=stream(bytes(buf))
    contents='[4 0 R 11 0 R]' if content_parts else '4 0 R'
    objects=[b'<< /Type /Catalog /Pages 2 0 R >>',b'<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R >> >> >>',f'<< /Type /Page /Parent 2 0 R /Contents {contents} >>'.encode(),stream(content),font_dict,descendant,
        b'<< /Type /FontDescriptor /FontName /ABeeZee-Regular /Flags 4 /FontBBox [-85 -262 977 920] /ItalicAngle 0 /Ascent 920 /Descent -262 /CapHeight 700 /StemV 95 /FontFile2 8 0 R >>',stream(font,'/Length1 46016 '),gid_data,stream(cmap_bytes or cmap(mapping,simple))]
    if content_parts:objects.append(stream(content_parts))
    data=bytearray(b'%PDF-1.7\n%\xe2\xe3\xcf\xd3\n');offsets=[0]
    for number,body in enumerate(objects,1):offsets.append(len(data));data.extend(f'{number} 0 obj\n'.encode()+body+b'\nendobj\n')
    xref=len(data);data.extend(f'xref\n0 {len(objects)+1}\n0000000000 65535 f \n'.encode())
    for offset in offsets[1:]:data.extend(f'{offset:010} 00000 n \n'.encode())
    data.extend(f'trailer\n<< /Size {len(objects)+1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n'.encode())
    # Complete ordinary framing proof before writing any asset.
    for number,offset in enumerate(offsets[1:],1):assert data[offset:].startswith(f'{number} 0 obj\n'.encode())
    assert data[xref:].startswith(b'xref\n') and len(data)<131072
    return bytes(data),offsets

fixtures=[]
def publish(name, content, codes, mapping, widths, gids, simple=False, cmap_bytes=None, **options):
    text,expected=glyphs(codes,mapping,widths,simple=simple,**options.pop('geometry',{}))
    data,offsets=wrapper(content,mapping,widths,gids,simple,cmap_bytes,**options)
    target=HERE/(name+'.pdf');assert not target.exists()
    temporary=target.with_suffix('.publishing');temporary.write_bytes(data);temporary.replace(target)
    fixtures.append({"file":target.name,"bytes":len(data),"sha256":digest(data),"fontKind":"SimpleTrueType" if simple else "Type0IdentityH/CIDFontType2","resourceLocation":"inherited Pages dictionary","fontDescriptor":{"ascent":920,"descent":-262,"flags":4},"widths":widths,"sourceToUnicode":mapping,"expectedText":text,"expectedUtf16CodeUnits":len(text.encode('utf-16-be'))//2,"expectedGlyphs":plain(expected),"objectOffsets":offsets,"metricQuadQualification":"PDF-declared width/ascent/descent transformed; not tight ink/glyph outlines","oracleStatus":"NotRun","policyGapAllowed":any(value=='' for value in mapping.values())})

codes=[72,32,65,33];mapping={code:chr(code) for code in codes};widths={code:ascii_metrics[code]['advance'] for code in codes};gids={code:ascii_metrics[code]['gid'] for code in codes}
publish('simple-truetype-basic',b'BT /F1 10 Tf 1 0 0 1 40 700 Tm (H A!) Tj ET\n',codes,mapping,widths,gids,simple=True)
mapping={65:'A',66:'fi',67:'\U0001f600',69:'é',70:'ABA'};codes=list(mapping);widths={code:ascii_metrics[code]['advance'] for code in codes};gids={code:ascii_metrics[code]['gid'] for code in codes}
publish('simple-truetype-unicode-spans',b'BT /F1 10 Tf 3 Tr 1 0 0 1 40 700 Tm <4142434546> Tj ET\n',codes,mapping,widths,gids,simple=True,geometry={'rendering_mode':3})
mapping={65:'A',66:''};codes=[65,66];widths={code:ascii_metrics[code]['advance'] for code in codes};gids={code:ascii_metrics[code]['gid'] for code in codes}
publish('simple-empty-destination',b'BT /F1 10 Tf 3 Tr 1 0 0 1 40 700 Tm (AB) Tj ET\n',codes,mapping,widths,gids,simple=True,geometry={'rendering_mode':3})
mapping={65:'A',32:' ',66:'B'};codes=[65,32,66];widths={code:ascii_metrics[code]['advance'] for code in codes};gids={code:ascii_metrics[code]['gid'] for code in codes}
publish('simple-skew-rotation-spacing',b'q 0 1 -1 0 200 100 cm BT /F1 10 Tf 2 Tc 3 Tw 50 Tz 4 Ts 1 0.25 0.5 1 10 20 Tm (A B) Tj ET Q\n',codes,mapping,widths,gids,simple=True,geometry={'ctm':[0,1,-1,0,200,100],'tm':[1,.25,.5,1,10,20],'tc':2,'tw':3,'hz':.5,'rise':4})
codes=[0x1fe,0x1ff,0x200,0x201,0x300,0x301,0x302];chars='ABXDabc';mapping=dict(zip(codes,chars));widths={code:ascii_metrics[ord(ch)]['advance'] for code,ch in mapping.items()};gids={code:ascii_metrics[ord(ch)]['gid'] for code,ch in mapping.items()}
cross=(ROOT/'docs/architecture/reference-data/I12-cross-byte-range.cmap').read_bytes();assert digest(cross)=='AD42EC039045548DC9F9C852EF7756FAD8C5494224A4103600C50ADA589CDA67'
publish('type0-cross-byte-last-wins',b'BT /F1 10 Tf 1 0 0 1 40 700 Tm <01FE01FF02000201030003010302> Tj ET\n',codes,mapping,widths,gids,cmap_bytes=cross)
codes=[0x101,0x102,0x201,0x202];mapping=dict(zip(codes,'ABCD'));widths={code:ascii_metrics[ord(ch)]['advance'] for code,ch in mapping.items()};gids={code:ascii_metrics[ord(ch)]['gid'] for code,ch in mapping.items()}
rectangle=(ROOT/'docs/architecture/reference-data/I12-rectangular-codespace.cmap').read_bytes();assert digest(rectangle)=='DC678ED6C06363CB7685F027721EECDE0DF1D6DDDB40569C4B083EC383C018BC'
publish('type0-rectangular-codespace',b'BT /F1 10 Tf 1 0 0 1 40 700 Tm <0101010202010202> Tj ET\n',codes,mapping,widths,gids,cmap_bytes=rectangle)
mapping={1:'H',2:'H',3:'H'};widths={1:715,2:715,3:1000};gids={code:21 for code in mapping}
publish('type0-width-range-default',b'BT /F1 10 Tf 1 0 0 1 40 700 Tm <000100020003> Tj ET\n',[1,2,3],mapping,widths,gids,w_literal='1 2 715',omit_dw=True)
mapping={32:' ',65:'A',66:'B'};codes=[65,32,66];widths={code:ascii_metrics[code]['advance'] for code in codes};gids={code:ascii_metrics[code]['gid'] for code in codes}
publish('type0-word-spacing-distinction',b'BT /F1 10 Tf 2 Tc 3 Tw 50 Tz 1 0 0 1 40 700 Tm <004100200042> Tj ET\n',codes,mapping,widths,gids,geometry={'tc':2,'tw':3,'hz':.5})
license_bytes=(ROOT/'tests/fixtures/I11/OFL.txt').read_bytes();assert digest(license_bytes)=='F0376D04EB58FB19E9F1690A99A1EB37380AD0246F7D503F2ABD8E8A74ED12BE'
if not (HERE/'OFL.txt').exists():(HERE/'OFL.txt').write_bytes(license_bytes)
manifest={"scope":"Independent literal fixture preparation only; no Core/I12 implementation/test/PASS","fontSource":{"path":"tests/fixtures/I11/ABeeZee-Regular.ttf","bytes":46016,"sha256":digest(font),"publisher":"googlefonts/abeezee","commit":"b9bd3f3522d91aca81eb668f56d40c2c62a90125","license":"SIL OFL1.1; copyright2011 ABeeZee Project Authors; reserved name ABeeZee; unmodified bytes/fsType0"},"glyphLiteralInput":{"path":"tests/fixtures/I11/font-literals.json","sha256":digest(LITERALS.read_bytes())},"generatorSha256":digest(Path(__file__).read_bytes()),"fixtures":fixtures,"geometryMethod":"Primary PDF declared widths/ascent/descent and Decimal affine worked arithmetic; advance includes spacing, metric quad excludes spacing; not ink bounds or oracle-certified full geometry","productStatus":"I12 inactive"}
target=HERE/'literal-pdfs.json';assert not target.exists();temp=target.with_suffix('.publishing');temp.write_text(json.dumps(manifest,indent=2,ensure_ascii=True)+'\n',encoding='utf-8');temp.replace(target)
print(json.dumps({"fixtures":len(fixtures),"manifestSha256":digest(target.read_bytes()),"outputs":[{"path":f['file'],"bytes":f['bytes'],"sha256":f['sha256'],"expectedText":f['expectedText']} for f in fixtures]}))
