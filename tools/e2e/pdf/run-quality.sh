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
DNET_PDF_EDIT_SAMPLES="$work/edits" dotnet run --project tools/e2e/pdf -c Release --no-build -- "$python"
"$python" tools/e2e/pdf/check_edits.py "$work/edits"
"$python" tools/e2e/pdf/check_visual.py
"$python" tools/e2e/pdf/check_forms.py --report "$work/forms.json"
cp "$work/forms.json" "$results/forms.json"
