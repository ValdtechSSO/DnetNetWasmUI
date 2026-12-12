#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../../.."
node tools/check-third-party.mjs
out="$PWD/artifacts/photon"
dotnet publish tools/e2e/photon/PhotonBench.csproj -c Release -o "$out/site"
if [[ -n "${DNET_PHOTON_BASELINE:-}" ]]; then
    mkdir -p "$out/site/before"
    cp -R "$DNET_PHOTON_BASELINE/browser" "$DNET_PHOTON_BASELINE/canvas.mjs" "$out/site/before/"
fi
DNET_PHOTON_BENCHMARK=true DNET_NETWASM_PUBLISH_DIR="$out/site" \
    dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --filter FullyQualifiedName~PhotonBenchmarkTests
echo "Photon reports: $out/results.json, $out/transfers.json, $out/editor-workflow.json"
