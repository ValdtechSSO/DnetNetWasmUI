#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../../.."
node tools/e2e/image-extensions/check-catalog.mjs
site="$PWD/artifacts/image/extensions/site"
dotnet publish tools/e2e/image-extensions/ImageExtensions.csproj -c Release -o "$site"
dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --filter FullyQualifiedName~ImageExtensionBrowserTests \
    -e DNET_IMAGE_EXTENSIONS=true -e "DNET_NETWASM_PUBLISH_DIR=$site"
node tools/e2e/image-extensions/check-icc16.mjs
