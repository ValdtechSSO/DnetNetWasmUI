#!/usr/bin/env bash
# Packs Dnet.NetWasm and Dnet.NetWasm.Themes into artifacts/packages, lists their contents and publishes
# samples/Dnet.NetWasm.Minimal against the package (not the project), then reports its download size.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"
rm -rf artifacts/packages samples/Dnet.NetWasm.Minimal/obj/packages/dnet.netwasm*
dotnet pack src/Dnet.NetWasm -c Release -o artifacts/packages
dotnet pack src/Dnet.NetWasm.Themes -c Release -o artifacts/packages
for p in artifacts/packages/*.nupkg; do echo "== $p"; unzip -l "$p" | awk 'NR>3 {print $4}' | grep -v '^$' | grep -v -E '^(_rels|package)/|\[Content_Types\]'; done
dotnet publish samples/Dnet.NetWasm.Minimal -c Release
publish=samples/Dnet.NetWasm.Minimal/bin/Release/net10.0-netwasm/publish
grep -q '_content/Dnet.NetWasm/assets/dnet-styles.css' "$publish/index.html" || { echo "index.html does not link dnet-styles.css" >&2; exit 1; }
test -f "$publish/_content/Dnet.NetWasm/assets/dnet-styles.css" || { echo "dnet-styles.css was not published" >&2; exit 1; }
node tools/size-report.mjs "$publish"
