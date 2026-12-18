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
    dotnet build src/Dnet.Docling -c Release --artifacts-path "$work/build" --no-incremental -p:DNET_CI_BUILD=true ${requested:+-p:DnetNetWasmVersion=$requested}
    dotnet pack src/Dnet.Docling -c Release --artifacts-path "$work/build" --no-build -p:DNET_CI_BUILD=true ${requested:+-p:DnetNetWasmVersion=$requested} -o "$work/$run"
    for extension in nupkg snupkg; do
        unzip -q "$work/$run/"*."$extension" -d "$work/$run/$extension"
    done
done
for extension in nupkg snupkg; do
    diff -r -x _rels -x '*.psmdcp' "$work/first/$extension" "$work/second/$extension"
done
test -s "$work/first/nupkg/LICENSE.txt"
cmp src/Dnet.Docling/Adobe-CMaps-LICENSE.txt "$work/first/nupkg/Adobe-CMaps-LICENSE.txt"
cmp src/Dnet.Docling/PDFjs-LICENSE.txt "$work/first/nupkg/PDFjs-LICENSE.txt"
cmp src/Dnet.Docling/Python-LICENSE.txt "$work/first/nupkg/Python-LICENSE.txt"
test -s "$work/first/nupkg/README.md"
test -s "$work/first/nupkg/lib/net10.0/Dnet.Docling.xml"
test -s "$work/first/snupkg/lib/net10.0/Dnet.Docling.pdb"
version="$(sed -n 's:.*<version>\(.*\)</version>.*:\1:p' "$work/first/nupkg/Dnet.Docling.nuspec")"
test -n "$version"
if [[ -n "$requested" ]]; then test "$version" = "$requested"; fi
if [[ -z "$requested" || "$requested" = 1.0.0 || "$requested" = 1.1.0 ]]; then
    dotnet run --project tools/Dnet.NetWasm.ApiReference -c Release -- --contract \
        "$work/first/nupkg/lib/net10.0/Dnet.Docling.dll" "$work/contract.txt"
    baseline=tools/e2e/docling-quality/api-1.0.txt
    if [[ "$requested" != 1.0.0 ]]; then
        # The unreleased 1.1 surface is exactly 1.0 plus three read-only properties:
        # PdfArchiveProof.SignatureAlgorithm and CertificateDigest, and DocumentPaint.AlphaIsShape.
        # Derive it from the frozen baseline, independently of the built DLL.
        awk '
            /^Dnet[.]Docling public / {
                proof = ($0 == "Dnet.Docling public sealed record PdfArchiveProof")
                paint = ($0 == "Dnet.Docling public struct DocumentPaint : IEquatable<DocumentPaint>")
            }
            paint && $0 == "    public double Opacity { get; init; }" {
                print "    public bool AlphaIsShape { get; }"
                added++
            }
            proof && $0 == "    public int RsaBits { get; init; }" {
                print
                print "    public string CertificateDigest { get; }"
                added++
                next
            }
            proof && $0 == "    public string SignatureName { get; init; }" {
                print "    public string SignatureAlgorithm { get; }"
                added++
            }
            { print }
            END { if (added != 3) exit 1 }
        ' "$baseline" > "$work/expected-1.1.txt"
        baseline="$work/expected-1.1.txt"
    fi
    diff -u "$baseline" "$work/contract.txt"
fi
mkdir "$work/consumer"
cat > "$work/consumer/Consumer.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType></PropertyGroup>
  <ItemGroup><PackageReference Include="Dnet.Docling" Version="$version" /></ItemGroup>
</Project>
EOF
cat > "$work/consumer/Program.cs" <<'EOF'
using Dnet.Docling;
var doc = DocumentConverter.Convert("# Test\n\nOne two"u8.ToArray(),"test.md");
if (doc.ToDoclingMarkdown() != doc.ToMarkdown()) return 1;
using var output = new System.IO.MemoryStream();
doc.WriteJson(output,true);
if (System.Text.Encoding.UTF8.GetString(output.ToArray()) != doc.ToJson(true)) return 1;
var gfm = DocumentConverter.Convert("~~caf&eacute;~~"u8.ToArray(),"example.md");
if (gfm.ToTrustedGfmHtml() != "<p><del>café</del></p>") return 1;
var bpe = new BpeTokenizer(new[] { "12", "123", "1234" });
var expected = new System.Version(args[0].Split('-')[0]);
var version = typeof(DocumentConverter).Assembly.GetName().Version;
return version != null && version.ToString(3) == expected.ToString(3) && doc.Chunk(1).Count == 2 && bpe.CountCl100K("1234") == 2 && bpe.CountO200K("1234") == 2 ? 0 : 1;
EOF
(
    cd "$work/consumer"
    # Use the installed .NET 10 targeting packs so the local package is the only feed.
    echo '{"sdk":{"version":"10.0.100","rollForward":"latestFeature"}}' > global.json
    dotnet restore Consumer.csproj --source "$work/first" --packages "$work/packages" -p:NuGetAudit=false
    dotnet run --project Consumer.csproj -c Release --no-restore -- "$version"
)
mkdir -p artifacts/packages
cp "$work/first/"*.*nupkg artifacts/packages/
echo "Dnet.Docling $version passed reproducibility and local package consumption checks."
