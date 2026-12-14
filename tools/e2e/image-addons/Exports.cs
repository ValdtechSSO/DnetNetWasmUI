using System;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Dnet.Image;
using Dnet.Image.Gpu;
using Dnet.Image.Pdf;
using Dnet.Image.Vector;
using Dnet.Image.Scene;
using Dnet.Image.Drawing;
using Dnet.Image.Typography;

public static class Exports
{
    [JSExport("variableColour")]
    public static byte[] VariableColour(byte[] bytes)
    {
        var face = FontFace.Load(bytes, new System.Collections.Generic.Dictionary<string,float>{{"wght",900}},1);
        return Paragraph.Layout("😀",96,new TextStyle(72,new Rgba(0,0,255,255)){Font=face}).Render().Pixels.ToArray();
    }

    [JSExport("animation")]
    public static byte[] Animation()
    {
        var clip = Dnet.Image.Animation.LottieAnimation.Parse("""
            {"w":32,"h":8,"ip":0,"op":20,"fr":10,"layers":[{"ty":4,
             "ks":{"p":{"k":[{"t":0,"s":[4,4]},{"t":10,"s":[24,4]}]}},
             "shapes":[{"ty":"rc","s":{"k":[6,6]}},{"ty":"fl","c":{"k":[1,0,0]}}]}]}
            """);
        var path = PathBoolean.CombineContours("M0 4Q4 -4 8 4V8H0Z", "M4 0H8V8H4Z", PathOperation.Intersection);
        if (!path.Contains('C')) throw new InvalidOperationException("Lost the curve.");
        return clip.AtTime(2.5).Render().Pixels.ToArray();
    }

    private static RgbaImage Render()
    {
        var scene = SvgDocument.Parse("""
            <svg viewBox="0 0 16 8"><g transform="translate(2 1)" fill="#f80">
            <rect width="12" height="6"/><circle fill="#00f" cx="6" cy="3" r="2"/></g></svg>
            """);
        var image = SvgDocument.Parse(scene.ToSvg()).Render(32, 16);
        return SvgDocument.Parse(SvgDocument.FromImage(image).ToSvg()).Render();
    }

    [JSExport("lottieFrame")]
    public static byte[] LottieFrame(string json, double frame) =>
        Dnet.Image.Animation.LottieAnimation.Parse(json).Frame(frame).Render().Pixels.ToArray();

    [JSExport("dashed")]
    public static byte[] Dashed(string svg) => SvgDocument.Parse(svg).Render().Pixels.ToArray();

    [JSExport("profiledPdf")]
    public static byte[] ProfiledPdf(byte[] profile)
    {
        var doc = new PdfDocument();
        doc.SetRgbProfile(profile);
        doc.AddPage(Render());
        doc.AddPage(Render());
        doc.AddBookmark("Índice", 0);
        doc.AddBookmark("Detalle", 1, 1);
        doc.AddPageLink(0, 0, 0, 16, 8, 1);
        return doc.Encode();
    }

    [JSExport("svg")]
    public static byte[] Svg() => Render().Pixels.ToArray();

    [JSExport("pdf")]
    public static byte[] Pdf()
    {
        var doc = new PdfDocument();
        var image = Render();
        doc.AddPage(image);
        doc.AddPage(image, PdfPageSize.A4);
        return doc.Encode();
    }

    [JSExport("shape")]
    public static byte[] Shape(byte[] font, string text)
    {
        var layout = Paragraph.Layout(text, 1024, new TextStyle(32, new Rgba(15, 23, 45, 255))
            { Font = FontFace.Load(font) });
        var result = new byte[layout.GlyphCount * 4];
        for (int i = 0; i < layout.GlyphCount; i++)
        {
            var glyph = layout.GetGlyph(i);
            result[4 * i] = (byte)glyph.GlyphId;
            result[4 * i + 1] = (byte)(glyph.GlyphId >> 8);
            result[4 * i + 2] = checked((byte)glyph.SourceIndex);
            result[4 * i + 3] = checked((byte)glyph.SourceLength);
        }
        return result;
    }

    [JSExport("internationalPixels")]
    public static byte[] InternationalPixels(byte[] font, string sample)
    {
        var style = new TextStyle(32, new Rgba(15, 23, 45, 255)) { Font = FontFace.Load(font) };
        return Paragraph.Render(sample, 360, style, new ParagraphOptions
        {
            Alignment = TextAlignment.Start, Ellipsis = true, MaxLines = 4
        }).Pixels.ToArray();
    }

    [JSExport("internationalPdf")]
    public static byte[] InternationalPdf(byte[] font)
    {
        var scene = new SceneRecorder(430, 225);
        var face = FontFace.Load(font);
        var ink = new Rgba(15, 23, 45, 255);
        scene.DrawText("office · العربية 123", 14, 46, 36, ink, face);
        scene.DrawText("سلام", 14, 95, 40, ink, face);
        scene.DrawText("مرحبا (ABC) 42", 14, 146, 36, ink, face);
        scene.DrawText("بِسْم", 14, 196, 40, ink, face);
        var doc = new PdfDocument();
        doc.AddPage(scene.Finish());
        return doc.Encode();
    }

    [JSExport("vectorPdf")]
    public static byte[] VectorPdf()
    {
        var scene = new SceneRecorder(320, 180);
        scene.Save();
        scene.Translate(10, 10);
        scene.ClipPath("M0 0H280V60H0Z");
        scene.FillRectangle(0, 0, 300, 60, ScenePaint.Linear(0, 0, 280, 0,
            new GradientStop(0, new Rgba(255, 0, 0, 255)),
            new GradientStop(.5, new Rgba(0, 255, 0, 255)),
            new GradientStop(1, new Rgba(0, 0, 255, 255))));
        scene.Restore();
        scene.DrawText("Dnet.Image · España 2026", 12, 104, 24, new Rgba(10, 30, 60, 255));
        scene.DrawPath("M10 120H289", 2, new Rgba(20, 35, 44, 190));
        scene.FillEllipse(50, 150, 25, 20, ScenePaint.Radial(50, 150, 20,
            new GradientStop(0, new Rgba(0, 0, 255, 255)), new GradientStop(1, new Rgba(0, 0, 255, 0))));
        var other = SvgDocument.Parse("""
            <svg viewBox="0 0 320 180">
              <text x="15" y="46" font-size="24">Café y edición</text>
              <path d="M12 64H128V96H12Z" fill="#008040"/>
            </svg>
            """);
        var doc = new PdfDocument { Title = "Edición gráfica", Author = "Dnet.Image", Subject = "SVG y texto" };
        doc.AddPage(scene.Finish());
        doc.AddLink(0, 10, 78, 280, 35, "https://example.org/a?b=1");
        doc.AddPage(other.ToScene(), new PdfPageSize(680, 400, 20));
        doc.AddPage(Recorded());
        return doc.Encode();
    }

    [JSExport("layeredSvg")]
    public static byte[] LayeredSvg()
    {
        var svg = SvgDocument.Parse("""
            <svg width="96" height="48">
              <style>rect.stripe.red {fill:red} tspan.ink {fill:blue}</style>
              <defs>
                <pattern id="p" patternUnits="userSpaceOnUse" width="8" height="8">
                  <rect width="4" height="8" class="stripe red"/>
                </pattern>
                <mask id="m"><rect width="20" height="8" fill="white"/></mask>
                <filter id="f"><feFlood flood-color="blue" result="b"/>
                  <feComposite in="b" in2="SourceAlpha" operator="in" result="shape"/>
                  <feOffset in="shape" dx="9" result="moved"/>
                  <feMerge><feMergeNode in="SourceGraphic"/><feMergeNode in="moved"/></feMerge>
                </filter>
              </defs>
              <rect width="32" height="8" fill="url(#p)" mask="url(#m)"/>
              <rect x="36" width="8" height="8" fill="red" filter="url(#f)"/>
              <text y="36" font-size="18">A<tspan x="30" class="ink">B</tspan>C</text>
            </svg>
            """);
        var scene = ImageScene.Deserialize(svg.ToScene().Serialize());
        var layers = new SceneLayers(96, 48);
        layers.Add(new(scene));
        layers.Update();
        if (!layers.Pixels.SequenceEqual(svg.Render().Pixels)) throw new InvalidOperationException("Layer replay mismatch.");
        return layers.Pixels.ToArray();
    }

    [JSExport("advancedSvg")]
    public static byte[] AdvancedSvg()
    {
        var svg = SvgDocument.Parse("""
            <svg width="48" height="32">
              <style>.tile { fill: url(#g) }</style>
              <defs>
                <linearGradient id="g"><stop offset="0" stop-color="#f00"/><stop offset="100%" stop-color="#00f"/></linearGradient>
                <symbol id="square" viewBox="0 0 4 4"><rect width="4" height="4" class="tile"/></symbol>
                <mask id="m"><rect width="12" height="16" fill="white"/></mask>
                <filter id="offset"><feOffset dx="2"/></filter>
              </defs>
              <g mask="url(#m)" filter="url(#offset)"><use href="#square" width="16" height="16"/></g>
              <text x="1" y="29" font-size="12">Hello</text>
            </svg>
            """);
        var cut = PathBoolean.Combine("M32 0H44V12H32Z", "M34 2H42V10H34Z", PathOperation.Difference);
        svg.AddPath(cut, new Rgba(0, 255, 0, 255));
        var rendered = SvgDocument.Parse(svg.ToSvg()).Render();
        if (!rendered.Pixels.SequenceEqual(svg.ToScene().Render().Pixels)) throw new InvalidOperationException("SVG roundtrip failed.");
        return rendered.Pixels.ToArray();
    }

    private static ImageScene Recorded()
    {
        var r = new SceneRecorder(19, 13);
        r.FillRectangle(0, 0, 19, 13, new Rgba(21, 33, 11, 120));
        r.Save();
        r.Translate(1, 2);
        r.ClipPath("M0 0H14V8H0Z");
        r.FillRectangle(0, 0, 18, 12, ScenePaint.Linear(0, 0, 16, 0,
            new GradientStop(0, new Rgba(255, 0, 0, 255)), new GradientStop(1, new Rgba(0, 0, 255, 255))));
        r.DrawPath("M2 5H10", 2, new Rgba(255, 128, 24, 200));
        r.Restore();
        r.DrawImage(new RgbaImage([0, 255, 100, 255], 1, 1), 17, 0);
        r.FillRectangle(16, 4, 3, 5, ScenePaint.Radial(17, 6, 3,
            new GradientStop(0, new Rgba(255, 255, 255, 255)), new GradientStop(1, new Rgba(0, 0, 0, 255))));
        var scene = r.Finish();
        return SvgDocument.Parse(SvgDocument.FromScene(scene).ToSvg()).ToScene();
    }

    [JSExport("advanced")]
    public static async Task<byte[]> Advanced(byte[] input, int w, int mode, int id)
    {
        var source = new RgbaImage(input, w, input.Length / 4 / w);
        var layer = new RgbaImage([27, 128, 20, 200, 99, 60, 200, 128], 2, 1);
        var pipeline = new GpuPipeline();
        switch (id)
        {
            case 0: pipeline.Resize(13, 9); break;
            case 1: pipeline.Resize(7, 10, GpuSampling.Nearest); break;
            case 2: pipeline.FlipHorizontal().Rotate90().FlipVertical(); break;
            case 3: pipeline.Convolution([0, -2, 1, 1, 7, 0, -1, 2, -1], 5, 23); break;
            case 4: pipeline.Composite(layer, -1, 0, 159).Composite(layer, 2, 2); break;
            case 5: pipeline.Shader("return colour.bgra;", (c, x, y) => new Rgba(c.Blue, c.Green, c.Red, c.Alpha)); break;
            case 6: pipeline.Rotate90(-1).Resize(9, 15).Rotate90(2).Brightness(11).Composite(layer, 2, 2).Blur3x3(); break;
            case 7:
                var scene = ImageScene.Deserialize(Recorded().Serialize());
                if (mode == 2) return scene.Render().Pixels.ToArray();
                using (var resident = await GpuSurface.RenderAsync(scene))
                    return (await resident.ReadAsync()).Pixels.ToArray();
            case 8:
                var first = new GpuPipeline().Resize(21, 11).FlipVertical();
                var second = new GpuPipeline().Rotate90().Grayscale().Sharpen();
                if (mode == 2)
                {
                    var resized = await first.RunAsync(source, GpuBackend.Cpu);
                    return (await second.RunAsync(resized.Image, GpuBackend.Cpu)).Image.Pixels.ToArray();
                }
                using (var surface = await GpuSurface.UploadAsync(source))
                {
                    await surface.ApplyAsync(first);
                    await surface.ApplyAsync(second);
                    if (surface.Width != 11 || surface.Height != 21) throw new InvalidOperationException("Wrong resident size.");
                    var result = await surface.ReadAsync();
                    await surface.ApplyAsync(new GpuPipeline().Invert().Invert());
                    if (!(await surface.ReadAsync()).Pixels.SequenceEqual(result.Pixels)) throw new InvalidOperationException("Resident reuse failed.");
                    return result.Pixels.ToArray();
                }
            case 9: pipeline.Affine(new SceneTransform(1, .25, -.5, 1, 2, -3), 29, 21); break;
            case 10: pipeline.Resize(16, 23, GpuSampling.Bicubic); break;
            case 11: pipeline.Contrast(125); break;
            case 12: pipeline.Saturation(160); break;
            case 13: pipeline.Sepia(173); break;
            case 14: pipeline.Posterize(7); break;
            case >= 15 and <= 21: pipeline.Composite(layer, (GpuBlendMode)(id-15), 0, 0, 163); break;
            case 22:
                if (mode == 2)
                {
                    var expected = await pipeline.Composite(layer, GpuBlendMode.Screen, 0, 0, 117)
                        .Composite(layer, GpuBlendMode.Multiply, 0, 0).RunAsync(source, GpuBackend.Cpu);
                    return expected.Image.Pixels[..(Math.Min(w, 2)*4)].ToArray();
                }
                using (var cache = new GpuTextureCache(16))
                using (var surface = await GpuSurface.UploadAsync(source))
                {
                    await cache.StoreAsync("tile", layer);
                    await cache.StoreAsync("old", layer);
                    await cache.CompositeAsync("tile", surface, opacity: 117, mode: GpuBlendMode.Screen);
                    await cache.StoreAsync("next", layer);
                    if (cache.Bytes != 16 || cache.Contains("old")) throw new InvalidOperationException("Texture eviction failed.");
                    await cache.CompositeAsync("tile", surface, mode: GpuBlendMode.Multiply);
                    var patch = await surface.ReadRegionAsync(new SceneRegion(0, 0, Math.Min(w, 2), 1));
                    if (w > 2)
                    {
                        var inner = await surface.ReadRegionAsync(new SceneRegion(1, 1, 2, 2));
                        if (!source.Pixels.Slice(4*(w+1),8).SequenceEqual(inner.Pixels[..8]) ||
                            !source.Pixels.Slice(4*(2*w+1),8).SequenceEqual(inner.Pixels[8..]))
                            throw new InvalidOperationException("Wrong device row stride.");
                    }
                    return patch.Pixels.ToArray();
                }
            case 23: pipeline.Erode(2); break;
            case 24: pipeline.Dilate(3); break;
            case 25:
                var table = new byte[1024];
                for (int i = 0; i < 256; i++)
                {
                    table[i*4] = (byte)(255-i);
                    table[i*4+1] = (byte)(i/2);
                    table[i*4+2] = (byte)i;
                }
                pipeline.Lookup(table);
                Array.Clear(table);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(id));
        }
        var run = await pipeline.RunAsync(source, (GpuBackend)mode);
        if (mode == 0 && run.Backend != GpuBackend.Cpu) throw new InvalidOperationException("Missing fallback.");
        return run.Image.Pixels.ToArray();
    }

    [JSExport("shaderRecovery")]
    public static async Task<int> ShaderRecovery()
    {
        var input = new RgbaImage([1, 2, 3, 255], 1, 1);
        var bad = new GpuPipeline().Invert().Shader("return unknownVariable;", (c, x, y) => c);
        var fallback = await bad.RunAsync(input);
        if (fallback.Backend != GpuBackend.Cpu || fallback.FallbackReason == null || fallback.Image.Pixels[0] != 254)
            throw new InvalidOperationException("Failed to replay shader on CPU.");
        using var surface = await GpuSurface.UploadAsync(input);
        try { await surface.ApplyAsync(bad); }
        catch (InvalidOperationException)
        {
            await surface.ApplyAsync(new GpuPipeline().Brightness(1));
            return (await surface.ReadAsync()).Pixels[0];
        }
        throw new InvalidOperationException("Invalid WGSL did not fail.");
    }

    [JSExport("filter")]
    public static async Task<byte[]> Filter(byte[] pixels, int width, int operation, int mode)
    {
        var image = new RgbaImage(pixels, width, pixels.Length / 4 / width);
        var pipeline = new GpuPipeline();
        _ = operation switch
        {
            1 => pipeline.Invert(),
            2 => pipeline.Grayscale(),
            3 => pipeline.Brightness(-31),
            4 => pipeline.Threshold(140),
            5 => pipeline.Blur3x3(),
            6 => pipeline.Sharpen(),
            _ => pipeline.Invert().Brightness(21).Blur3x3().Sharpen().Grayscale().Threshold(115)
        };
        var result = await pipeline.RunAsync(image, (GpuBackend)mode);
        if (!image.Pixels.SequenceEqual(pixels) || ReferenceEquals(image, result.Image))
            throw new InvalidOperationException("Source image changed.");
        if ((mode != 0 && result.Backend != (GpuBackend)mode)
            || (result.FallbackReason != null) != (mode == 0 && result.Backend == GpuBackend.Cpu))
            throw new InvalidOperationException("Incorrect backend report.");
        var bytes = new byte[pixels.Length + 1];
        result.Image.Pixels.CopyTo(bytes);
        bytes[^1] = (byte)result.Backend;
        return bytes;
    }
}
