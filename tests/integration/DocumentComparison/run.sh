#!/usr/bin/env bash
set -euo pipefail
export DOTNET_PROCESSOR_COUNT=2 DOTNET_gcServer=0
b=tests/integration/DocumentComparison
out=artifacts/combined/read
mkdir -p "$out"
dotnet build "$b" -c Release -p:RestoreLockedMode=true
worker=$b/bin/Release/net10.0/DocumentComparison.dll
: "${BASELINE_RUNNER:?Path to the original comparison DLL}"
: "${COMPACT:?Two-page vector fixture}"
: "${REPORT:?Three-page illustrated fixture}"
: "${LARGE:?One-page PDF with attachment}"
for lib in baseline strict preview pdfium pdfpig pdfsharp itext aspose gembox spire; do
    exe=$worker
    key=$lib
    export STRICT=0
    case "$lib" in
        baseline) exe=$BASELINE_RUNNER; key=npdf ;;
        strict) export STRICT=1; key=npdf ;;
        preview) key=npdf ;;
    esac
    measure() {
        taskset -c "${BENCH_CPU:-0}" dotnet "$exe" "$key" "$1" "$2" "$3" "$out/$lib-$4.json"
    }
    measure open-compact "$COMPACT" 2 compact
    measure open-report tests/fixtures/I08/mupdf-default-images.pdf 2 illustrated
    if [[ -n "${EXCERPT:-}" ]]; then measure open-report "$EXCERPT" 2 pair; fi
    measure open-report "$REPORT" 3 report
    measure open-large "$LARGE" 1 large
    if [[ $lib != preview && $lib != pdfium ]]; then
        measure create "$COMPACT" 2 create
        dotnet "$worker" verify "$out/$lib-create.pdf"
    fi
done
