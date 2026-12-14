#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../../.."
dotnet publish tools/e2e/indexeddb -c Release
DNET_INDEXEDDB_TESTS=true DNET_NETWASM_PUBLISH_DIR="$PWD/tools/e2e/indexeddb/bin/Release/net10.0-netwasm/publish" \
    dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --filter FullyQualifiedName~DnetIndexedDb
