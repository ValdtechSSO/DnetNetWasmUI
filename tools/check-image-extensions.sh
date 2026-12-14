#!/usr/bin/env bash
# Resolve each desktop extension with only its declared Dnet.Image dependencies.
set -euo pipefail
cd "$(dirname "$0")/.."
feed="${1:-artifacts/packages}"
version="$(sed -n 's:.*<DnetNetWasmVersion>\(.*\)</DnetNetWasmVersion>.*:\1:p' Directory.Build.props)"
work="$(mktemp -d "${TMPDIR:-/tmp}/image-consumers.XXXXXXXX")"
trap 'rm -rf "$work"' EXIT
cp global.json "$work"
# SDK 11 can resolve the .NET 10 reference packs through NuGet. Reuse just
# those SDK inputs from the preceding pack, keeping all Photon caches isolated.
cache="$(dotnet nuget locals global-packages --list | sed 's/^global-packages: //')"
mkdir "$work/framework"
for ref in "$cache"/microsoft.{netcore,aspnetcore}.app.ref/10.*/*.nupkg; do
    if [[ -f "$ref" ]]; then ln -s "$ref" "$work/framework/"; fi
done
for extension in Advanced Drawing Typography ColorManagement ModernFormats Pdf Scene Animation Vector Gpu.Native; do
    app="$work/$extension"
    mkdir -p "$app/feed"
    cp "$feed/Dnet.Image.$version.nupkg" "$feed/Dnet.Image.$extension.$version.nupkg" "$app/feed/"
    cat > "$app/Consumer.csproj" <<PROJECT
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <UseAppHost>false</UseAppHost>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Dnet.Image.$extension" Version="[$version]" />
  </ItemGroup>
</Project>
PROJECT
    setup=""
    case "$extension" in
        Scene)
            cp "$feed"/Dnet.Image.{Drawing,Typography}."$version".nupkg "$app/feed/"
            setup='var r = new SceneRecorder(3, 2);
r.FillRectangle(0, 0, 1, 1, new Rgba(19, 0, 0, 255));
var layers = new SceneLayers(3, 2);
layers.Add(new SceneLayer(ImageScene.Deserialize(r.Finish().Serialize())));'
            check='layers.Update().Width == 3 && layers.Pixels[0] == 19' ;;
        Gpu.Native)
            cp "$feed"/Dnet.Image.{Drawing,Scene,Typography}."$version".nupkg "$app/feed/"
            cp "$cache"/brew.wgpu/29.0.0.5/brew.wgpu.29.0.0.5.nupkg "$app/feed/"
            setup='var image = new RgbaImage([1, 2, 3, 80], 1, 1);
var result = new GpuPipeline().Invert().Run(image, GpuBackend.Cpu);'
            check='result.Backend == GpuBackend.Cpu && result.Image.Pixels[0] == 254 && result.Image.Pixels[3] == 80' ;;
        Animation)
            cp "$feed"/Dnet.Image.{Drawing,Scene,Typography}."$version".nupkg "$app/feed/"
            setup='var animation = LottieAnimation.Parse("{\"w\":8,\"h\":8,\"ip\":0,\"op\":15,\"fr\":30,\"layers\":[]}");'
            check='animation.Frame(2).Width == 8' ;;
        Vector)
            cp "$feed"/Dnet.Image.{Drawing,Scene,Typography}."$version".nupkg "$app/feed/"
            setup='var scene = SvgDocument.Parse("<svg viewBox=\"0 0 2 2\"><rect width=\"2\" height=\"2\" fill=\"red\"/></svg>");'
            check='SvgDocument.Parse(scene.ToSvg()).Render().Pixels[0] == 255' ;;
        Pdf)
            cp "$feed"/Dnet.Image.{Drawing,Scene,Typography}."$version".nupkg "$app/feed/"
            setup='var pdf = new PdfDocument();
pdf.AddPage(new RgbaImage(new byte[] { 1, 2, 3, 4 }, 1, 1));
var recorder = new Dnet.Image.Scene.SceneRecorder(100, 30);
recorder.DrawText("Café", 2, 20, 14, new Rgba(0, 0, 0, 255));
pdf.AddPage(recorder.Finish());'
            check='pdf.PageCount == 2 && System.Text.Encoding.ASCII.GetString(pdf.Encode()).Contains("/ToUnicode")' ;;
        Advanced)
            setup='ushort[] rgba = [101, 202, 303, 65535, 999, 512, 333, 4444];
AdvancedImage.Morphology(rgba, 2, 1, MorphologyOperation.Dilate);
if (rgba[0] != 999 || rgba[3] != 65535) return 1;
byte[] small = [1, 1, 1, 123, 2, 2, 2, 255];
AdvancedImage.EqualizeHistogram(small, 2, 1);
using var target = new System.IO.MemoryStream();
ImageStreaming.TransformRaw8(new System.IO.MemoryStream(small), target, 2, 1);
var chain = new ImagePipeline8().Invert();
var source = new RgbaImage(small, 2, 1);
using var encoded = new System.IO.MemoryStream();
ImageStreaming.TransformWebP8(new System.IO.MemoryStream(source.GetBytesWebP()), encoded, chain.Apply);
if (ImageDocument.Load(encoded.ToArray())[0].Image.Pixels[0] != 255) return 1;
ImageStreaming.TransformJpeg8(new System.IO.MemoryStream(source.GetBytesJpeg(90)), System.IO.Stream.Null, chain.Apply);
var tiff = new ImageDocument(source).Encode(ImageFileFormat.Tiff);
ImageStreaming.TransformTiff8(new System.IO.MemoryStream(tiff), System.IO.Stream.Null, chain.Apply);'
            check='small[0] == 0 && small[4] == 255 && AdvancedImage.Compare(small, target.ToArray(), 2, 1).Ssim == 1' ;;
        Drawing)
            setup='var wide = DrawingCanvas.Create16(2, 1);
wide.FillRectangle(0, 0, 2, 1, new Rgba64(33, 405, 2321));
if (wide.Snapshot16()[2] != 2321) return 1;
var canvas = new DrawingCanvas(2, 1);
var brush = DrawingBrush.Linear(0, 0, 2, 0, new(0, new Rgba(255,0,0,255)), new(1, new Rgba(0,0,255,255)));
canvas.FillPath(DrawingPath.ParseSvg("M0 0H2V1H0Z"), brush);'
            check='canvas.Snapshot().Pixels[0] == 191' ;;
        Typography)
            cp src/Dnet.Image/Roboto-Regular.ttf "$app/font.ttf"
            setup='var face = FontFace.Load(System.IO.File.ReadAllBytes("font.ttf"));
var style = new TextStyle(16, new Rgba(255,255,255,255)) { Font = face, OpenTypeKerning = true, Colour16 = new Rgba64(333, 212, 110) };
if (Paragraph.Layout("AV", 60, style).Render16().Length == 0) return 1;
var layout = Paragraph.Layout("Café Café", 40, style);'
            check='layout.Lines.Length == 2 && System.MemoryExtensions.Contains(layout.Render().Pixels, (byte)255)' ;;
        ColorManagement)
            setup='var source = new ImageDocument(new RgbaImage([255,0,0,128], 1, 1));
var png = ColorExport.Encode(source, ImageFileFormat.Png, IccProfile.DisplayP3);
var wide = new RgbTransform16(IccProfile.Srgb, IccProfile.LinearSrgb).Apply([32768, 0, 65535, 12345]);
if (wide[0] < 14000 || wide[0] > 14100 || wide[3] != 12345) return 1;
var perceptual = new IccTransform(IccProfile.Srgb.Bytes, IccProfile.DisplayP3.Bytes, IccIntent.Perceptual);
if (perceptual.Apply16([0, 2048, 4096, 921], true)[3] != 921) return 1;
var output = ImageDocument.Load(png);'
            check='output[0].Image.Pixels[0] == 234 && IccProfile.FromMetadata(output.Metadata).Description == "Display P3"' ;;
        ModernFormats)
            cp tools/e2e/image-extensions/fixtures/lossless-rgba8.{avif,heic,jxl} "$app/"
            cp tools/e2e/image-extensions/fixtures/hdr/lossless-rgba16.jxl "$app/"
            setup='var wide = ModernImage.Decode16(System.IO.File.ReadAllBytes("lossless-rgba16.jxl"));
var hdr = new ImageDocumentFloat([new ImageFrameFloat([203, 19, 810, 1], 1, 1)]);
if (!hdr.Adjust(-1).ToHdr16().IsHdr || hdr.ToneMapToSrgb16(ToneMapper.Hable).IsHdr) return 1;
var full = ModernImage.Decode16(ModernImage.Encode16(wide, ModernFormat.JpegXl));
if (full.BitDepth != 16 || !System.MemoryExtensions.SequenceEqual(full[0].Pixels, wide[0].Pixels)) return 1;
var input = new ImageDocument(new RgbaImage([100,20,30,122], 1, 1));
var webp = ModernImage.EncodeWebP(input, 85);
if (ModernImage.DecodeWebP(webp)[0].Image.Pixels[3] != 122) return 1;
var edited = wide.Levels(0, 65535, 1.1).Curves([new(0, 3), new(65535, 65530)]);
edited = edited.Rotate(90).Resize(7, 5).Sharpen();
var layer = edited.HueRotateHsv(0.125).SelectiveLighten(new Rgb16(31001, 23002, 47003), 0.1);
edited = edited.Blend(layer, "soft_light");
edited = edited.Filter("firenze").FrostedGlass().Dither(12);
if (edited.Width != 7 || edited.Height != 5) return 1;
edited = edited.AlterRedChannel(3).Grayscale().PinkNoise(() => 0.25).DrawText("A", 0, 0, 5);
var copy = ModernImage.Base64ToImage16(System.Convert.ToBase64String(ModernImage.Encode16(edited, ModernFormat.JpegXl)));
if (!System.MemoryExtensions.SequenceEqual(copy[0].Pixels, edited[0].Pixels)) return 1;
if (copy.Histogram().Red.Length != 65536) return 1;
var chain = new ImagePipeline16(copy).Invert().Invert();
if (!System.MemoryExtensions.SequenceEqual(chain.Apply(copy)[0].Pixels, copy[0].Pixels)) return 1;
foreach (var format in new[] { ImageFileFormat.Png, ImageFileFormat.Apng, ImageFileFormat.Tiff })
{
    var raster = ImageDocument16.Load(edited.Encode(format, stripMetadata: true));
    if (raster.BitDepth != 16 || !System.MemoryExtensions.SequenceEqual(raster[0].Pixels, edited[0].Pixels)) return 1;
}
foreach (var extension in new[] { "avif", "heic", "jxl" })
{
    var bytes = System.IO.File.ReadAllBytes("lossless-rgba8." + extension);
    var image = ModernImage.Decode(bytes);
    var output = ModernImage.Encode(image, ModernImage.Detect(bytes));
    if (!System.MemoryExtensions.SequenceEqual(image[0].Image.Pixels, ModernImage.Decode(output)[0].Image.Pixels)) return 1;
    if (image.Width != 12 || image.Height != 9 || image[0].Image.Pixels.Length != 432) return 1;
}'
            check='ModernImage.Detect(JpegXlContainer.Pack([255,10,1], new ImageMetadata())) == ModernFormat.JpegXl' ;;
    esac
    cat > "$app/Program.cs" <<CS
using Dnet.Image;
using Dnet.Image.$extension;
$setup
return $check ? 0 : 1;
CS
    (
        cd "$app"
        dotnet restore --packages "$app/packages" --source "$app/feed" --source "$work/framework"
        dotnet run -c Release --no-restore
        echo "Dnet.Image.$extension passed in isolation"
    )
done
