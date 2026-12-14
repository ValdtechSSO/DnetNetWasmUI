#!/usr/bin/env bash
# Packs the packages twice from clean rebuilds (CI paths, deterministic compiler) and compares what they contain:
# assemblies, symbols, XML docs, assets, generated targets and nuspec must be byte-identical. NuGet's zip timestamps and the
# random part ids of _rels/.rels and the .psmdcp file differ by design and are left out.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
projects=(src/Dnet.NetWasm src/Dnet.NetWasm.Themes src/Dnet.Image src/Dnet.NetWasm.ImageEditor)
projects+=(src/Dnet.Image.{Advanced,Drawing,Typography,ModernFormats,ColorManagement,Scene,Animation,Vector,Pdf,Gpu,Gpu.Native})
for run in a b; do
    for project in "${projects[@]}"; do
        dotnet build "$project" -c Release --no-incremental -p:DNET_CI_BUILD=true -v quiet -nologo >/dev/null
        dotnet pack "$project" -c Release --no-build -p:DNET_CI_BUILD=true -o "$work/$run/packages" -v quiet -nologo >/dev/null
    done
    for package in "$work/$run/packages"/*; do
        mkdir -p "$work/$run/extracted/$(basename "$package")"
        unzip -q "$package" -d "$work/$run/extracted/$(basename "$package")"
    done
    find "$work/$run/extracted" -name '*.psmdcp' -delete
    find "$work/$run/extracted" -path '*/_rels/*' -delete
done
if diff -r "$work/a/extracted" "$work/b/extracted" >/dev/null; then
    echo "Reproducible: $(find "$work/a/extracted" -type f | wc -l | tr -d ' ') files in $(ls "$work/a/packages" | wc -l | tr -d ' ') packages are identical across two clean builds."
else
    diff -rq "$work/a/extracted" "$work/b/extracted" >&2 || true
    echo "The packages differ between two clean builds." >&2
    exit 1
fi
