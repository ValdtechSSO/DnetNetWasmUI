#!/usr/bin/env bash
# Build the Windows probe locally without implying a native or Adobe run.
set -euo pipefail
cd "$(dirname "$0")/../../.."
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
output="$PWD/artifacts/pdf/desktop"
mkdir -p "$output" "$work/kit/src/Dnet.Docling.Rendering"
dotnet run --project tools/e2e/pdf -c Release -- --desktop "$work/probe"
dotnet run --project tools/e2e/pdf -c Release --no-build -- --strategic "$work/kit/examples"
dotnet publish tools/e2e/pdf -c Release -r win-x64 --self-contained true \
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "$work/publish"
cp "$work/publish/PdfInterop.exe" "$work/publish/"*LICENSE.txt "$work/kit/"
cp "$work/probe/pro-windows.pdf" "$work/probe/"clipped*.pdf "$work/kit/"
cp src/Dnet.Docling.Rendering/{LiberationSansRegular.ttf,Liberation-LICENSE.txt} "$work/kit/src/Dnet.Docling.Rendering/"
cp LICENSE.txt tools/e2e/pdf/desktop.md "$work/kit/"
(
    cd "$work/kit"
    zip -qr "$work/Dnet.Pdf.Windows-x64.zip" .
    unzip -tq "$work/Dnet.Pdf.Windows-x64.zip"
)
mv "$work/Dnet.Pdf.Windows-x64.zip" "$output/"
(cd "$output" && shasum -a 256 Dnet.Pdf.Windows-x64.zip > Dnet.Pdf.Windows-x64.zip.sha256)
