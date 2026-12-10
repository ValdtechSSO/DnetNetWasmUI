#!/usr/bin/env bash
# Records the trace viewer's sample trace: runs the Storefront workload for 2.5 s with EventPipe writing a .nettrace file (CPU
# samples and the runtime's events, allocation ticks included), then gzips it into the trace viewer's wwwroot.
#   tools/Dnet.NetWasm.TraceSample/record.sh [seconds] [output.nettrace]
# The trace differs from run to run (it is a recording), so commit a new one only when the viewer needs different content.
# With an output path the trace goes there as it is, not gzipped, and the bundled sample is left alone: the trace engine
# benchmark (tools/e2e/trace-engine/run.sh) records its long trace that way.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
seconds="${1:-2.5}"
output="${2:-}"
out="$(mktemp -d)"
trap 'rm -rf "$out"' EXIT

dotnet build "$root/tools/Dnet.NetWasm.TraceSample" -c Release -o "$out/app" --nologo -v quiet
DOTNET_EnableEventPipe=1 \
DOTNET_EventPipeOutputPath="$out/storefront.nettrace" \
DOTNET_EventPipeConfig='Microsoft-DotNETCore-SampleProfiler:0:5,Microsoft-Windows-DotNETRuntime:4c14fccbd:5' \
DOTNET_EventPipeCircularMB=1024 \
    dotnet "$out/app/Storefront.dll" "$seconds"

if [ -n "$output" ]; then
    mkdir -p "$(dirname "$output")"
    mv "$out/storefront.nettrace" "$output"
    echo "Wrote $output ($(wc -c < "$output") bytes)"
    exit 0
fi

target="$root/samples/Dnet.NetWasm.TraceViewer/wwwroot/traces/storefront.nettrace.gz"
gzip -9 -c "$out/storefront.nettrace" > "$target"
echo "Wrote $target ($(wc -c < "$out/storefront.nettrace") bytes raw, $(wc -c < "$target") gzipped)"
