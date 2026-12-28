#!/usr/bin/env bash
# Run from the repository root. Supply an isolated local package feed.
set -euo pipefail
export DOTNET_PROCESSOR_COUNT=2 DOTNET_gcServer=0
b=tests/integration/DocumentComparison
out=artifacts/preview-benchmark
version=${VERSION:-0.1.0-alpha.1}
: "${FEED:?Local NuGet feed}" "${BENCH_CPU:?An available CPU number}"
mkdir -p "$out"
feed=$(realpath "$FEED")
archive="$feed/OpenNetPdf.$version.nupkg"
export LC_ALL=C
printf 'CPU %s · SDK %s · %s\n' "$(lscpu | sed -n 's/^Model name: *//p')" "$(dotnet --version)" "$(date -u +%F)" >"$out/environment.txt"
sha256sum "$archive" | cut -d' ' -f1 >"$out/package.sha256"
# Preserve every peer dependency and its hash from the source harness.
python3 - "$b/packages.lock.json" "$out/packages.lock.json" "$archive" "$version" <<'PYTHON'
import base64, hashlib, json, pathlib, sys
source, target, archive, version = sys.argv[1:]
lock = json.loads(pathlib.Path(source).read_text())
deps = lock["dependencies"]["net10.0"]
del deps["opennetpdf"]
digest = hashlib.sha512(pathlib.Path(archive).read_bytes()).digest()
deps["OpenNetPdf"] = {
    "type": "Direct", "requested": f"[{version}, {version}]", "resolved": version,
    "contentHash": base64.b64encode(digest).decode("ascii")
}
pathlib.Path(target).write_text(json.dumps(lock, indent=2))
PYTHON
# Avoid stale local builds of the same preview version.
cache=$(mktemp -d "$PWD/$out/cache.XXXXXX")
sources=(--source "$feed" --source https://api.nuget.org/v3/index.json)
if [[ -d "$HOME/.nuget/packages" ]]; then sources+=(--source "$HOME/.nuget/packages"); fi
dotnet restore "$b" --locked-mode -p:BenchmarkPackage="$version" --packages "$cache" \
    "${sources[@]}"
dotnet build "$b" -c Release -p:BenchmarkPackage="$version" --no-restore
worker=$b/bin/Release/net10.0/DocumentComparison.dll
cmp "$archive" "$cache/opennetpdf/$version/opennetpdf.$version.nupkg"
images=tests/fixtures/I08/mupdf-default-images.pdf
for lib in npdf preview promote pdfium pdfpig pdfsharp itext aspose gembox spire; do
    measure() {
        taskset -c "$BENCH_CPU" dotnet "$worker" "$lib" "$1" "$2" "$3" "$out/$lib-$4.json"
    }
    if [[ $lib != pdfium && $lib != preview && $lib != promote ]]; then
        measure create "$images" 2 create
        dotnet "$worker" verify "$out/$lib-create.pdf"
    fi
    measure open-compact "$out/npdf-create.pdf" 2 compact
    measure open-report "$images" 2 illustrated
done
sha256sum "$out/npdf-create.pdf" "$images" >"$out/fixtures.sha256"
