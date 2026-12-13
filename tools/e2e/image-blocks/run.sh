#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../../.."
out="${1:-$PWD/artifacts/image/blocks}"
mkdir -p "$out"
out="$(cd "$out" && pwd)"
filters=src/Dnet.Image.Parallel/Dnet.Image.Parallel.csproj
options=(-c Release --disable-build-servers -m:1)
dotnet publish "$filters" "${options[@]}" -p:DefineConstants=IMAGE_SCALAR_REFERENCE -o "$out/before"
dotnet publish "$filters" "${options[@]}" -p:ImageIccSimd=true -o "$out/simd"
dotnet publish "$filters" "${options[@]}" -o "$out/after"
dotnet publish tools/e2e/image-blocks/ImageBlocks.csproj "${options[@]}" -o "$out/bench"
node tools/e2e/image-blocks/measure.mjs "$out"
