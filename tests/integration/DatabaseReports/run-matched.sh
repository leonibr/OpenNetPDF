#!/usr/bin/env bash
set -euo pipefail
export DOTNET_PROCESSOR_COUNT=4
p=tests/integration/DatabaseReports
python3 "$p/matched.py"
small=(opennetpdf managed-file stream-managed stream-aot itext-abeezee itext pdfsharp pdfpig gembox aspose spire)
large=(opennetpdf managed-file stream-managed stream-aot itext-abeezee itext pdfsharp pdfpig)
run() {
    local pages=$1
    shift
    MATCH_PAGES=$pages node "$p/browser-test.mjs" "$@"
}
for i in 1 2 3; do
    if ((i==2)); then
        run 2 spire aspose gembox pdfpig pdfsharp itext itext-abeezee stream-aot stream-managed managed-file opennetpdf
        run 1000 pdfpig pdfsharp itext itext-abeezee stream-aot stream-managed managed-file opennetpdf
    else
        run 2 "${small[@]}"
        run 1000 "${large[@]}"
    fi
    run 4 aspose opennetpdf managed-file stream-managed stream-aot
    run 20 spire opennetpdf managed-file stream-managed stream-aot
done
