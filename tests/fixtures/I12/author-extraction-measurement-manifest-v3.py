"""Create the prospective I12 profile manifest for the current Core source epoch."""
from pathlib import Path
import copy
import hashlib
import json

here = Path(__file__).resolve().parent
root = here.parents[2]
sha = lambda data: hashlib.sha256(data).hexdigest().upper()
old_path = here / "extraction-measurement-profiles-v2.json"
out_path = here / "extraction-measurement-profiles-v3.json"
assert not out_path.exists(), "A prospective source-epoch manifest is immutable once authored."

old_bytes = old_path.read_bytes()
record = copy.deepcopy(json.loads(old_bytes))
curated = [binding for binding in record["bindings"]
           if binding["path"].startswith("src/PdfLibrary.Core/") and binding["path"].endswith(".cs")]
assert len(curated) == 37
for binding in curated:
    source = root / binding["path"]
    data = source.read_bytes()
    binding["bytes"] = len(data)
    binding["sha256"] = sha(data)

record["scope"] = "Six-profile schema8 preparation manifest; prospective Core source epoch v3; not collector certification or benchmark capture"
record["sourceEpoch"] = {
    "version": 3,
    "basisManifestSha256": sha(old_bytes),
    "curatedCoreBindingCount": len(curated),
    "bindingPolicy": "Each curated Core source is pinned by exact byte length and SHA-256; the complete evaluated Core compile-input inventory is archived separately and may contain additional source files.",
    "recipeSemantics": "Six profile recipes and all PDF/font/proof/expected text/glyph/match values are copied unchanged from the basis manifest."
}
out_path.write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8")

written = json.loads(out_path.read_bytes())
assert written["profiles"] == json.loads(old_bytes)["profiles"]
assert len([binding for binding in written["bindings"]
            if binding["path"].startswith("src/PdfLibrary.Core/") and binding["path"].endswith(".cs")]) == 37
print(json.dumps({"manifest": out_path.relative_to(root).as_posix(),
                  "manifestSha256": sha(out_path.read_bytes()),
                  "basisManifestSha256": sha(old_bytes), "curatedCoreBindings": len(curated)}))
