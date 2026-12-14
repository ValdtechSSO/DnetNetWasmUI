#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."
node tools/check-third-party.mjs
node --test tools/e2e/image/lab/benchmark.test.mjs
python3 -B tools/e2e/image/lab/test_simd.py
dir="samples/DnetImageLab"
dotnet publish "$dir" -c Release
DNET_IMAGE_LAB=true DNET_NETWASM_PUBLISH_DIR="$PWD/$dir/bin/Release/net10.0-netwasm/publish" \
    dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --filter 'FullyQualifiedName~DnetImageLabTests|FullyQualifiedName~The_deployed_server_sends_the_tested_content_security_policy'
