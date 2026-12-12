#!/usr/bin/env bash
# Compare payloads and symbols, then compile a consumer against the local package.
set -euo pipefail
cd "$(dirname "$0")/.."
# Exercise a stable candidate without changing the shared repository version.
requested=""
if [[ $# -ne 0 ]]; then
    if [[ $# -ne 2 || $1 != --version || ! $2 =~ ^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$ ]]; then
        echo 'Usage: tools/check-docling-package.sh [--version major.minor.patch]' >&2
        exit 2
    fi
    requested="$2"
fi
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
for run in first second; do
    dotnet build src/Dnet.Docling -c Release --no-incremental -p:DNET_CI_BUILD=true ${requested:+-p:DnetNetWasmVersion=$requested}
    dotnet pack src/Dnet.Docling -c Release --no-build -p:DNET_CI_BUILD=true ${requested:+-p:DnetNetWasmVersion=$requested} -o "$work/$run"
    for extension in nupkg snupkg; do
        unzip -q "$work/$run/"*."$extension" -d "$work/$run/$extension"
    done
done
for extension in nupkg snupkg; do
    diff -r -x _rels -x '*.psmdcp' "$work/first/$extension" "$work/second/$extension"
done
test -s "$work/first/nupkg/LICENSE.txt"
cmp src/Dnet.Docling/Adobe-CMaps-LICENSE.txt "$work/first/nupkg/Adobe-CMaps-LICENSE.txt"
test -s "$work/first/nupkg/README.md"
test -s "$work/first/nupkg/lib/net10.0/Dnet.Docling.xml"
test -s "$work/first/snupkg/lib/net10.0/Dnet.Docling.pdb"
version="$(sed -n 's:.*<version>\(.*\)</version>.*:\1:p' "$work/first/nupkg/Dnet.Docling.nuspec")"
test -n "$version"
if [[ -n "$requested" ]]; then test "$version" = "$requested"; fi
cat > "$work/Consumer.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType></PropertyGroup>
  <ItemGroup><PackageReference Include="Dnet.Docling" Version="$version" /></ItemGroup>
</Project>
EOF
cat > "$work/Program.cs" <<'EOF'
using Dnet.Docling;
var doc = DocumentConverter.Convert("# Test\n\nOne two"u8.ToArray(),"test.md");
var bpe = new BpeTokenizer(new[] { "12", "123", "1234" });
return doc.Chunk(1).Count == 2 && bpe.CountCl100K("1234") == 2 ? 0 : 1;
EOF
(
    cd "$work"
    # Use the installed .NET 10 targeting packs so the local package is the only feed.
    echo '{"sdk":{"version":"10.0.100","rollForward":"latestFeature"}}' > global.json
    dotnet restore Consumer.csproj --source "$work/first" --packages "$work/packages" -p:NuGetAudit=false
    dotnet run --project Consumer.csproj -c Release --no-restore
)
mkdir -p artifacts/packages
cp "$work/first/"*.*nupkg artifacts/packages/
echo "Dnet.Docling $version passed reproducibility and local package consumption checks."
