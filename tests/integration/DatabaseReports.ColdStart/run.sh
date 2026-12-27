#!/usr/bin/env bash
set -euo pipefail
export DOTNET_PROCESSOR_COUNT=4
p=tests/integration/DatabaseReports
c=$p.ColdStart
d=artifacts/database/cold
mkdir -p "$d"
publish() {
    local output=$1
    shift
    dotnet publish "$c" -c Release -r linux-x64 -p:RestoreLockedMode=true -o "$d/$output" "$@"
}
publish aot -p:PublishAot=true -p:OptimizationPreference=Speed
# Force recompilation when only the optimization preference changes.
dotnet clean "$c" -c Release -r linux-x64 -p:PublishAot=true -v quiet
publish size -p:PublishAot=true -p:OptimizationPreference=Size
publish r2r --self-contained false -p:PublishReadyToRun=true
publish jit --self-contained false
node "$p/cold-browser.mjs"
node "$p/cold-browser.mjs" 0 26 28 29
python3 "$c/results.py" > "$d/results.md"
dotnet "$p/bin/Release/net10.0/DatabaseReports.dll" verify "$d/29-single.pdf"
for spec in aot:direct aot:empty r2r:direct; do
    export COLD_HOST="$d/${spec%:*}/DatabaseReports" COLD_MODE="${spec#*:}"
    node "$p/probe.mjs" "$COLD_MODE"
    python3 "$p/parallel-downloads.py" "$COLD_MODE"
    python3 "$p/boundaries.py"
done
