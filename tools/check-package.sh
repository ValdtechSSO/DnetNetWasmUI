#!/usr/bin/env bash
# Packs the UI, Dnet.Image and its optional extensions into artifacts/packages, lists their contents and publishes
# samples/Dnet.NetWasm.Minimal against the package (not the project), then reports its download size.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"
rm -rf artifacts/packages samples/Dnet.NetWasm.Minimal/obj/packages/dnet.netwasm*
dotnet pack src/Dnet.NetWasm -c Release -o artifacts/packages
dotnet pack src/Dnet.NetWasm.Themes -c Release -o artifacts/packages
dotnet pack src/Dnet.Image -c Release -o artifacts/packages
for extension in Advanced Drawing Typography ModernFormats ColorManagement Scene Animation Vector Pdf Gpu Gpu.Native; do
    dotnet pack "src/Dnet.Image.$extension" -c Release -o artifacts/packages
done
tools/check-image-extensions.sh artifacts/packages
dotnet pack src/Dnet.NetWasm.ImageEditor -c Release -o artifacts/packages
python3 tools/check-image-licenses.py artifacts/packages
for p in artifacts/packages/*.nupkg; do echo "== $p"; unzip -l "$p" | awk 'NR>3 {print $4}' | grep -v '^$' | grep -v -E '^(_rels|package)/|\[Content_Types\]'; done
# A reused MSBuild node keeps the previous package's generated asset list (same version and path), so the app would
# publish the old list. Shut the build servers down before publishing against the new package.
dotnet build-server shutdown >/dev/null
dotnet publish samples/Dnet.NetWasm.Minimal -c Release
publish=samples/Dnet.NetWasm.Minimal/bin/Release/net10.0-netwasm/publish
grep -q '_content/Dnet.NetWasm/assets/dnet-styles.css' "$publish/index.html" || { echo "index.html does not link dnet-styles.css" >&2; exit 1; }
test -f "$publish/_content/Dnet.NetWasm/assets/dnet-styles.css" || { echo "dnet-styles.css was not published" >&2; exit 1; }
# The port's own rules (ADR-0027), linked after Dnet.Blazor's bundle.
grep -q 'dnet-styles\.css" />[[:space:]]*<link rel="stylesheet" href="[^"]*_content/Dnet.NetWasm/assets/dnet-styles-netwasm\.css"' <(tr '\n' ' ' < "$publish/index.html") \
    || { echo "index.html does not link dnet-styles-netwasm.css after dnet-styles.css" >&2; exit 1; }
test -f "$publish/_content/Dnet.NetWasm/assets/dnet-styles-netwasm.css" || { echo "dnet-styles-netwasm.css was not published" >&2; exit 1; }
# The Minimal budget: 170 KiB approved on 2026-12-06, raised to 180 KiB on 2026-12-07 and to 185 KiB on 2026-12-18
# (docs/migration/performance.md, notes 11 and 13).
node tools/size-report.mjs "$publish" --budget 185
