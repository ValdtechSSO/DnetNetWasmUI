#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."
dotnet publish samples/DnetPdfLab -c Release
export DNET_PDF_LAB=true
if [[ -f node_modules/tesseract.js/dist/tesseract.esm.min.js ]]; then export DNET_PDF_OCR=true; fi
export DNET_NETWASM_PUBLISH_DIR="$PWD/samples/DnetPdfLab/bin/Release/net10.0-netwasm/publish"
dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --filter FullyQualifiedName~DnetPdfLabTests
