#!/usr/bin/env bash
# Requires the --business fixtures and a Python environment with pypdfium2 and Pillow.
set -euo pipefail
cd "$(dirname "$0")/../../.."
python="${1:-python3}"
if [ "$#" -gt 0 ]; then shift; fi
out=artifacts/pdf/native
dotnet build tools/e2e/pdf -c Release
dotnet publish tools/e2e/pdf-render -c Release -o "$out"
pdfium=$("$python" -c 'import pypdfium2_raw as raw; print(raw.bindings._libs["pdfium"]._name)')
ref="$out/pdfium-first"
padding=""
if [ "$(uname)" = Darwin ]; then padding="-Wl,-headerpad_max_install_names"; fi
cc $padding -O3 -Wall -Wextra -Werror tools/e2e/pdf/pdfium-first.c "$pdfium" -Wl,-rpath,"$(dirname "$pdfium")" -lz -lm -o "$ref"
if [ "$(uname)" = Darwin ]; then
    install_name_tool -change ./libpdfium.dylib "$pdfium" "$ref"
    codesign -f -s - "$ref"
fi
"$python" tools/e2e/pdf/benchmark.py --native "$out/PdfRender" --pdfium-native "$ref" --runs 6 "$@"
