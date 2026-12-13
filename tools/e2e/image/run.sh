#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../../.."
node tools/check-third-party.mjs
out="$PWD/artifacts/image"
dotnet publish tools/e2e/image/ImageBench.csproj -c Release -o "$out/site"
if [[ -n "${DNET_IMAGE_BASELINE:-}" ]]; then
    mkdir -p "$out/site/before"
    cp -R "$DNET_IMAGE_BASELINE/browser" "$DNET_IMAGE_BASELINE/canvas.mjs" "$out/site/before/"
fi
DNET_IMAGE_BENCHMARK=true DNET_NETWASM_PUBLISH_DIR="$out/site" \
    dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --filter FullyQualifiedName~ImageBenchmarkTests
echo "Dnet.Image reports: $out/results.json, $out/transfers.json, $out/editor-workflow.json"
