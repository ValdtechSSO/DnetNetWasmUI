#!/usr/bin/env bash
# The trace engine comparison in one command: publishes the engine for NetWasm (AOT) and for Blazor WebAssembly (interpreter and
# AOT), records the long trace if it is not there yet, and runs bench.mjs on the bundled sample and on the long trace.
#   tools/e2e/trace-engine/run.sh [bench.mjs options, e.g. --runs 20]
# Needs the pinned .NET SDK with the wasm-tools workload (dotnet workload install wasm-tools) for the AOT publish, Node.js and
# Playwright's Chromium (tests/Dnet.NetWasm.BrowserTests/run.sh installs it). TRACE_ENGINE_DOTNET names another dotnet for the two
# Blazor publishes, for an SDK copy that has the workload when the system one does not. TRACE_ENGINE_SECONDS (90) is the long
# trace's length; delete artifacts/trace-engine/storefront-<seconds>s.nettrace to record a new one.
# The tables go to the terminal and to artifacts/trace-engine/report.md, every sample to results.json next to it.
set -euo pipefail
root="$(cd "$(dirname "$0")/../../.." && pwd)"
cd "$root"
out="$root/artifacts/trace-engine"
blazor_dotnet="${TRACE_ENGINE_DOTNET:-dotnet}"
seconds="${TRACE_ENGINE_SECONDS:-90}"
long="$out/storefront-${seconds}s.nettrace"

dotnet publish samples/TraceViewer.Engine -c Release -o "$out/netwasm" --nologo -v quiet
# WasmBuildNative=false keeps the runtime Microsoft ships (what a publish without the workload gives), as in the grid comparison.
"$blazor_dotnet" publish tools/e2e/trace-engine/blazor -c Release -p:WasmBuildNative=false \
    -p:IntermediateOutputPath=obj/interpreter/ -o "$out/blazor-interpreter" --nologo -v quiet
"$blazor_dotnet" publish tools/e2e/trace-engine/blazor -c Release -p:RunAOTCompilation=true \
    -p:IntermediateOutputPath=obj/aot/ -o "$out/blazor-aot" --nologo -v quiet

[ -f "$long" ] || tools/Dnet.NetWasm.TraceSample/record.sh "$seconds" "$long"

node tools/e2e/trace-engine/bench.mjs \
    --build "NetWasm AOT=netwasm:$out/netwasm" \
    --build "Blazor WASM, default Release=blazor:$out/blazor-interpreter" \
    --build "Blazor WASM, AOT=blazor:$out/blazor-aot" \
    --trace samples/Dnet.NetWasm.TraceViewer/wwwroot/traces/storefront.nettrace.gz \
    --trace "$long" \
    --out "$out" "$@"
