#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../../.."
dotnet publish tools/e2e/pdf-wasm -c Release
export DNET_PDF_AUTHORING_TESTS=true
export DNET_NETWASM_PUBLISH_DIR="$PWD/tools/e2e/pdf-wasm/bin/Release/net10.0-netwasm/publish"
dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --filter FullyQualifiedName~PdfAuthoringTests
