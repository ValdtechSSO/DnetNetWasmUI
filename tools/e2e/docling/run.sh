#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../../.."
dotnet publish tools/e2e/docling/DoclingSmoke.csproj -c Release -o artifacts/docling/site
dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --filter FullyQualifiedName~DoclingBrowserTests \
    -e DNET_DOCLING_TESTS=true -e "DNET_NETWASM_PUBLISH_DIR=$PWD/artifacts/docling/site"
