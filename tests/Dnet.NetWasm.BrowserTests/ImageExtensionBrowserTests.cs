using Dnet.Image.ModernFormats;
using System.Text.Json;
using Dnet.Image;
using ImageExtensions;
using Dnet.Image.Typography;
using Dnet.Image.ColorManagement;

namespace Dnet.NetWasm.BrowserTests;

public sealed class ImageExtensionBrowserTests
{
    private sealed class ExtensionFactAttribute : FactAttribute
    {
        public ExtensionFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("DNET_IMAGE_EXTENSIONS") != "true")
                Skip = "Run tools/e2e/image-extensions/run.sh to publish the extension tests.";
        }
    }

    [ExtensionFact]
    public async Task Advanced_processing_matches_desktop_and_reports_warm_times()
    {
        string[] names = ["equalize", "clahe", "open", "compare", "bilateral", "deconvolve",
            "inpaint", "deskew", "lines", "corners", "png", "raw"];
        const int width = AdvancedScene.Width, height = AdvancedScene.Height;
        var folder = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/image/extensions/advanced");
        Directory.CreateDirectory(folder);
        using var playwright = await Playwright.CreateAsync();
        foreach (var type in new[] { playwright.Chromium, playwright.Webkit })
        {
            await using var browser = await type.LaunchAsync();
            var page = await browser.NewPageAsync();
            await page.GotoAsync(await ShowcaseServer.BaseUrlAsync());
            await page.EvaluateAsync("async () => { window.host = await (await import('./open.mjs')).open(); }");
            var results = new List<object>();
            for (int id = 0; id < 24; id++)
            {
                string operation = names[id % names.Length];
                int depth = id < 12 ? 8 : 16;
                var expected = AdvancedScene.Render(id);
                Assert.NotEmpty(expected);
                var result = await page.EvaluateAsync<JsonElement>("""
                    id => {
                        const host = window.host, ms = [];
                        // Fixed batches keep even raw copies above WebKit's clock resolution.
                        const op = id % 12;
                        const batch = op === 11 ? 256 : op === 6 ? 64 : [0, 1, 3, 9].includes(op) ? 24 : op === 5 ? 2 : 6;
                        for (let i = 0; i < 2; i++) host.runAdvanced(id);
                        for (let i = 0; i < 7; i++) {
                            const start = performance.now();
                            for (let j = 0; j < batch; j++) host.runAdvanced(id);
                            ms.push((performance.now() - start) / batch);
                        }
                        const pixels = host.getAdvanced();
                        let binary = '';
                        for (let i = 0; i < pixels.length; i += 8192)
                            binary += String.fromCharCode(...pixels.slice(i, i + 8192));
                        return { bytes: btoa(binary), ms, batch };
                    }
                    """, id);
                byte[] bytes = result.GetProperty("bytes").GetBytesFromBase64();
                Assert.Equal(expected.Length, bytes.Length);
                int differences = 0;
                for (int i = 0; i < bytes.Length; i++)
                    if (bytes[i] != expected[i]) differences++;
                Assert.True(differences == 0, $"{type.Name} {operation} {depth} differed in {differences} bytes");
                var samples = result.GetProperty("ms").Deserialize<double[]>()!;
                results.Add(new { operation, depth, warmups = 2, batch = result.GetProperty("batch").GetInt32(),
                    samples, medianMs = samples.Order().ElementAt(3), differentBytes = differences, length = bytes.Length });
            }
            await page.EvaluateAsync("() => window.host.close()");
            var report = new { browser = type.Name, browser.Version, width, height, results };
            await File.WriteAllTextAsync(Path.Combine(folder, type.Name + ".json"), JsonSerializer.Serialize(report));
        }
    }

    [ExtensionFact]
    public async Task Published_extensions_compose_images_and_round_trip_containers()
    {
        using var playwright = await Playwright.CreateAsync();
        foreach (var type in new[] { playwright.Chromium, playwright.Webkit })
        {
            await using var browser = await type.LaunchAsync();
            var page = await browser.NewPageAsync();
            await page.GotoAsync(await ShowcaseServer.BaseUrlAsync());
            await page.EvaluateAsync("""
                async () => {
                    const host = await (await import('./open.mjs')).open();
                    try {
                        if (!host.checkSurface16()) throw Error('RGBA16 snapshot or resize mismatch');
                        if (!host.containers()) throw Error('Container check failed');
                        const pixels = host.compose();
                        if (pixels.length !== 128 * 80 * 4) throw Error('Unexpected image length');
                        const pixel = (x, y) => pixels.slice((y * 128 + x) * 4, (y * 128 + x) * 4 + 4).join(',');
                        if (pixel(0, 0) !== '234,51,35,255' || pixel(8, 8) !== '117,251,76,255'
                            || pixel(0, 79) !== '0,0,245,255') throw Error('Unexpected P3 primaries');
                        for (const top of [8, 38]) {
                            let white = 0;
                            for (let y = top; y < top + 30; y++)
                                for (let x = 48; x < 80; x++)
                                    if (pixel(x, y) === '255,255,255,255') white++;
                            if (!white) throw Error('Missing line of text');
                        }
                    } finally { await host.close(); }
                }
                """);
        }
    }

    [ExtensionFact]
    public Task Drawing_matches_desktop_and_reports_warm_render_times() =>
        CompareScene("drawing", DrawingScene.Render(), null);

    [ExtensionFact]
    public Task Typography_matches_desktop_and_reports_warm_render_times()
    {
        var path = Environment.GetEnvironmentVariable("DNET_IMAGE_TEST_TTF");
        var font = File.ReadAllBytes(path ?? Path.Combine(ShowcaseServer.FindRoot(), "src/Dnet.Image/Roboto-Regular.ttf"));
        var expected = TypographyScene.Render(FontFace.Load(font));
        return CompareScene(path == null ? "typography" : "typography/custom", expected, font);
    }

    [ExtensionFact]
    public async Task Photography16_matches_desktop_for_srgb_pq_and_hlg()
    {
        foreach (int transfer in new[] { 13, 16, 18 })
            await CompareScene($"photo16/{transfer}", Photography16Scene.Render(transfer), null);
    }

    [ExtensionFact]
    public async Task Spatial16_matches_desktop_and_reports_warm_times()
    {
        for (int operation = 0; operation <= 4; operation++)
            await CompareScene($"spatial16/{operation}", Spatial16Scene.Render(operation), null);
    }

    [ExtensionFact]
    public async Task Colour16_matches_desktop_and_reports_warm_times()
    {
        for (int operation = 0; operation <= 6; operation++)
            await CompareScene($"colour16/{operation}", Colour16Scene.Render(operation), null);
    }

    [ExtensionFact]
    public async Task Effects16_match_desktop_and_report_warm_times()
    {
        for (int operation = 0; operation <= 5; operation++)
            await CompareScene($"effects16/{operation}", Effects16Scene.Render(operation), null);
    }

    [ExtensionFact]
    public async Task Remaining16_matches_desktop_and_reports_warm_times()
    {
        for (int operation = 0; operation <= Remaining16Scene.Count; operation++)
            await CompareScene($"remaining16/{operation}", Remaining16Scene.Render(operation), null);
    }

    [ExtensionFact]
    public async Task Raster16_reads_independent_ffmpeg_streams_in_both_browsers()
    {
        // FFmpeg 9.0.1, 3x3 RGBA64LE ramp, -pred paeth for (A)PNG, -compression_algo deflate for TIFF.
        var files = new[]
        {
            "iVBORw0KGgoAAAANSUhEUgAAAAMAAAADEAYAAAAGuGn8AAAACXBIWXMAAAAAAAAAAQCEeRdzAAAAJElEQVR4nGNkYGBbyxslwi61RR" +
            "oIESRLgAwESslIAyGCxCkBAIWlDn5PidydAAAAAElFTkSuQmCC",
            "iVBORw0KGgoAAAANSUhEUgAAAAMAAAADEAYAAAAGuGn8AAAACXBIWXMAAAAAAAAAAQCEeRdzAAAACGFjVEwAAAACAAAAAYSKo+YAAA" +
            "AaZmNUTAAAAAAAAAADAAAAAwAAAAAAAAAAAAEAGQAAmC2amQAAACRJREFUeJxjZGBgW8sbJcIutUUaCBEkS4AMBErJSAMhgsQpAQCF" +
            "pQ5+T4ncnQAAABpmY1RMAAAAAQAAAAMAAAADAAAAAAAAAAAAAQAZAAADXnBNAAAALWZkQVQAAAACeJxj/BDynfHvOpZo6S1SW6S3IE" +
            "iWABlkKC0jBcQgkgVTCEICAHmOEi87bIeIAAAAAElFTkSuQmCC",
            "SUkqAIAAAAB4nAFIALf/AACtBloNBxS0GmEhDii7Lmg1FTzCQm9JHFDJVnZdI2TQan1xKnjXfoSFMYzekouZOKDlppKtP7TsupnBRs" +
            "jzzqDVTdz64qfpxLkiGxAAEAAQABAASAAAAAEAAABIAAAAAQAAAExhdmM2My4xLjEwMQAPAP4ABAABAAAAAAAAAAABBAABAAAAAwAA" +
            "AAEBBAABAAAAAwAAAAIBAwAEAAAAWwAAAAMBAwABAAAAsoAAAAYBAwABAAAAAgAAABEBBAABAAAACAAAABUBAwABAAAABAAAABYBBA" +
            "ABAAAAAwAAABcBBAABAAAAUwAAABoBBQABAAAAYwAAABsBBQABAAAAawAAACgBAwABAAAAAgAAADEBAgANAAAAcwAAAFIBAwABAAAA" +
            "AgAAAAAAAAA="
        };
        using var playwright = await Playwright.CreateAsync();
        foreach (var type in new[] { playwright.Chromium, playwright.Webkit })
        {
            await using var browser = await type.LaunchAsync();
            var page = await browser.NewPageAsync();
            await page.GotoAsync(await ShowcaseServer.BaseUrlAsync());
            for (int i = 0; i < files.Length; i++)
            {
                var expected = new ushort[3 * 3 * 4 * (i == 1 ? 2 : 1)];
                for (int j = 0; j < expected.Length; j++) expected[j] = (ushort)((j * 1709) & 65535);
                var doc = ImageDocument16.Load(Convert.FromBase64String(files[i]));
                Assert.Equal(expected.Length / 36, doc.FrameCount);
                for (int f = 0; f < doc.FrameCount; f++)
                    Assert.True(doc[f].Pixels.SequenceEqual(expected.AsSpan(f * 36, 36)));
                string pixels = await page.EvaluateAsync<string>("""
                    async file => {
                        const host = await (await import('./open.mjs')).open();
                        try {
                            const result = host.decodeRaster16(Uint8Array.from(atob(file), c => c.charCodeAt(0)));
                            return btoa(String.fromCharCode(...result));
                        } finally { await host.close(); }
                    }
                    """, files[i]);
                Assert.True(System.Runtime.InteropServices.MemoryMarshal.AsBytes(expected.AsSpan())
                    .SequenceEqual(Convert.FromBase64String(pixels)), $"{type.Name} decoded fixture {i} incorrectly");
            }
        }
    }

    [ExtensionFact]
    public async Task Raster16_preserves_each_sample_and_reports_encode_and_decode_times()
    {
        var folder = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/image/raster16");
        Directory.CreateDirectory(folder);
        using var playwright = await Playwright.CreateAsync();
        foreach (var type in new[] { playwright.Chromium, playwright.Webkit })
        {
            await using var browser = await type.LaunchAsync();
            var page = await browser.NewPageAsync();
            await page.GotoAsync(await ShowcaseServer.BaseUrlAsync());
            var results = new List<object>();
            foreach (var (format, name) in new[] { (ImageFileFormat.Png, "png"), (ImageFileFormat.Apng, "apng"), (ImageFileFormat.Tiff, "tiff") })
            {
                var source = Raster16Scene.Source(format);
                var expected = new byte[source.Width * source.Height * source.FrameCount * 8];
                int stride = source.Width * source.Height * 8;
                for (int i = 0; i < source.FrameCount; i++)
                    System.Runtime.InteropServices.MemoryMarshal.AsBytes(source[i].Pixels).CopyTo(expected.AsSpan(i * stride));
                await File.WriteAllBytesAsync(Path.Combine(folder, name + ".rgba64le"), expected);
                var result = await page.EvaluateAsync<JsonElement>("""
                    async format => {
                        const host = await (await import('./open.mjs')).open();
                        function base64(bytes) {
                            let binary = '';
                            for (let i = 0; i < bytes.length; i += 8192)
                                binary += String.fromCharCode(...bytes.slice(i, i + 8192));
                            return btoa(binary);
                        }
                        function measure(run, batch) {
                            for (let i = 0; i < 3; i++) run();
                            const samples = [];
                            let output;
                            for (let i = 0; i < 15; i++) {
                                const start = performance.now();
                                for (let j = 0; j < batch; j++) output = run();
                                samples.push((performance.now() - start) / batch);
                            }
                            return {output, samples};
                        }
                        try {
                            const batch = format === 0 || format === 1 ? 2 : 16;
                            const encoded = measure(() => host.encodeRaster16(format), batch);
                            const decoded = measure(() => host.decodeRaster16(encoded.output), batch);
                            return {file: base64(encoded.output), pixels: base64(decoded.output), batch,
                                encode: encoded.samples, decode: decoded.samples};
                        } finally { await host.close(); }
                    }
                    """, (int)format);
                var file = result.GetProperty("file").GetBytesFromBase64();
                await File.WriteAllBytesAsync(Path.Combine(folder, type.Name + "." + name), file);
                Assert.True(source.Encode(format).AsSpan().SequenceEqual(file), $"{name}: different encoded bytes in {type.Name}");
                var output = result.GetProperty("pixels").GetBytesFromBase64();
                Assert.True(expected.AsSpan().SequenceEqual(output), $"{name}: different decoded pixels in {type.Name}");
                var copy = ImageDocument16.Load(file);
                Assert.Equal((16, source.FrameCount, source.PlayCount), (copy.BitDepth, copy.FrameCount, copy.PlayCount));
                for (int i = 0; i < source.FrameCount; i++)
                {
                    Assert.True(source[i].Pixels.SequenceEqual(copy[i].Pixels));
                    Assert.Equal((source[i].Numerator, source[i].Denominator), (copy[i].Numerator, copy[i].Denominator));
                }
                var encode = result.GetProperty("encode").Deserialize<double[]>()!;
                var decode = result.GetProperty("decode").Deserialize<double[]>()!;
                results.Add(new { name, source.Width, source.Height, source.FrameCount, bytes = file.Length,
                    warmups = 3, batch = result.GetProperty("batch").GetInt32(), encode, decode,
                    encodeMs = encode.Order().ElementAt(7), decodeMs = decode.Order().ElementAt(7), differentBytes = 0 });
            }
            await File.WriteAllTextAsync(Path.Combine(folder, type.Name + ".json"),
                JsonSerializer.Serialize(new { browser = type.Name, browser.Version, results }));
        }
    }

    [ExtensionFact]
    public async Task Compatibility_codecs_and_icc_adjustments_match_desktop()
    {
        var root = ShowcaseServer.FindRoot();
        var fixtures = Path.Combine(root, "tools/e2e/image-extensions/fixtures/compat");
        var output = Path.Combine(root, "artifacts/image/high/interop");
        Directory.CreateDirectory(output);
        using var playwright = await Playwright.CreateAsync();
        foreach (var type in new[] { playwright.Chromium, playwright.Webkit })
        {
            await using var browser = await type.LaunchAsync();
            var page = await browser.NewPageAsync();
            await page.GotoAsync(await ShowcaseServer.BaseUrlAsync());
            await page.EvaluateAsync("""
                async () => {
                    window.codecHost = await (await import('./open.mjs')).open();
                    window.b64 = bytes => {
                        let s = '';
                        for (let i = 0; i < bytes.length; i += 8192)
                            s += String.fromCharCode(...bytes.slice(i, i + 8192));
                        return btoa(s);
                    };
                }
                """);
            var font = await File.ReadAllBytesAsync(Path.Combine(root, "src/Dnet.Image/Roboto-Regular.ttf"));
            var composite = await page.EvaluateAsync<string>("""
                text => b64(codecHost.precisionComposite(Uint8Array.from(atob(text), c => c.charCodeAt(0))))
                """, Convert.ToBase64String(font));
            Assert.Equal(PrecisionChecks.Compose(font), Convert.FromBase64String(composite));
            foreach (var name in new[] { "gray.jpg", "cmyk.jpg", "ycck.jpg" })
            {
                var jpeg = await File.ReadAllBytesAsync(Path.Combine(fixtures, name));
                var profile = name == "gray.jpg" ? ImagePrecision.LabProfiles.Gray() : ImagePrecision.LabProfiles.Cmyk();
                var expected = ColorExport.DecodeJpeg(jpeg, IccProfile.Srgb, profile);
                var actual = await page.EvaluateAsync<string>("""
                    ([file, profile]) => {
                        const bytes = text => Uint8Array.from(atob(text), c => c.charCodeAt(0));
                        return b64(codecHost.profiledJpeg(bytes(file), bytes(profile)));
                    }
                    """, new[] { Convert.ToBase64String(jpeg), Convert.ToBase64String(profile) });
                Assert.Equal(expected[0].Image.Pixels.ToArray(), Convert.FromBase64String(actual));
            }
            foreach (var path in Directory.GetFiles(fixtures))
            {
                if (Path.GetExtension(path) is not (".jpg" or ".webp")) continue;
                var file = await File.ReadAllBytesAsync(path);
                var expected = file[0] == 255 ? ImageDocument.Load(file) : ModernImage.DecodeWebP(file);
                var pixels = await page.EvaluateAsync<string>("""
                    text => b64(codecHost.readPhoto(Uint8Array.from(atob(text), c => c.charCodeAt(0))))
                    """, Convert.ToBase64String(file));
                var bytes = Convert.FromBase64String(pixels);
                Assert.True(expected[0].Image.Pixels.SequenceEqual(bytes), type.Name + " " + Path.GetFileName(path));
                await File.WriteAllBytesAsync(Path.Combine(output, type.Name + "-" + Path.GetFileName(path) + ".rgba"), bytes);
            }
            for (int i = 0; i < Icc16Scene.Profiles.Length; i++)
            {
                var adjusted = await page.EvaluateAsync<string>("i => b64(codecHost.adjustIcc(i))", i);
                Assert.Equal(Icc16Scene.Adjust(i), Convert.FromBase64String(adjusted));
            }
            var result = await page.EvaluateAsync<JsonElement>("""
                async () => {
                    const rgba = new Uint8Array(67 * 179 * 4);
                    for (let y = 0; y < 179; y++) for (let x = 0; x < 67; x++)
                        rgba.set([x * 3, y, x + y, x + y], (y * 67 + x) * 4);
                    const encoded = codecHost.webpEncode(rgba, 67, 179, 87);
                    const decoded = codecHost.readPhoto(encoded);
                    const bitmap = await createImageBitmap(new Blob([encoded], {type:'image/webp'}));
                    const canvas = document.createElement('canvas');
                    canvas.width = bitmap.width;
                    canvas.height = bitmap.height;
                    const ctx = canvas.getContext('2d');
                    ctx.drawImage(bitmap, 0, 0);
                    const native = ctx.getImageData(0, 0, 67, 179).data;
                    let alpha = 0, total = 0;
                    for (let i = 0; i < rgba.length; i++) {
                        if (i % 4 === 3) {
                            if (native[i] !== rgba[i] || decoded[i] !== rgba[i]) alpha++;
                        } else total += Math.abs(decoded[i] - rgba[i]);
                    }
                    bitmap.close();
                    await codecHost.close();
                    return {file:b64(encoded), pixels:b64(decoded), alpha, mae:total / (67 * 179 * 3)};
                }
                """);
            Assert.Equal(0, result.GetProperty("alpha").GetInt32());
            Assert.InRange(result.GetProperty("mae").GetDouble(), 0, 5);
            var webp = result.GetProperty("file").GetBytesFromBase64();
            var rgba = result.GetProperty("pixels").GetBytesFromBase64();
            Assert.True(ModernImage.DecodeWebP(webp)[0].Image.Pixels.SequenceEqual(rgba));
            await File.WriteAllBytesAsync(Path.Combine(output, type.Name + ".webp"), webp);
            await File.WriteAllBytesAsync(Path.Combine(output, type.Name + ".rgba"), rgba);
        }
    }

    [ExtensionFact]
    public async Task Icc16_matches_desktop_for_all_profile_pairs_and_reports_warm_times()
    {
        var folder = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/image/icc16");
        Directory.CreateDirectory(folder);
        for (int i = 0; i < Icc16Scene.Profiles.Length; i++)
            await File.WriteAllBytesAsync(Path.Combine(folder, $"{i}.icc"), Icc16Scene.Profiles[i].Bytes.ToArray());
        await File.WriteAllBytesAsync(Path.Combine(folder, "grid.rgba64le"),
            System.Runtime.InteropServices.MemoryMarshal.AsBytes(Icc16Scene.Grid().AsSpan()).ToArray());
        for (int operation = 0; operation <= 5; operation++)
            await CompareScene($"icc16/{operation}", Icc16Scene.Render(operation), null);
    }

    [ExtensionFact]
    public async Task Icc_conversion_and_tagged_png_match_desktop()
    {
        var pixels = ColorScene.Convert();
        await CompareScene("colour", pixels, null);
        await CompareScene("colour/png", pixels, null);
    }

    [ExtensionFact]
    public async Task Modern_decoders_match_desktop_and_report_warm_decode_times()
    {
        var root = ShowcaseServer.FindRoot();
        var output = Path.Combine(root, "artifacts/image/modern");
        Directory.CreateDirectory(output);
        using var playwright = await Playwright.CreateAsync();
        foreach (var type in new[] { playwright.Chromium, playwright.Webkit })
        {
            await using var browser = await type.LaunchAsync();
            var page = await browser.NewPageAsync();
            await page.GotoAsync(await ShowcaseServer.BaseUrlAsync());
            var results = new List<object>();
            foreach (var file in Directory.GetFiles(Path.Combine(root, "tools/e2e/image-extensions/fixtures")).Order())
            {
                var name = Path.GetFileName(file);
                var input = File.ReadAllBytes(file);
                var doc = ModernImage.Decode(input);
                const int batchSize = 32; // Group small decodes so WebKit's clock can resolve the elapsed time.
                var result = await page.EvaluateAsync<JsonElement>("""
                    async ({name, data, batchSize}) => {
                        const host = await (await import('./open.mjs')).open();
                        const input = Uint8Array.from(atob(data), c => c.charCodeAt(0));
                        try {
                            for (let i = 0; i < 3; i++) host.decodeModern(input);
                            const ms = [];
                            let pixels;
                            for (let i = 0; i < 15; i++) {
                                const start = performance.now();
                                for (let j = 0; j < batchSize; j++) pixels = host.decodeModern(input);
                                ms.push((performance.now() - start) / batchSize);
                            }
                            let binary = '';
                            for (let i = 0; i < pixels.length; i += 8192)
                                binary += String.fromCharCode(...pixels.slice(i, i + 8192));
                            return { bytes: btoa(binary), ms, batchSize };
                        } catch (e) { throw Error(name + ' ' + e + ' ' + e.stack); }
                        finally { await host.close(); }
                    }
                    """, new { name, batchSize, data = Convert.ToBase64String(input) });
                var bytes = result.GetProperty("bytes").GetBytesFromBase64();
                int stride = doc[0].Image.Pixels.Length;
                Assert.Equal(stride * doc.FrameCount, bytes.Length);
                for (int i = 0; i < doc.FrameCount; i++)
                    Assert.True(doc[i].Image.Pixels.SequenceEqual(bytes.AsSpan(i * stride, stride)),
                        $"{type.Name} decoded different pixels for {name}, frame {i}");
                var samples = result.GetProperty("ms").Deserialize<double[]>()!;
                results.Add(new { name, doc.Width, doc.Height, doc.FrameCount, warmups = 3, batchSize, samples,
                    medianMs = samples.Order().ElementAt(samples.Length / 2), inputBytes = input.Length, outputBytes = bytes.Length });
            }
            var report = new { browser = type.Name, browser.Version, results };
            await File.WriteAllTextAsync(Path.Combine(output, type.Name + ".json"), JsonSerializer.Serialize(report));
        }
    }

    [ExtensionFact]
    public async Task Modern_encoders_preserve_rgba_and_report_warm_export_times()
    {
        var root = ShowcaseServer.FindRoot();
        var output = Path.Combine(root, "artifacts/image/encode");
        Directory.CreateDirectory(output);
        var doc = ModernImage.DecodeAvif(File.ReadAllBytes(Path.Combine(root,
            "tools/e2e/image-extensions/fixtures/lossless-rgb8-64x64.avif")));
        var rgba = doc[0].Image.Pixels.ToArray();
        for (int i = 3; i < rgba.Length; i += 4) rgba[i] = (byte)(i / 4);
        var original = new ImageDocument(new RgbaImage(rgba, doc.Width, doc.Height));
        await File.WriteAllBytesAsync(Path.Combine(output, "source.rgba"), rgba);
        using var playwright = await Playwright.CreateAsync();
        foreach (var type in new[] { playwright.Chromium, playwright.Webkit })
        {
            await using var browser = await type.LaunchAsync();
            var page = await browser.NewPageAsync();
            await page.GotoAsync(await ShowcaseServer.BaseUrlAsync());
            var results = new List<object>();
            foreach (var format in new[] { ModernFormat.Avif, ModernFormat.Heic, ModernFormat.JpegXl })
            foreach (int? quality in new int?[] { null, 85 })
            {
                string name = format == ModernFormat.JpegXl ? "jxl" : format == ModernFormat.Avif ? "avif" : "heic";
                var desktop = ModernImage.Encode(original, format, quality);
                var result = await page.EvaluateAsync<JsonElement>("""
                    async ({width, height, format, quality, data, name}) => {
                        const host = await (await import('./open.mjs')).open();
                        const input = Uint8Array.from(atob(data), c => c.charCodeAt(0));
                        const encode = () => host.encodeModern(input, width, height, format, quality);
                        try {
                            for (let i = 0; i < 3; i++) encode();
                            const ms = [];
                            let file;
                            for (let i = 0; i < 15; i++) {
                                const start = performance.now();
                                for (let j = 0; j < 4; j++) file = encode();
                                ms.push((performance.now() - start) / 4);
                            }
                            const base64 = bytes => btoa(String.fromCharCode(...bytes));
                            return { file: base64(file), pixels: base64(host.decodeModern(file)), ms };
                        } catch (e) { throw Error(name + ' ' + quality + ' ' + e + ' ' + e.stack); }
                        finally { await host.close(); }
                    }
                    """, new { width = doc.Width, height = doc.Height, format = (int)format,
                        quality = quality ?? -1, data = Convert.ToBase64String(rgba), name });
                var file = result.GetProperty("file").GetBytesFromBase64();
                var pixels = result.GetProperty("pixels").GetBytesFromBase64();
                var decoded = ModernImage.Decode(file);
                Assert.Equal(format, ModernImage.Detect(file));
                Assert.Equal((doc.Width, doc.Height), (decoded.Width, decoded.Height));
                Assert.True(decoded[0].Image.Pixels.SequenceEqual(pixels), $"Different {type.Name} decoded pixels for {name} {quality}");
                if (!quality.HasValue)
                    Assert.True(rgba.AsSpan().SequenceEqual(pixels), $"Lossless mismatch in {type.Name} for {name}");
                for (int i = 3; i < rgba.Length; i += 4) Assert.Equal(rgba[i], pixels[i]);
                Assert.True(desktop.AsSpan().SequenceEqual(file), $"Different {type.Name} encoded bytes for {name} {quality}");
                var samples = result.GetProperty("ms").Deserialize<double[]>()!;
                results.Add(new { format = name, quality, doc.Width, doc.Height, warmups = 3, batchSize = 4, samples,
                    medianMs = samples.Order().ElementAt(samples.Length / 2), bytes = file.Length,
                    identicalToDesktop = desktop.AsSpan().SequenceEqual(file) });
                string mode = quality.HasValue ? "q85" : "lossless";
                await File.WriteAllBytesAsync(Path.Combine(output, $"{type.Name}-{mode}.{name}"), file);
            }
            var report = new { browser = type.Name, browser.Version, results };
            await File.WriteAllTextAsync(Path.Combine(output, type.Name + ".json"), JsonSerializer.Serialize(report));
        }
    }

    [ExtensionFact]
    public async Task Modern_transcoding_preserves_animation_and_metadata_in_the_browser()
    {
        var root = Path.Combine(ShowcaseServer.FindRoot(), "tools/e2e/image-extensions/fixtures");
        using var playwright = await Playwright.CreateAsync();
        foreach (var type in new[] { playwright.Chromium, playwright.Webkit })
        {
            await using var browser = await type.LaunchAsync();
            var page = await browser.NewPageAsync();
            await page.GotoAsync(await ShowcaseServer.BaseUrlAsync());
            foreach (string fixture in new[] { "anim-alpha-three-plays.jxl", "metadata-exif-xmp-icc.avif" })
            {
                var bytes = File.ReadAllBytes(Path.Combine(root, fixture));
                var original = ModernImage.Decode(bytes);
                var files = await page.EvaluateAsync<string[]>("""
                    async data => {
                        const host = await (await import('./open.mjs')).open();
                        const input = Uint8Array.from(atob(data), c => c.charCodeAt(0));
                        try {
                            return [1, 2, 3].map(format =>
                                btoa(String.fromCharCode(...host.transcodeModern(input, format))));
                        } finally { await host.close(); }
                    }
                    """, Convert.ToBase64String(bytes));
                Assert.Equal(3, files.Length);
                for (int i = 0; i < files.Length; i++)
                {
                    var encoded = Convert.FromBase64String(files[i]);
                    Assert.Equal((ModernFormat)(i + 1), ModernImage.Detect(encoded));
                    var decoded = ModernImage.Decode(encoded);
                    Assert.Equal((original.FrameCount, original.PlayCount), (decoded.FrameCount, decoded.PlayCount));
                    Assert.True(original.Metadata.Icc.SequenceEqual(decoded.Metadata.Icc));
                    Assert.True(original.Metadata.Exif.SequenceEqual(decoded.Metadata.Exif));
                    Assert.True(original.Metadata.Xmp.SequenceEqual(decoded.Metadata.Xmp));
                    for (int f = 0; f < original.FrameCount; f++)
                    {
                        Assert.True(original[f].Image.Pixels.SequenceEqual(decoded[f].Image.Pixels));
                        Assert.Equal((original[f].Numerator, original[f].Denominator),
                            (decoded[f].Numerator, decoded[f].Denominator));
                    }
                }
            }
        }
    }

    [ExtensionFact]
    public async Task Hdr_decode_preview_and_export_match_desktop()
    {
        var root = ShowcaseServer.FindRoot();
        var output = Path.Combine(root, "artifacts/image/hdr");
        Directory.CreateDirectory(output);
        using var playwright = await Playwright.CreateAsync();
        foreach (var type in new[] { playwright.Chromium, playwright.Webkit })
        {
            await using var browser = await type.LaunchAsync();
            var page = await browser.NewPageAsync();
            await page.GotoAsync(await ShowcaseServer.BaseUrlAsync());
            var results = new List<object>();
            var fixtures = Path.Combine(root, "tools/e2e/image-extensions/fixtures");
            var files = Directory.GetFiles(Path.Combine(fixtures, "hdr")).Order()
                .Append(Path.Combine(fixtures, "lossless-rgba10.avif"));
            foreach (var path in files)
            {
                string name = Path.GetFileName(path);
                byte[] input = File.ReadAllBytes(path);
                var doc = ModernImage.Decode16(input);
                var format = ModernImage.Detect(input);
                var result = await page.EvaluateAsync<JsonElement>("""
                    async ({file, format, hdr, name}) => {
                        const host = await (await import('./open.mjs')).open();
                        const input = Uint8Array.from(atob(file), c => c.charCodeAt(0));
                        function base64(bytes) {
                            let binary = '';
                            for (let i = 0; i < bytes.length; i += 8192)
                                binary += String.fromCharCode(...bytes.slice(i, i + 8192));
                            return btoa(binary);
                        }
                        try {
                            const ms = [];
                            for (let i = 0; i < 3; i++) host.decodeHdr(input);
                            let pixels;
                            for (let i = 0; i < 15; i++) {
                                const start = performance.now();
                                for (let j = 0; j < 32; j++) pixels = host.decodeHdr(input);
                                ms.push((performance.now() - start) / 32);
                            }
                            if (base64(host.base64Hdr(new TextEncoder().encode(file))) !== base64(pixels))
                                throw Error('Base64 RGBA16 mismatch');
                            return {pixels: base64(pixels), ms,
                                preview: hdr ? base64(host.previewHdr(input)) : null,
                                output: base64(host.transcodeHdr(input, format))};
                        } catch (e) { throw Error(name + ' ' + e + ' ' + e.stack); }
                        finally { await host.close(); }
                    }
                    """, new { file = Convert.ToBase64String(input), format = (int)format, hdr = doc.IsHdr, name });
                var pixels = result.GetProperty("pixels").GetBytesFromBase64();
                int stride = doc[0].Pixels.Length * sizeof(ushort);
                Assert.Equal(stride * doc.FrameCount, pixels.Length);
                for (int i = 0; i < doc.FrameCount; i++)
                    Assert.True(System.Runtime.InteropServices.MemoryMarshal.AsBytes(doc[i].Pixels)
                        .SequenceEqual(pixels.AsSpan(stride * i, stride)), $"{type.Name} RGBA16 mismatch for {name} frame {i}");
                if (doc.IsHdr)
                {
                    var preview = result.GetProperty("preview").GetBytesFromBase64();
                    Assert.True(doc.ToneMapToSrgb()[0].Image.Pixels.SequenceEqual(preview), $"{type.Name} preview mismatch for {name}");
                }
                var bytes = result.GetProperty("output").GetBytesFromBase64();
                Assert.True(ModernImage.Encode16(doc, format).AsSpan().SequenceEqual(bytes), $"{type.Name} export mismatch for {name}");
                await File.WriteAllBytesAsync(Path.Combine(output, $"{type.Name}-{name}"), bytes);
                var samples = result.GetProperty("ms").Deserialize<double[]>()!;
                results.Add(new { name, doc.Width, doc.Height, doc.FrameCount, doc.BitDepth, doc.IsHdr, warmups = 3,
                    batchSize = 32, samples, medianMs = samples.Order().ElementAt(samples.Length / 2), bytes = bytes.Length });
            }
            var report = new { browser = type.Name, browser.Version, results };
            await File.WriteAllTextAsync(Path.Combine(output, type.Name + ".json"), JsonSerializer.Serialize(report));
        }
    }

    private static async Task CompareScene(string scene, byte[] expected, byte[]? font)
    {
        var folder = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/image", scene);
        Directory.CreateDirectory(folder);
        using var playwright = await Playwright.CreateAsync();
        foreach (var type in new[] { playwright.Chromium, playwright.Webkit })
        {
            await using var browser = await type.LaunchAsync();
            var page = await browser.NewPageAsync();
            await page.GotoAsync(await ShowcaseServer.BaseUrlAsync());
            var result = await page.EvaluateAsync<JsonElement>("""
                async ({font, scene}) => {
                    const host = await (await import('./open.mjs')).open();
                    try {
                        if (font && !host.loadFont(Uint8Array.from(atob(font), c => c.charCodeAt(0))))
                            throw Error("Font lacks Spanish glyphs");
                        if (font && !host.checkLayout()) throw Error("Unexpected text wrapping or ellipsis");
                        const transfer = scene.startsWith('photo16/') ? Number(scene.split('/')[1]) : 0;
                        const spatial = scene.startsWith('spatial16/') ? Number(scene.split('/')[1]) : -1;
                        const colour = scene.startsWith('colour16/') ? Number(scene.split('/')[1]) : -1;
                        const effects = scene.startsWith('effects16/') ? Number(scene.split('/')[1]) : -1;
                        const remaining = scene.startsWith('remaining16/') ? Number(scene.split('/')[1]) : -1;
                        const icc = scene.startsWith('icc16/') ? Number(scene.split('/')[1]) : -1;
                        const render = icc >= 0 ? () => host.icc16(icc)
                            : remaining >= 0 ? () => host.remaining16(remaining)
                            : effects >= 0 ? () => host.effects16(effects)
                            : colour >= 0 ? () => host.colour16(colour)
                            : spatial >= 0 ? () => host.spatial16(spatial)
                            : transfer ? () => host.photography16(transfer)
                            : scene === 'colour/png' ? () => host.exportICC()
                            : scene === 'colour' ? () => host.convertICC()
                            : font ? () => host.typeScene() : () => host.drawScene();
                        const warmups = icc === 0 ? 0 : 3;
                        for (let i = 0; i < warmups; i++) render();
                        const batchSize = spatial === 2 || effects === 2 || remaining > 0 ? 16 : 1;
                        const ms = [];
                        let pixels;
                        for (let i = 0; i < (icc === 0 ? 1 : 15); i++) {
                            const start = performance.now();
                            for (let j = 0; j < batchSize; j++) pixels = render();
                            ms.push((performance.now() - start) / batchSize);
                        }
                        let binary = '';
                        for (let i = 0; i < pixels.length; i += 8192)
                            binary += String.fromCharCode(...pixels.slice(i, i + 8192));
                        return { bytes: btoa(binary), ms, batchSize };
                    } finally { await host.close(); }
                }
                """, new { scene, font = font == null ? null : Convert.ToBase64String(font) });
            var bytes = result.GetProperty("bytes").GetBytesFromBase64();
            var actual = bytes;
            if (scene == "colour/png")
            {
                var png = ImageDocument.Load(bytes);
                Assert.Equal(640, png.Width);
                Assert.Equal(360, png.Height);
                Assert.True(png.Metadata.Icc.SequenceEqual(IccProfile.DisplayP3.Bytes));
                actual = png[0].Image.Pixels.ToArray();
            }
            Assert.Equal(expected.Length, actual.Length);
            var samples = result.GetProperty("ms").Deserialize<double[]>()!;
            var medianMs = samples.Order().ElementAt(samples.Length / 2);
            int differences = 0;
            for (int i = 0; i < actual.Length; i++)
                if (actual[i] != expected[i]) differences++;
            var (width, height) = scene switch
            {
                "icc16/0" => (289, 17),
                "remaining16/0" => (67, 31),
                "effects16/0" or "colour16/0" => (17, 13),
                "spatial16/0" => (23, 17),
                "spatial16/1" => (320, 180),
                "spatial16/2" => (360, 640),
                _ => (640, 360)
            };
            var report = new { browser = type.Name, browser.Version, width, height,
                warmups = scene == "icc16/0" ? 0 : 3, batchSize = result.GetProperty("batchSize").GetInt32(), samples, medianMs, transferBytes = bytes.Length, differentBytes = differences };
            await File.WriteAllTextAsync(Path.Combine(folder, type.Name + ".json"), JsonSerializer.Serialize(report));
            Assert.Equal(0, differences);
            if (scene.StartsWith("icc16/", StringComparison.Ordinal))
            {
                if (scene == "icc16/0")
                    await File.WriteAllBytesAsync(Path.Combine(folder, type.Name + ".rgba64le"), bytes);
                if (scene == "icc16/5")
                {
                    var png = ImageDocument16.Load(bytes);
                    Assert.Equal(16, png.BitDepth);
                    Assert.True(png.Metadata.Icc.SequenceEqual(IccProfile.DisplayP3.Bytes));
                    Assert.Equal(Icc16Scene.Render(1), System.Runtime.InteropServices.MemoryMarshal.AsBytes(png[0].Pixels).ToArray());
                    await File.WriteAllBytesAsync(Path.Combine(folder, type.Name + ".png"), bytes);
                }
                continue;
            }
            if (scene.StartsWith("remaining16/", StringComparison.Ordinal) ||
                scene.StartsWith("effects16/", StringComparison.Ordinal) ||
                scene.StartsWith("colour16/", StringComparison.Ordinal) ||
                scene.StartsWith("photo16/", StringComparison.Ordinal) ||
                scene.StartsWith("spatial16/", StringComparison.Ordinal)) continue;
            var image = RgbaImage.TakeOwnership(actual, 640, 360);
            byte[] preview = scene switch
            {
                "colour/png" => bytes,
                "colour" => new ImageDocument(image, new ImageMetadata(icc: IccProfile.DisplayP3.Bytes)).Encode(ImageFileFormat.Png),
                _ => image.GetBytes()
            };
            await File.WriteAllBytesAsync(Path.Combine(folder, type.Name + ".png"), preview);
        }
    }
}
