#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../../.."
site="$PWD/artifacts/image-addons/site"
dotnet publish tools/e2e/image-addons -c Release -o "$site" "$@"
dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --filter FullyQualifiedName~ImageAddonBrowserTests \
    -e DNET_IMAGE_ADDONS=true -e "DNET_NETWASM_PUBLISH_DIR=$site"
