"""Independent seven fixed recipe domains/resource/default-admission preparation."""
import hashlib
import json
import re
import zlib
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
def sha(data):
    return hashlib.sha256(data).hexdigest().upper()
def binding(relative):
    data = (ROOT / relative).read_bytes()
    return {"path": relative, "bytes": len(data), "sha256": sha(data)}
font = (HERE / "ABeeZee-Regular.ttf").read_bytes()
assert len(font) == 46016 and sha(font) == "2901C8DF256648CC2BB2E3AFB381CB8D28E65ED3DBE11DE20695AE4D5FFDEDA9"
literal_path = HERE / "font-literals.json"
assert sha(literal_path.read_bytes()) == "1895D2233CDF861CCDA7E4DD7A9854428AF334213DDFF4399DB441F833296DFA"
rows = json.loads(literal_path.read_bytes())["ascii"]
literal = {row["cid"]: row for row in rows}
observations = json.loads((HERE / "text-measurement-public-observations.json").read_bytes())
extraction = json.loads((HERE / "text-measurement-extraction-proof.json").read_bytes())
extracted = {row["profile"]: row for row in extraction["observations"]}
initial = (HERE / "text-measurement-produce-before-display-fix.ps1").read_bytes()
assert sha(initial) == "867190476FA21F634E749938C16AE8E84C522A959A8AEF7CF0F546B851C30873"
current = (HERE / "text-measurement-produce.ps1").read_text(encoding="utf-8")
assert initial.decode("utf-8").split("$observations | Select-Object")[0] == current.split("foreach ($observation in $observations)")[0]

def objects(data):
    match = re.search(rb"startxref\n(\d+)\n%%EOF\n?$", data)
    assert match
    xref = int(match[1]); lines = data[xref:].split(b"\n")
    assert lines[0] == b"xref" and lines[1] == b"0 11"
    offsets = {}
    for number in range(1, 11):
        assert lines[number + 2][11:] == b"00000 n "
        offset = int(lines[number + 2][:10]); offsets[number] = offset
        assert data[offset:].startswith(f"{number} 0 obj\n".encode())
    return {number: data[offset:min([n for n in offsets.values() if n > offset] + [xref])] for number, offset in offsets.items()}
def ref(obj, key):
    match = re.search(key + rb"\s*(\d+) 0 R", obj)
    assert match
    return int(match[1])
def stream(obj):
    match = re.search(rb"/Length (\d+)", obj)
    assert match
    count = int(match[1]); start = obj.index(b"\nstream\n") + 8
    assert obj[start + count:].startswith(b"\nendstream\nendobj")
    return obj[start:start + count]

build = {"maxFonts":16,"maxTextCodeUnitsPerRun":4096,"maxLifetimeTextCodeUnits":1048576,"maxContentCommandsPerPage":100000,"maxGraphicsStateDepth":64,"maxContentBytesPerStream":67108864,"maxLifetimeContentBytes":536870912,"maxDocumentInfoBytes":65536,"maxPages":10000,"maxIndirectObjects":250000,"maxAccountedStorageBytes":134217728,"maxWorkPerOperation":10000000,"maxLifetimeWork":100000000,"deadlineMilliseconds":30000}
font_options = {"leaveOpen":True,"maxInputBytes":4194304,"maxTables":256,"maxGlyphs":65535}
profiles = []
proofs = []
checks = 0
for observation in observations["observations"]:
    name = observation["profile"]; registration = name == "register-only"
    assert observation["admittedUnderUnchangedDefaults"] and observation["freshBuilderAndWrappers"]
    assert observation["sourceStartPosition"] == 0 and observation["sourceAfterPosition"] == 46016 and observation["leaveSourceOpen"]
    assert observation["callerFontCapacity"] == 46016
    text = None if registration else "H A!" if name.startswith("short-") else "".join(chr(code) for code in range(32,127)) if name.startswith("latin95-") else "H" * 4096
    compression = None if registration else "Flate" if name.endswith("-flate") else "None"
    profile = {"schema":7,"profile":name,"operationKind":"registration" if registration else "text-save","compression":compression,
        "fontBytes":46016,"fontSha256":sha(font),"textCodeUnits":None if registration else len(text),
        "textUtf16BeSha256":None if registration else sha(text.encode("utf-16-be")),"cidBytes":None if registration else 2*len(text),
        "cidSha256":None if registration else sha(text.encode("utf-16-be")),"pageBox":None if registration else [0,0,612,792],
        "x":None if registration else 40,"y":None if registration else 700,"fontSize":None if registration else 8,
        "expectedOutputBytes":observation["outputBytes"],"expectedOutputSha256":observation["outputSha256"],
        "expectedExtractedTextSha256":None if registration else sha(text.encode("utf-8")),
        "fontFile2Bytes":None if registration else 46016,"cidMapBytes":None if registration else 254,"toUnicodeBytes":None if registration else 1649,
        "declaredUsedFonts":0 if registration else 1,"declaredCommandCount":0 if registration else 1,
        "buildOptions":build,"fontOptions":font_options,"saveOptions":None if registration else {"contentCompression":compression,"maxOutputBytes":262144,"leaveOpen":True,"deadlineMilliseconds":30000},
        "callerFontCapacity":46016,"callerOutputCapacity":None if registration else 262144,
        "notApplicableReason":"RegistrationOnly" if registration else None}
    if registration:
        assert all(observation[key] is None for key in ("outputStartPosition","outputStartLength","outputCapacityAfter","outputBytes","outputSha256","pageCount","textCodeUnits","cleanupFailed"))
        proofs.append({"profile":name,"publicAdmission":True,"serializationProof":None,"reason":"NotApplicable/RegistrationOnly"})
        checks += 1
    else:
        assert observation["outputStartPosition"] == 0 and observation["outputStartLength"] == 0 and observation["outputCapacityAfter"] == 262144
        data = (HERE / f"text-measurement-{name}.pdf").read_bytes()
        assert len(data) == profile["expectedOutputBytes"] <= 262144 and sha(data) == profile["expectedOutputSha256"]
        assert observation["pageCount"] == 1 and not observation["cleanupFailed"]
        objs = objects(data)
        page = objs[ref(objs[2], rb"/Kids \[")]
        assert b"/MediaBox [0 0 612 792]" in page
        type0 = objs[ref(page, rb"/F1")]; assert b"/Subtype /Type0" in type0 and b"/Encoding /Identity-H" in type0
        descendant = objs[ref(type0, rb"/DescendantFonts \[")]
        descriptor = objs[ref(descendant, rb"/FontDescriptor")]
        assert b"/FontName /ABeeZee-Regular /Flags 4 /FontBBox [-85 -262 977 920]" in descriptor
        assert b"/ItalicAngle 0 /Ascent 920 /Descent -262 /CapHeight 700 /StemV 95" in descriptor
        assert stream(objs[ref(descriptor, rb"/FontFile2")]) == font
        mapping = stream(objs[ref(descendant, rb"/CIDToGIDMap")]); assert len(mapping) == 254 and mapping[:64] == bytes(64)
        widths = [int(number) for number in re.search(rb"/W \[32 \[([^\]]+)\]\]",descendant)[1].split()]
        assert widths == [row["pdfWidth"] for row in rows]
        cmap = stream(objs[ref(type0, rb"/ToUnicode")]); assert len(cmap) == 1649
        for row in rows:
            assert int.from_bytes(mapping[2*row["cid"]:2*row["cid"]+2],"big") == row["gid"]
            assert f"<{row['encodedCidHex']}> <{row['toUnicodeHex']}>".encode() in cmap
            checks += 2
        content_obj = objs[ref(page, rb"/Contents")]; encoded = stream(content_obj)
        if compression == "Flate":
            assert b"/Filter /FlateDecode" in content_obj
            decoder = zlib.decompressobj(); content = decoder.decompress(encoded, 20000)
            assert decoder.eof and not decoder.unused_data and not decoder.unconsumed_tail
        else:
            assert b"/Filter" not in content_obj; content = encoded
        expected = f"q\nBT\n/F1 8 Tf\n1 0 0 1 40 700 Tm\n<{text.encode('utf-16-be').hex().upper()}> Tj\nET\nQ\n".encode()
        assert content == expected
        oracle = extracted[name]
        assert oracle["codeUnits"] == len(text) and oracle["letterCount"] == len(text) and oracle["extractedUtf8Sha256"] == profile["expectedExtractedTextSha256"]
        expected_end = 40 + 8*sum(literal[ord(character)]["advance"] for character in text)/1000
        assert abs(oracle["finalBaselineX"] - expected_end) < 0.000001
        run_storage = 128 + ((64 + 2*len(text) + 7) & ~7) + 512 + 8192 + 256 + 256
        save_logical = 78472 + run_storage + 8272 + 16384 + 16384 + 120
        profile["declaredLogicalSavePhase"] = save_logical + (393216 if compression == "Flate" else 0)
        profile["declaredFontStreamPasses"] = 2
        profile["declaredPageRawBytes"] = len(content)
        profile["observedPageEncodedBytes"] = len(encoded)
        profile["pageEncodedSha256"] = sha(encoded)
        profile["pageRawSha256"] = sha(content)
        profile["expectedBaselineEndX"] = expected_end
        profile["visibleWholeRunClaim"] = not name.startswith("long4096-")
        assert profile["declaredLogicalSavePhase"] < build["maxAccountedStorageBytes"]
        proofs.append({"profile":name,"publicAdmission":True,"xrefObjects":10,"selectedResourceClosure":True,"fullProgramExact":True,"all95WidthsAndGids":True,"all95ToUnicodePairs":True,"pageContentExact":True,"encodedBytes":len(encoded),"rawBytes":len(content),"independentExtractedUtf8Sha256":oracle["extractedUtf8Sha256"],"expectedBaselineEndX":expected_end,"defaultCapacityUnchanged":True})
        checks += 14
    profiles.append(profile)

compile_path = HERE / "text-measurement-core-compile.json"
compile_items = json.loads(compile_path.read_bytes())
assert compile_items["Properties"]["TargetFramework"] == "net10.0" and len(compile_items["Items"]["Compile"]) == 30
source_bindings = [binding(Path(item["FullPath"]).relative_to(ROOT).as_posix()) for item in compile_items["Items"]["Compile"]]
extra = ["Directory.Build.props","Directory.Packages.props","global.json","src/PdfLibrary.Core/PdfLibrary.Core.csproj","src/PdfLibrary.Core/bin/Release/net10.0/PdfLibrary.Core.dll","src/PdfLibrary.Core/bin/Release/net10.0/PdfLibrary.Core.pdb","tests/fixtures/I11/ABeeZee-Regular.ttf","tests/fixtures/I11/OFL.txt","tests/fixtures/I11/font-literals.json","tests/fixtures/I11/text-measurement-produce-before-display-fix.ps1","tests/fixtures/I11/text-measurement-produce.ps1","tests/fixtures/I11/text-measurement-author.py","tests/fixtures/I11/text-measurement-public-observations.json","tests/fixtures/I11/text-measurement-extraction-proof.json","tests/fixtures/I11/text-measurement-core-compile.json","docs/architecture/decisions/I11-measurement-and-web-contract.md","docs/architecture/decisions/I11-measurement-and-web-proposal.md","docs/implementation/evidence/I11-02-review.md","docs/implementation/evidence/I11-03-review.md"]
source_bindings += [binding(relative) for relative in extra]
proof = {"scope":"Independent fixed-profile resource/domain/public-default-admission proof, not collector correctness or performance capture","schema":7,"checks":checks,"profiles":proofs,"compileSources":30,"bindings":source_bindings,"oracleBindings":extraction["oracleBindings"],"runtime":{"publicProducerRuntime":observations["runtime"],"powershell":observations["powershell"],"targetFramework":"net10.0","nativeFlateScope":"Existing admitted Windows x64 .NET10.0.12 path"},"consoleCorrection":{"initialProducerSha256":sha(initial),"currentProducerSha256":sha(current.encode()),"unchangedExecutableRecipePrefix":True,"savedObservationAndOutputsUnchanged":True},"qualifications":["Formula values are logical declarations, not private counters or physical peaks","No measurements/captures executed","Font/text/output preparation and validation are outside future timed counters","Latin95 width sum51388 yields x451.104 within612; long ends23469.12 off-page intentionally","Owned outputs never grow beyond262144; fresh wrappers start0 and outputlength0","Cleanup builder then prepared wrappers"]}
proof_path = HERE / "text-measurement-proof.json"
proof_bytes = (json.dumps(proof,indent=2)+"\n").encode()
assert not proof_path.exists()
proof_path.write_bytes(proof_bytes)
for profile in profiles:
    profile["oracleProofSha256"] = sha(proof_bytes)
manifest = {"schema":7,"scope":"Seven fixed text-writer recipes; no measured counters","profileCount":7,"fontFile":"ABeeZee-Regular.ttf","fontSha256":sha(font),"licenseFile":"OFL.txt","licenseSha256":sha((HERE/"OFL.txt").read_bytes()),"literalsSha256":sha(literal_path.read_bytes()),"profiles":profiles,"proofSha256":sha(proof_bytes),"noCircularHash":True}
manifest_path = HERE / "text-measurement-profiles.json"
assert not manifest_path.exists()
manifest_path.write_text(json.dumps(manifest,indent=2)+"\n",encoding="utf-8")
print(json.dumps({"profiles":len(profiles),"checks":checks,"compileSources":30,"bindings":len(source_bindings),"manifestSha256":sha(manifest_path.read_bytes()),"proofSha256":sha(proof_bytes)}))
