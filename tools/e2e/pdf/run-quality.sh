#!/usr/bin/env bash
# No private documents, Adobe software or publication credentials required.
set -euo pipefail
cd "$(dirname "$0")/../../.."
python="${1:-python3}"
unset PYTHONOPTIMIZE
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
results=artifacts/pdf/quality
cache="${DNET_PDF_PUBLIC_CACHE:-artifacts/pdf/public}"
dotnet run --project tools/e2e/pdf -c Release -- --quality "$cache" "$results"
if [[ "${DNET_PDF_BUSINESS:-false}" == true ]]; then
    dotnet run --project tools/e2e/pdf -c Release --no-build -- --business "$cache" "$results" "$work/copies"
    "$python" tools/e2e/pdf/check_business.py "$cache" "$results" "$work/copies"
fi
if [[ "${DNET_PDF_OFFICE:-false}" == true ]]; then
    dotnet run --project tools/e2e/pdf -c Release --no-build -- --office "$work/office"
    qpdf --check "$work/office/html.pdf"
    "$python" tools/e2e/pdf/check_office.py "$work/office"
fi
DNET_PDF_EDIT_SAMPLES="$work/edits" dotnet run --project tools/e2e/pdf -c Release --no-build -- "$python"
"$python" tools/e2e/pdf/check_edits.py "$work/edits"
"$python" tools/e2e/pdf/check_visual.py
"$python" tools/e2e/pdf/check_forms.py --report "$work/forms.json"
cp "$work/forms.json" "$results/forms.json"
"$python" tools/e2e/pdf/check_strategic.py "$results/strategic"
"$python" tools/e2e/pdf/release_evidence.py "$results/strategic" --output "$results/evidence.json"
"$python" tools/e2e/pdf/test_evidence.py "$results/strategic"
