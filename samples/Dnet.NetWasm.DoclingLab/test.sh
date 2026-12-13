#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."
node tools/check-third-party.mjs
dir="samples/Dnet.NetWasm.DoclingLab"
dotnet publish "$dir" -c Release
test ! -d "$dir/bin/Release/net10.0-netwasm/publish/viewer"
DNET_DOCLING_LAB=true DNET_NETWASM_PUBLISH_DIR="$PWD/$dir/bin/Release/net10.0-netwasm/publish" \
    dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --filter FullyQualifiedName~DoclingLabTests
mkdir -p artifacts/docling
node tools/e2e/docling-quality/scale-wasm.mjs artifacts/docling/scale.json tools/e2e/docling-quality/scale-baseline.json
