#!/usr/bin/env bash
# Publishes the showcase (Release, AOT, wasm-opt -Oz) and runs the browser tests against the static files.
#   tests/Dnet.NetWasm.BrowserTests/run.sh                 Chromium
#   DNET_NETWASM_BROWSER=firefox tests/.../run.sh          another default browser (the smoke test always runs all three)
#   tests/.../run.sh --with-blazor <DnetBlazor checkout>   also start the Dnet.Blazor sample and compare computed styles
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$root"

blazor_repo=""
if [[ "${1:-}" == "--with-blazor" ]]; then
    blazor_repo="$(cd "$2" && pwd)"
    shift 2
fi

dotnet publish samples/Dnet.NetWasm.Showcase -c Release
dotnet build tests/Dnet.NetWasm.BrowserTests -c Release

pids=()
trap 'for p in "${pids[@]}"; do kill "$p" 2>/dev/null || true; done' EXIT
if [[ -n "$blazor_repo" ]]; then
    blazor_url=http://127.0.0.1:5101
    dotnet run --project "$blazor_repo/samples/Dnet.ClientSide/Dnet.App.ClientSide.csproj" --configuration Release \
        --no-launch-profile --urls "$blazor_url" > "${TMPDIR:-/tmp}/dnet-blazor-sample.log" 2>&1 &
    pids+=($!)
    for _ in {1..90}; do curl --fail --silent --max-time 2 "$blazor_url/" > /dev/null && break; sleep 1; done
    export DNET_BLAZOR_BASE_URL="$blazor_url"
fi

DNET_NETWASM_BROWSER_TESTS=true dotnet test tests/Dnet.NetWasm.BrowserTests -c Release --no-build "$@"
