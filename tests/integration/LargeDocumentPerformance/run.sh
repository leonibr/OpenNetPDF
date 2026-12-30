#!/usr/bin/env bash
# Run from the repository root with the pinned SDK and GNU taskset.
set -euo pipefail
: "${FEED:?Directory containing the verified packages}" "${VERSION:?Package version}"
: "${BENCH_CPU:?One allowed logical CPU}"
out=$(realpath -m "${1:?New output directory}")
feed=$(realpath "$FEED")
b=tests/integration/LargeDocumentPerformance
mkdir "$out"
root=$PWD
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
cp global.json "$b"/*.cs "$b"/*.csproj tests/integration/LazyContent/ContentFixture.cs "$work/"
printf '%s\n' '<configuration><packageSources><clear /></packageSources></configuration>' > "$work/NuGet.Config"
export DOTNET_PROCESSOR_COUNT=2 DOTNET_gcServer=0 LC_ALL=C
(
    cd "$work"
    dotnet restore --configfile NuGet.Config --source "$feed" --packages "$work/packages" -p:BenchmarkVersion="$VERSION"
    dotnet build -c Release --no-restore -p:BenchmarkVersion="$VERSION"
)
archive="$feed/OpenNetPdf.$VERSION.nupkg"
cmp "$archive" "$work/packages/opennetpdf/$VERSION/opennetpdf.$VERSION.nupkg"
sha256sum "$archive" > "$out/package.sha256"
worker="$work/bin/Release/net10.0/LargeDocumentPerformance.dll"
fixtures=(compact illustrated attachment-heavy)
if [[ -n ${FIXTURES:-} ]]; then
    for fixture in "${fixtures[@]}"; do cp "$FIXTURES/$fixture.pdf" "$out/"; done
    cp "$FIXTURES/fixtures.sha256" "$out/"
    (cd "$out" && sha256sum -c fixtures.sha256)
else
    cp "${ILLUSTRATED:?Path to the illustrated PDF}" "$out/illustrated.pdf"
    dotnet "$worker" prepare "$root/tests/fixtures/I12/simple-truetype-basic.pdf" \
        "$root/tests/fixtures/I11/ABeeZee-Regular.ttf" "$out"
    (cd "$out" && sha256sum -- *.pdf > fixtures.sha256)
fi
{
    dotnet --version
    uname -srm
    lscpu | sed -n 's/^Model name: *//p'
    printf 'Pinned CPU %s\n' "$BENCH_CPU"
} > "$out/environment.txt"
for fixture in "${fixtures[@]}"; do
    for operation in strict-open preview lazy-index selected-text validate; do
        for ((sample=0; sample<${SAMPLES:-5}; sample++)); do
            taskset -c "$BENCH_CPU" dotnet "$worker" "$out/$fixture.pdf" "$operation" >> "$out/$fixture.jsonl"
        done
    done
done
python3 "$b/summary.py" "$out"
