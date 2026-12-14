#!/usr/bin/env bash
# Copies samples/Dnet.NetWasm.Examples (the guides' examples) to a temporary folder outside the repository, builds and publishes it
# against the packages in artifacts/packages, as an external app would (no repository props, no project references), serves it and
# runs ExternalConsumerTests on it in Chromium and WebKit under the documented Content Security Policy.
# Pack first: tools/check-package.sh (or dotnet pack the four packages into artifacts/packages).
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"
version="$(sed -n 's:.*<DnetNetWasmVersion>\(.*\)</DnetNetWasmVersion>.*:\1:p' Directory.Build.props)"
for package in Dnet.NetWasm Dnet.NetWasm.Themes Dnet.Image Dnet.NetWasm.ImageEditor; do
    test -f "artifacts/packages/$package.$version.nupkg" || { echo "artifacts/packages/$package.$version.nupkg is missing: run tools/check-package.sh" >&2; exit 1; }
done

work="$(mktemp -d "${TMPDIR:-/tmp}/dnet-external-consumer.XXXXXX")"
server=""
cleanup() { [[ -n "$server" ]] && kill "$server" 2>/dev/null || true; rm -rf "$work"; }
trap cleanup EXIT

app="$work/app"
mkdir -p "$app"
(cd samples/Dnet.NetWasm.Examples && tar --exclude=bin --exclude=obj -cf - .) | (cd "$app" && tar -xf -)
if git -C "$app" rev-parse --show-toplevel >/dev/null 2>&1; then echo "$app is inside a git repository" >&2; exit 1; fi
cat > "$app/nuget.config" <<CONFIG
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="$root/artifacts/packages" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local"><package pattern="Dnet.NetWasm*" /><package pattern="Dnet.Image" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
CONFIG

# A reused MSBuild node can keep another package's generated asset list (same version): start clean.
dotnet build-server shutdown >/dev/null
(cd "$app" && dotnet publish -c Release -nologo -v minimal)
publish="$app/bin/Release/net10.0-netwasm/publish"
grep -q '_content/Dnet.NetWasm/assets/dnet-styles.css' "$publish/index.html" || { echo "index.html does not link dnet-styles.css" >&2; exit 1; }
test ! -d "$publish/_content/Dnet.NetWasm.ImageEditor/photon" || { echo "Unexpected original Photon assets" >&2; exit 1; }
cmp src/Dnet.Image.Worker/NETWASM-NOTICES.txt "$publish/_content/Dnet.NetWasm.ImageEditor/notices/Dnet.Image/NETWASM-NOTICES.txt"
for notice in LICENSE.md LICENSE-image-MIT README-IJG.txt THIRD-PARTY-NOTICES.md; do
    asset="$notice"
    if [[ "$notice" == LICENSE-image-MIT ]]; then asset="$notice.txt"; fi
    cmp "src/Dnet.Image/$notice" "$publish/_content/Dnet.NetWasm.ImageEditor/notices/Dnet.Image/$asset"
done

cmp src/Dnet.Image.Gpu/image-gpu.mjs "$publish/_content/Dnet.NetWasm.ImageEditor/gpu/image-gpu.mjs"
for asset in layer-session.mjs Dnet.Image.EditorLayers.mjs Dnet.Image.EditorLayers.raw-adapter.mjs Dnet.Image.EditorLayers.wasm netwasm.page.mjs deployment.json interop.json runtime-layout.json; do
    test -f "$publish/_content/Dnet.NetWasm.ImageEditor/layers/$asset" || { echo "Missing editor layer asset $asset" >&2; exit 1; }
done

for asset in dispatch.mjs Dnet.Image.Worker.raw-adapter.mjs Dnet.Image.Worker.wasm deployment.json interop.json runtime-layout.json; do
    test -f "$publish/_content/Dnet.NetWasm.ImageEditor/worker/$asset" || { echo "Missing editor worker asset $asset" >&2; exit 1; }
done

port="$(python3 -c 'import socket; s = socket.socket(); s.bind(("127.0.0.1", 0)); print(s.getsockname()[1]); s.close()')"
SERVE_QUIET=1 python3 tools/e2e/serve_static.py "$publish" "$port" > /dev/null 2>&1 &
server=$!
for _ in {1..50}; do curl --fail --silent --max-time 1 "http://127.0.0.1:$port/" > /dev/null && break; sleep 0.2; done

dotnet build tests/Dnet.NetWasm.BrowserTests -c Release -nologo -v quiet
DNET_NETWASM_EXTERNAL_URL="http://127.0.0.1:$port" dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --no-build \
    --filter "FullyQualifiedName~ExternalConsumerTests" "$@"
echo "External consumer: built outside the repository from the $version packages; the guides' examples pass in Chromium and WebKit."
