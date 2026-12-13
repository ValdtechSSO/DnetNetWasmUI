#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."
node tools/check-third-party.mjs
dir="samples/Dnet.NetWasm.DoclingLab"
dotnet publish "$dir" -c Release
publish="$dir/bin/Release/net10.0-netwasm/publish"
test ! -d "$publish/viewer"
test -f "$publish/controls/browser/DoclingLab.Controls.wasm"
test -f "$publish/controls/_content/Dnet.NetWasm/assets/dnet.mjs"
test -f "$publish/controls/_content/Dnet.NetWasm/assets/dnet-styles.css"
DNET_DOCLING_LAB=true DNET_NETWASM_PUBLISH_DIR="$PWD/$publish" \
    dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --filter FullyQualifiedName~DoclingLabTests
mkdir -p artifacts/docling
node tools/e2e/docling-quality/scale-wasm.mjs artifacts/docling/scale.json tools/e2e/docling-quality/scale-baseline.json
