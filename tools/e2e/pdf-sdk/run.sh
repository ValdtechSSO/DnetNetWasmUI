#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../../.."
output="$PWD/artifacts/pdf/sdk"
mkdir -p "$output"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
dotnet publish src/Dnet.Pdf.Web -c Release -o "$work/publish"
python3 tools/e2e/pdf-sdk/pack.py "$work/publish" "$work/site" "$output/Dnet.Pdf.Web.zip"
dotnet run --project tools/e2e/pdf -c Release -- --strategic "$work/fixtures"
cp "$work/fixtures/original.pdf" tools/e2e/pdf-sdk/{index,reviewer}.html "$work/site/"
export DNET_PDF_SDK=true DNET_NETWASM_PUBLISH_DIR="$work/site"
dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --filter FullyQualifiedName~PdfSdkTests
