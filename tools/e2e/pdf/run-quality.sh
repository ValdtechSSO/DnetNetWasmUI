#!/usr/bin/env bash
# No private documents, Adobe software or publication credentials required.
set -euo pipefail
cd "$(dirname "$0")/../../.."
python="${1:-python3}"
# Earlier qpdf releases misreport later-page objects that the catalog also reaches, such as layers.
read -r _ _ qpdf_version < <(qpdf --version | head -n 1)
IFS=. read -r major minor patch <<< "$qpdf_version"
if (( major < 12 || (major == 12 && (minor < 4 || (minor == 4 && ${patch%%[!0-9]*} < 2))) )); then
    echo "qpdf 12.4.2 or later is required for the linearization checks (found $qpdf_version)." >&2
    exit 1
fi
unset PYTHONOPTIMIZE
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
results=artifacts/pdf/quality
cache="${DNET_PDF_PUBLIC_CACHE:-artifacts/pdf/public}"
dotnet run --project tools/e2e/pdf -c Release -- --quality "$cache" "$results"
reader_set=public
if [[ "${DNET_PDF_BUSINESS:-false}" == true ]]; then
    reader_set=business
    dotnet run --project tools/e2e/pdf -c Release --no-build -- --business "$cache" "$results" "$work/copies"
    "$python" tools/e2e/pdf/check_business.py "$cache" "$results" "$work/copies"
fi
dotnet run --project tools/e2e/pdf -c Release --no-build -- --reader-corpus "$cache" "$work/reader" "$reader_set"
"$python" tools/e2e/pdf/check_reader.py "$work/reader" "$results/reader.json" "$reader_set"
if [[ "${DNET_PDF_OFFICE:-false}" == true ]]; then
    dotnet run --project tools/e2e/pdf -c Release --no-build -- --office "$work/office"
    qpdf --check "$work/office/html.pdf"
    qpdf --check-linearization "$work/office/structured2-web.pdf"
    if [[ -n "${DNET_VERAPDF:-}" ]]; then
        dotnet run --project tools/e2e/pdf -c Release --no-build -- --validate ua2 "$work/office/structured2.pdf"
    fi
    "$python" tools/e2e/pdf/check_office.py "$work/office"
fi
if [[ -n "${DNET_TESSERACT:-}" ]]; then
    dotnet run --project tools/e2e/pdf -c Release --no-build -- --native-ocr "$DNET_TESSERACT" "${DNET_TESSDATA:?Set the local model directory}"
fi
DNET_PDF_EDIT_SAMPLES="$work/edits" dotnet run --project tools/e2e/pdf -c Release --no-build -- "$python"
"$python" tools/e2e/pdf/check_edits.py "$work/edits"
"$python" tools/e2e/pdf/check_visual.py
"$python" tools/e2e/pdf/check_forms.py --report "$work/forms.json"
cp "$work/forms.json" "$results/forms.json"
"$python" tools/e2e/pdf/check_strategic.py "$results/strategic"
"$python" tools/e2e/pdf/release_evidence.py "$results/strategic" --output "$results/evidence.json"
"$python" tools/e2e/pdf/test_evidence.py "$results/strategic"
