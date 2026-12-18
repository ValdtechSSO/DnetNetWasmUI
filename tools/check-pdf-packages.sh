#!/usr/bin/env bash
# CI supplies the image and Docling packages it already checked. Standalone runs build all seven.
set -euo pipefail
cd "$(dirname "$0")/.."
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
version="$(sed -n 's:.*<DnetNetWasmVersion>\(.*\)</DnetNetWasmVersion>.*:\1:p' Directory.Build.props)"
test -n "$version"
projects=(Dnet.Docling.Rendering Dnet.Pdf Dnet.Pdf.Rendering Dnet.Pdf.Jint)
feed=artifacts/pdf/packages
mkdir -p "$work/first"
if [[ $# == 0 ]]; then
    projects+=(Dnet.Image Dnet.Image.ColorManagement Dnet.Docling)
elif [[ $# == 2 && $1 == --feed ]]; then
    feed="$2"
    for id in Dnet.Image Dnet.Image.ColorManagement Dnet.Docling; do
        cp "$feed/$id.$version."{nupkg,snupkg} "$work/first/"
    done
else
    echo "Usage: $0 [--feed existing-ci-feed]" >&2
    exit 2
fi
options=(-c Release --artifacts-path "$work/build" -p:DNET_CI_BUILD=true)
for pass in first second; do
    dotnet build src/Dnet.Pdf.Rendering "${options[@]}" --no-incremental
    dotnet build src/Dnet.Pdf.Jint "${options[@]}"
    for id in "${projects[@]}"; do
        dotnet pack "src/$id" "${options[@]}" --no-build -o "$work/$pass"
        for ext in nupkg snupkg; do
            mkdir -p "$work/$pass/payload/$id/$ext"
            unzip -q "$work/$pass/$id.$version.$ext" -d "$work/$pass/payload/$id/$ext"
        done
    done
done
diff -r -x _rels -x '*.psmdcp' "$work/first/payload" "$work/second/payload"
python3 tools/check-pdf-packages.py "$work/first" "$version"
for rendering in false true; do
    consumer="$work/consumer-$rendering"
    mkdir "$consumer"
    cp tools/e2e/pdf-consumer/{Consumer.csproj,Program.cs} "$consumer/"
    (
        cd "$consumer"
        echo '{"sdk":{"version":"10.0.100","rollForward":"latestFeature"}}' > global.json
        args=(-p:PdfVersion="$version" -p:WithRendering="$rendering")
        dotnet restore --packages "$consumer/cache" --source "$work/first" -p:NuGetAudit=false "${args[@]}"
        dotnet run -c Release --no-restore "${args[@]}"
    )
done
mkdir -p "$feed"
for id in "${projects[@]}"; do
    cp "$work/first/$id.$version."{nupkg,snupkg} "$feed/"
done
echo "Dnet.Pdf $version passed clean builds and two isolated consumers in $feed."
