#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../../.."
dotnet publish tools/e2e/pdf-wasm -c Release
export DNET_PDF_AUTHORING_TESTS=true
export DNET_NETWASM_PUBLISH_DIR="$PWD/tools/e2e/pdf-wasm/bin/Release/net10.0-netwasm/publish"
bytes=$(wc -c < "$DNET_NETWASM_PUBLISH_DIR/browser/PdfAuthoring.wasm")
echo "PDF authoring module: $bytes bytes (uncompressed)"
if (( bytes == 0 || bytes > 11 * 1024 * 1024 )); then
    echo "Expected a non-empty PDF authoring module within the 11 MiB budget." >&2
    exit 1
fi
dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --filter FullyQualifiedName~PdfAuthoringTests
