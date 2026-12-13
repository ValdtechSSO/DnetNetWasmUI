#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."
node tools/check-third-party.mjs
dir="samples/DnetDocLab"
dotnet publish "$dir" -c Release
publish="$dir/bin/Release/net10.0-netwasm/publish"
test ! -d "$publish/viewer"
test -s "$publish/api/Dnet.Docling.txt"
test -s "$publish/api/Dnet.Docling.Rendering.txt"
test -f "$publish/controls/browser/DnetDocLab.Controls.wasm"
test -f "$publish/controls/_content/Dnet.NetWasm/assets/dnet.mjs"
test -f "$publish/controls/_content/Dnet.NetWasm/assets/dnet-styles.css"
DNET_DOC_LAB=true DNET_NETWASM_PUBLISH_DIR="$PWD/$publish" \
    dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --filter FullyQualifiedName~DnetDocLabTests
mkdir -p artifacts/docling
node tools/e2e/docling-quality/scale-wasm.mjs artifacts/docling/scale.json tools/e2e/docling-quality/scale-baseline.json
