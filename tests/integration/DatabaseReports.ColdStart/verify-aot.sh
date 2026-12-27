#!/usr/bin/env bash
set -euo pipefail
export DOTNET_PROCESSOR_COUNT=4 AOT_ROUNDS=final
p=tests/integration/DatabaseReports
c=$p.ColdStart
n=artifacts/database/cold/next
test -x "$n/../aot/DatabaseReports"
export COLD_HOST="$n/final/DatabaseReports" COLD_MODE=direct
node "$p/cold-browser.mjs"
python3 "$c/results.py" >"$n/final.md"
dotnet "$p/bin/Release/net10.0/DatabaseReports.dll" verify "$n/37-single.pdf"
node "$p/probe.mjs" direct
python3 "$p/parallel-downloads.py" direct
python3 "$p/boundaries.py"
