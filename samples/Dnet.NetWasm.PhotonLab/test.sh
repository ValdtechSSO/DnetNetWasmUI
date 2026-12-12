#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."
node tools/check-third-party.mjs
node --test tools/e2e/photon/lab/benchmark.test.mjs
dir="samples/Dnet.NetWasm.PhotonLab"
dotnet publish "$dir" -c Release
DNET_PHOTON_LAB=true DNET_NETWASM_PUBLISH_DIR="$PWD/$dir/bin/Release/net10.0-netwasm/publish" \
    dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --filter 'FullyQualifiedName~PhotonLabTests|FullyQualifiedName~The_deployed_server_sends_the_tested_content_security_policy'
