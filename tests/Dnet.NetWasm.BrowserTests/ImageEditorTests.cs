using System.Text;
using System.Text.RegularExpressions;
using Dnet.Image;
using Dnet.Image.Advanced;

namespace Dnet.NetWasm.BrowserTests;

/// <summary>
/// /ImageEditor against the AOT publish: Dnet.Blazor's ImageEditorShowcaseTests (choose, apply, download, edit again, cancel,
/// refuse invalid files, remove) plus gestures, default and reference engines and repeated edit cycles.
/// </summary>
public sealed class ImageEditorTests
{
    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Editable_project_roundtrips_photo_mask_blend_and_type(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/ImageEditor", lang: "en", browserName: browser);
        var page = s.Page;
        await page.Locator("#image-editor-file").SetInputFilesAsync(await CreateFixtureAsync(page, "image/png"));
        var editor = await ReadyEditorAsync(page);
        ILocator Button(string label) => editor.GetByRole(AriaRole.Button, new() { Name = label, Exact = true });
        async Task Click(string label)
        {
            await Button(label).ClickAsync();
            await Assertions.Expect(Button("Apply")).ToBeEnabledAsync();
        }
        const string canvas = ".dnet-editing-image-canvas";
        await Click("Layers");
        await Click("Highlight");
        await Click("Multiply");
        var opacity = editor.Locator("input[aria-label='Opacity (%)']");
        await opacity.FillAsync("50");
        await opacity.PressAsync("Tab");
        var mixed = await PixelAsync(page, canvas, 320, 200);
        Assert.NotEqual(new[] {235,185,30,255}, mixed);
        await Click("Ellipse mask");
        Assert.Equal(new[] {220,35,45,255}, await PixelAsync(page, canvas, 257, 163));
        await Click("Warm");
        await Assertions.Expect(Button("Multiply")).ToHaveAttributeAsync("aria-pressed", "true");
        await editor.Locator("input[aria-label='Text']").FillAsync("Alpes");
        await Click("Add text");
        await editor.Locator("input[aria-label='Text']").FillAsync("Montañas");
        await Click("Update text");
        var before = await editor.Locator(canvas).EvaluateAsync<string>("c => c.toDataURL()");
        var project = await page.RunAndWaitForDownloadAsync(() => Button("Save project").ClickAsync());
        var path = await project.PathAsync();
        Assert.NotNull(path);
        await Click("Delete");
        await Click("Delete");
        await Click("Flip horizontal");
        await Click("Layers");
        var picker = await page.RunAndWaitForFileChooserAsync(() => Button("Open project").ClickAsync());
        await picker.SetFilesAsync(path);
        await Assertions.Expect(Button("2 · Montañas")).ToBeVisibleAsync();
        Assert.Equal(before, await editor.Locator(canvas).EvaluateAsync<string>("c => c.toDataURL()"));
        await Click("1 · Highlight");
        await Assertions.Expect(opacity).ToHaveValueAsync("50");
        await Assertions.Expect(Button("Ellipse mask")).ToHaveAttributeAsync("aria-pressed", "true");
        await Assertions.Expect(Button("Multiply")).ToHaveAttributeAsync("aria-pressed", "true");
        await Click("Screen");
        await Click("Undo");
        Assert.Equal(before, await editor.Locator(canvas).EvaluateAsync<string>("c => c.toDataURL()"));
        var invalid = await page.RunAndWaitForFileChooserAsync(() => Button("Open project").ClickAsync());
        await invalid.SetFilesAsync(new FilePayload { Name = "bad.dnetimage", MimeType = "application/octet-stream", Buffer = [1,2,3] });
        await Assertions.Expect(editor.Locator("[role=alert]")).ToBeVisibleAsync();
        Assert.Equal(before, await editor.Locator(canvas).EvaluateAsync<string>("c => c.toDataURL()"));
        await Click("Revert photo adjustments");
        Assert.Equal(new[] {220,35,45,255}, await PixelAsync(page, canvas, 1, 1));
        await Assertions.Expect(Button("2 · Montañas")).ToBeVisibleAsync();
        Assert.Empty(s.AppErrors);
    }

    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Layers_load_on_demand_drag_undo_and_export_the_displayed_pixels(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Buttons", lang: "en", browserName: browser);
        var page = s.Page;
        await ContentSecurityPolicy.ApplyAsync(page.Context, ContentSecurityPolicy.Showcase);
        await s.GotoAsync("/ImageEditor?imageMax=320", lang: "en");
        await page.Locator("#image-editor-file").SetInputFilesAsync(await CreateFixtureAsync(page, "image/png"));
        var editor = await ReadyEditorAsync(page);
        const string canvas = ".dnet-editing-image-canvas";
        const string loaded = "performance.getEntriesByType('resource').some(r => r.name.includes('/layers/'))";
        ILocator Button(string label) => editor.GetByRole(AriaRole.Button, new() { Name = label, Exact = true });
        async Task Click(string label)
        {
            await Button(label).ClickAsync(new() { Timeout = 5000 });
            await Assertions.Expect(Button("Apply")).ToBeEnabledAsync();
            await Assertions.Expect(editor.Locator(".dnet-image-editor-error")).ToHaveCountAsync(0);
        }
        await Click("Layers");
        Assert.False(await page.EvaluateAsync<bool>(loaded));
        var original = await PixelAsync(page, canvas, 320, 200);
        await Click("Arrow");
        Assert.True(await page.EvaluateAsync<bool>(loaded));
        int[] orange = [255, 180, 0, 255];
        Assert.Equal(orange, await PixelAsync(page, canvas, 320, 200));
        await Click("Highlight");
        Assert.NotEqual(orange, await PixelAsync(page, canvas, 320, 200));
        await Click("Lower");
        Assert.Equal(orange, await PixelAsync(page, canvas, 320, 200));
        await Click("Delete");
        await Click("Hide");
        Assert.Equal(original, await PixelAsync(page, canvas, 320, 200));
        await Click("Show");
        await DragAsync(page, editor.Locator(canvas), -100, -55);
        Assert.Equal(original, await PixelAsync(page, canvas, 320, 200));
        await Click("Undo");
        Assert.Equal(orange, await PixelAsync(page, canvas, 320, 200));
        await Click("Redo");
        Assert.Equal(original, await PixelAsync(page, canvas, 320, 200));
        await editor.GetByRole(AriaRole.Textbox, new() { Name = "Text", Exact = true }).FillAsync("Hello");
        await Click("Add text");
        Assert.NotEqual(original, await PixelAsync(page, canvas, 320, 200));
        var png = await editor.Locator(canvas).EvaluateAsync<string>("c => c.toDataURL().split(',')[1]");
        var displayed = ImageDocument.Load(Convert.FromBase64String(png))[0].Image;
        await Button("Apply").ClickAsync();
        await WaitForPreviewAsync(page, "image/png", 320, 200);
        var actual = await DownloadAsync(page);
        Assert.Equal(Transform.Resize(displayed, 320, 200, SamplingFilter.Lanczos3).GetBytes(), actual);
        Assert.Empty(await ContentSecurityPolicy.ViolationsAsync(page));
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Layers_in_Spanish_preserve_the_selected_crop_on_a_narrow_screen()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/ImageEditor", theme: "dark", lang: "es", width: 390);
        var page = s.Page;
        await page.Locator("#image-editor-file").SetInputFilesAsync(await CreateFixtureAsync(page, "image/png"));
        var editor = page.Locator(".dnet-image-editor");
        await Assertions.Expect(editor.Locator(".dnet-crop-container")).ToBeVisibleAsync();
        await editor.Locator(".dnet-image-editor-ratios .dnet-chip", new() { HasTextString = "1:1" }).ClickAsync();
        var fields = editor.Locator(".dnet-image-editor-fields input");
        var width = int.Parse(await fields.Nth(2).InputValueAsync());
        var height = int.Parse(await fields.Nth(3).InputValueAsync());
        Assert.InRange(width, 1, 639);
        await editor.GetByRole(AriaRole.Button, new() { Name = "Capas", Exact = true }).ClickAsync();
        await editor.GetByRole(AriaRole.Button, new() { Name = "Flecha", Exact = true }).ClickAsync();
        await Assertions.Expect(editor.GetByRole(AriaRole.Button, new() { Name = "Ocultar", Exact = true })).ToBeVisibleAsync();
        await CheckLayoutAsync(page);
        await editor.Locator(".dnet-image-editor-primary").ClickAsync();
        await WaitForPreviewAsync(page, "image/png", width, height);
        var result = ImageDocument.Load(await DownloadAsync(page))[0].Image;
        Assert.Equal(new byte[] { 255, 180, 0, 255 }, result.Pixels.Slice(4 * (width * (height / 2) + width / 2), 4).ToArray());
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Layers_numeric_edits_survive_flattening_and_do_not_reappear_on_undo()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/ImageEditor", lang: "en");
        var page = s.Page;
        await page.Locator("#image-editor-file").SetInputFilesAsync(await CreateFixtureAsync(page, "image/png"));
        var editor = await ReadyEditorAsync(page);
        ILocator Button(string label) => editor.GetByRole(AriaRole.Button, new() { Name = label, Exact = true });
        async Task Click(string label)
        {
            await Button(label).ClickAsync();
            await Assertions.Expect(Button("Apply")).ToBeEnabledAsync();
        }
        await Click("Layers");
        await Click("Arrow");
        var fields = editor.Locator(".dnet-image-editor-fields input:visible");
        await fields.Nth(0).FillAsync("100");
        await fields.Nth(0).PressAsync("Tab");
        await fields.Nth(2).FillAsync("60");
        await fields.Nth(2).PressAsync("Tab");
        int[] orange = [255, 180, 0, 255];
        const string canvas = ".dnet-editing-image-canvas";
        Assert.Equal(orange, await PixelAsync(page, canvas, 100, 200));
        Assert.NotEqual(orange, await PixelAsync(page, canvas, 55, 200));
        await Click("Flip horizontal");
        Assert.Equal(orange, await PixelAsync(page, canvas, 539, 200));
        await Click("Layers");
        await Assertions.Expect(Button("Undo")).ToBeDisabledAsync();
        await Click("Highlight");
        await Click("Undo");
        Assert.Equal(orange, await PixelAsync(page, canvas, 539, 200));
        await Button("Apply").ClickAsync();
        await WaitForPreviewAsync(page, "image/png", 640, 400);
        var result = ImageDocument.Load(await DownloadAsync(page))[0].Image;
        Assert.Equal(new byte[] { 255, 180, 0, 255 }, result.Pixels.Slice(4 * (200 * 640 + 539), 4).ToArray());
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Layers_repaint_only_affected_pixels_on_a_4K_drag_and_reset_the_session()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/ImageEditor", lang: "en");
        var page = s.Page;
        var file = await CreateFixtureAsync(page, "image/png", 6, 360);
        await page.Locator("#image-editor-file").SetInputFilesAsync(file);
        var editor = await ReadyEditorAsync(page);
        var canvas = editor.Locator(".dnet-editing-image-canvas");
        async Task Click(string label)
        {
            await editor.GetByRole(AriaRole.Button, new() { Name = label, Exact = true }).ClickAsync();
            await Assertions.Expect(editor.GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true })).ToBeEnabledAsync();
        }
        await Click("Layers");
        await Click("Arrow");
        await canvas.EvaluateAsync("""
            canvas => {
                const ctx = canvas.getContext("2d");
                const draw = ctx.drawImage.bind(ctx);
                window.patches = [];
                window.dragTimes = [];
                const request = window.requestAnimationFrame.bind(window);
                window.requestAnimationFrame = callback => request(timestamp => {
                    const before = patches.length;
                    const start = performance.now();
                    callback(timestamp);
                    if (patches.length > before) dragTimes.push(performance.now() - start);
                });
                ctx.drawImage = (...args) => {
                    if (args.length === 9) patches.push(args[7] * args[8]);
                    else if (args.length === 3) patches.push(args[0].width * args[0].height);
                    return draw(...args);
                };
            }
            """);
        await DragAsync(page, canvas, 100, 50);
        var patches = await page.EvaluateAsync<int[]>("patches");
        Assert.NotEmpty(patches);
        Assert.All(patches, area => Assert.InRange(area, 1, 3840 * 2160 / 4));
        Console.WriteLine($"4K drag, {patches.Length} Canvas draws, max rectangle {patches.Max()} pixels, mean {patches.Average():F0}");
        var times = await page.EvaluateAsync<double[]>("dragTimes");
        if (times.Length > 0) Console.WriteLine($"4K drag, {times.Length} animation callbacks, mean {times.Average():F2} ms");
        await Click("Reset");
        await Click("Layers");
        await Click("Highlight");
        await Click("Hide");
        await editor.GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true }).ClickAsync();
        await WaitForPreviewAsync(page, "image/png", 3840, 2160);
        Assert.Equal(file.Buffer, await DownloadAsync(page));
        Assert.Empty(s.AppErrors);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WebGpu_point_adjustments_match_the_managed_photo_and_fall_back(bool available)
    {
        if (!ShowcaseServer.Enabled) return;
        using var playwright = await Playwright.CreateAsync();
        bool hardware = available && Environment.GetEnvironmentVariable("DNET_IMAGE_HARDWARE") == "true";
        await using var browser = await playwright.Chromium.LaunchAsync(new()
        {
            Channel = hardware ? "chromium" : null,
            Args = hardware ? (OperatingSystem.IsMacOS() ? ["--use-angle=metal"] : []) : OperatingSystem.IsLinux()
                ? ["--enable-unsafe-webgpu", "--use-angle=swiftshader", "--enable-features=Vulkan", "--use-vulkan=swiftshader"]
                : ["--enable-unsafe-webgpu", "--use-angle=swiftshader"]
        });
        var page = await browser.NewPageAsync();
        await ContentSecurityPolicy.ApplyAsync(page.Context, ContentSecurityPolicy.Showcase);
        page.Console += (_, message) => { if (message.Text.Contains("WebGPU fallback")) Console.WriteLine(message.Text); };
        if (!available) await page.AddInitScriptAsync("Object.defineProperty(navigator,'gpu',{value:{requestAdapter:async()=>null}})");
        await page.AddInitScriptAsync("""
            window.transfers = [];
            window.uploads = 0;
            if (globalThis.GPUQueue) {
                const copy = GPUQueue.prototype.copyExternalImageToTexture;
                GPUQueue.prototype.copyExternalImageToTexture = function (...args) {
                    uploads++;
                    return copy.apply(this,args);
                };
            }
            window.Worker = class extends Worker {
                postMessage(message, transfer) {
                    if (message.type === "edit") transfers.push(message.buffer.byteLength);
                    super.postMessage(message, transfer);
                }
            };
            """);
        await page.GotoAsync($"{await ShowcaseServer.BaseUrlAsync()}/ImageEditor?lang=en&imageGpu=1&imageMax=320");
        await page.Locator("html[data-showcase-ready='true']").WaitForAsync(new() { State = WaitForSelectorState.Attached });
        var file = await CreateFixtureAsync(page, "image/png");
        await page.Locator("#image-editor-file").SetInputFilesAsync(file);
        var editor = await ReadyEditorAsync(page);
        var canvas = editor.Locator(".dnet-editing-image-canvas");
        Assert.False(await page.EvaluateAsync<bool>("performance.getEntriesByType('resource').some(r => r.name.includes('/gpu/'))"));
        await editor.GetByRole(AriaRole.Button, new() { Name = "Warm", Exact = true }).ClickAsync();
        await Assertions.Expect(canvas).ToHaveAttributeAsync("data-image-backend", available ? "webgpu" : "cpu");
        var transfers = await page.EvaluateAsync<int[]>("transfers");
        Assert.Equal(available ? new[] { 1024 } : new[] { 1024, 640 * 400 * 4 }, transfers);
        var expected = ImageDocument.Load(file.Buffer)[0].Image;
        new ImagePipeline8().Exposure(.25).Temperature(18).Levels(3,249,1.08).Apply(expected);
        foreach (var label in new[] { "Blur", "Edges" })
        {
            await editor.GetByRole(AriaRole.Button, new() { Name = label, Exact = true }).ClickAsync();
            await Assertions.Expect(editor.GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true })).ToBeEnabledAsync();
            await Assertions.Expect(canvas).ToHaveAttributeAsync("data-image-backend", available ? "webgpu" : "cpu");
        }
        if (available)
        {
            Assert.Equal(new[] { 1024 }, await page.EvaluateAsync<int[]>("transfers"));
            Assert.Equal(1, await page.EvaluateAsync<int>("uploads"));
        }
        Convolution.GaussianBlur(expected, 4);
        Convolution.SobelGlobal(expected);
        await editor.GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true }).ClickAsync();
        await WaitForPreviewAsync(page, "image/png", 320, 200);
        Assert.Equal(Transform.Resize(expected,320,200,SamplingFilter.Lanczos3).GetBytes(), await DownloadAsync(page));
        Assert.Empty(await ContentSecurityPolicy.ViolationsAsync(page));
    }

    [Theory]
    [InlineData("chromium", false)]
    [InlineData("webkit", false)]
    [InlineData("chromium", true)]
    [InlineData("webkit", true)]
    public async Task Photo_presets_match_the_managed_pipeline_and_reset(string browser, bool blocked)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Buttons", lang: "en", browserName: browser);
        var page = s.Page;
        await ContentSecurityPolicy.ApplyAsync(page.Context, ContentSecurityPolicy.Showcase);
        await page.AddInitScriptAsync("""
            window.edits = 0;
            window.Worker = class extends Worker {
                postMessage(data, transfer) {
                    if (data.type === "edit") this.addEventListener("message", e => {
                        if (e.data.result?.length) edits++;
                    }, { once: true });
                    super.postMessage(data, transfer);
                }
            };
            """);
        await s.GotoAsync("/ImageEditor?imageMax=320", lang: "en");
        if (blocked) await page.EvaluateAsync("window.Worker = undefined");
        var file = await CreateFixtureAsync(page, "image/png");
        await page.Locator("#image-editor-file").SetInputFilesAsync(file);
        var editor = await ReadyEditorAsync(page);
        var expected = ImageDocument.Load(file.Buffer)[0].Image;
        async Task Click(string label)
        {
            await editor.GetByRole(AriaRole.Button, new() { Name = label, Exact = true }).ClickAsync();
            await Assertions.Expect(editor.GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true })).ToBeEnabledAsync();
        }
        await Click("Warm");
        await Click("Blur");
        await Click("Edges");
        Assert.Equal(blocked ? 0 : 3, await page.EvaluateAsync<int>("edits"));
        await Click("Reset");
        Assert.Equal(new[] { 220, 35, 45, 255 }, await PixelAsync(page, ".dnet-editing-image-canvas", 2, 2));
        await Click("Warm");
        await Click("Blur");
        await Click("Edges");
        new ImagePipeline8().Exposure(0.25).Temperature(18).Levels(3, 249, 1.08).Apply(expected);
        Convolution.GaussianBlur(expected, 4);
        Convolution.SobelGlobal(expected);
        await editor.GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true }).ClickAsync();
        await WaitForPreviewAsync(page, "image/png", 320, 200);
        var actual = await DownloadAsync(page);
        Assert.Equal(Transform.Resize(expected, 320, 200, SamplingFilter.Lanczos3).GetBytes(), actual);
        Assert.Empty(await ContentSecurityPolicy.ViolationsAsync(page));
        Assert.Empty(s.AppErrors);
    }

    [Theory]
    [InlineData("light", 1440, "image/png", "chromium")]
    [InlineData("dark", 1440, "image/jpeg", "chromium")]
    [InlineData("light", 390, "image/jpeg", "chromium")]
    [InlineData("dark", 390, "image/png", "chromium")]
    [InlineData("light", 1440, "image/jpeg", "webkit")]
    public async Task Local_images_can_be_saved_downloaded_edited_and_cleared_while_invalid_inputs_keep_the_last_result(
        string theme, int width, string mime, string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/ImageEditor", theme, "en", browser, width, 1000);
        var page = s.Page;
        var preview = page.Locator("#image-editor-result-image");
        var input = page.Locator("#image-editor-file");
        await Assertions.Expect(page.Locator("#image-editor-result-empty")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#image-editor-download")).ToHaveCountAsync(0);
        await CheckLayoutAsync(page);

        await page.Locator("#image-editor-demo").FocusAsync();
        await page.Locator("#image-editor-demo").PressAsync("Enter");
        var editor = await ReadyEditorAsync(page);
        await CheckLayoutAsync(page);
        await editor.GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true }).ClickAsync();
        await WaitForPreviewAsync(page, "image/png", 186, 186);
        await Assertions.Expect(page.Locator("#image-editor-result-name")).ToHaveTextAsync("blazor-logo-editada.png");
        var demoBytes = await DownloadAsync(page);
        var source = await page.APIRequest.GetAsync($"{s.BaseUrl}/img/blazor-logo.png");
        Assert.True(source.Ok, $"Local image fixture returned HTTP {source.Status}.");
        Assert.Equal(await source.BodyAsync(), demoBytes);
        var savedDemo = await preview.GetAttributeAsync("src");

        await page.Locator("#image-editor-reopen").ClickAsync();
        editor = await ReadyEditorAsync(page);
        await editor.GetByRole(AriaRole.Button, new() { Name = "Cancel", Exact = true }).ClickAsync();
        await Assertions.Expect(page.Locator(".dnet-image-editor")).ToHaveCountAsync(0);
        await Assertions.Expect(preview).ToHaveAttributeAsync("src", savedDemo!);
        await Assertions.Expect(page.Locator("#image-editor-status")).ToContainTextAsync("Editing cancelled");

        await input.SetInputFilesAsync(new FilePayload
        {
            Name = "unsupported.svg", MimeType = "image/svg+xml", Buffer = Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'/>"),
        });
        await Assertions.Expect(page.Locator("#image-editor-error")).ToContainTextAsync("format is not supported");
        await Assertions.Expect(preview).ToHaveAttributeAsync("src", savedDemo!);
        await Assertions.Expect(page.Locator(".dnet-image-editor")).ToHaveCountAsync(0);
        await input.SetInputFilesAsync(new FilePayload
        {
            Name = "invalid.png", MimeType = "image/png", Buffer = Encoding.UTF8.GetBytes("This is not an image."),
        });
        await Assertions.Expect(page.Locator("#image-editor-error")).ToContainTextAsync("does not contain a valid");
        await Assertions.Expect(preview).ToHaveAttributeAsync("src", savedDemo!);

        // A valid signature does not imply the browser can decode the image.
        await input.SetInputFilesAsync(new FilePayload
        {
            Name = "truncated.png", MimeType = "image/png", Buffer = [137, 80, 78, 71, 13, 10, 26, 10],
        });
        editor = page.Locator(".dnet-image-editor");
        await Assertions.Expect(editor.GetByRole(AriaRole.Alert)).ToBeVisibleAsync();
        await Assertions.Expect(editor.GetByRole(AriaRole.Alert)).ToHaveTextAsync("The image could not be opened. Cancel and select another image.");
        await Assertions.Expect(editor.GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true })).ToBeDisabledAsync();
        await editor.GetByRole(AriaRole.Button, new() { Name = "Cancel", Exact = true }).ClickAsync();
        await Assertions.Expect(page.Locator(".dnet-image-editor")).ToHaveCountAsync(0);
        await Assertions.Expect(preview).ToHaveAttributeAsync("src", savedDemo!);

        var fixture = await CreateFixtureAsync(page, mime);
        await input.SetInputFilesAsync(fixture);
        editor = await ReadyEditorAsync(page);
        await Assertions.Expect(editor.Locator(".dnet-image-editor-subtitle")).ToContainTextAsync("640 × 400 px");
        var apply = editor.GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true });
        await apply.FocusAsync();
        await apply.PressAsync("Enter");
        await WaitForPreviewAsync(page, mime, 640, 400);
        var extension = mime == "image/png" ? "png" : "jpg";
        await Assertions.Expect(page.Locator("#image-editor-result-name")).ToHaveTextAsync($"workspace-fixture-editada.{extension}");
        await Assertions.Expect(page.Locator("#image-editor-result-format")).ToHaveTextAsync(mime == "image/png" ? "PNG" : "JPEG");
        await Assertions.Expect(page.Locator("#image-editor-error")).ToHaveCountAsync(0);
        Assert.Equal(fixture.Buffer, await DownloadAsync(page));

        await page.Locator("#image-editor-reopen").ClickAsync();
        editor = await ReadyEditorAsync(page);
        await editor.GetByRole(AriaRole.Button, new() { Name = "Rotate right", Exact = true }).ClickAsync();
        await Assertions.Expect(editor.Locator(".dnet-image-editor-subtitle")).ToContainTextAsync("400 × 640 px");
        await editor.GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true }).ClickAsync();
        await WaitForPreviewAsync(page, mime, 400, 640);
        await Assertions.Expect(page.Locator("#image-editor-result-name")).ToHaveTextAsync($"workspace-fixture-editada.{extension}");
        var editedBytes = await DownloadAsync(page);
        Assert.False(fixture.Buffer.SequenceEqual(editedBytes));
        Assert.True(editedBytes.Length > 0);
        var corner = await CornerAsync(preview);
        Assert.True(corner[1] > corner[0] + 50 && corner[1] > corner[2] + 40,
            $"The rotated top-left corner should come from the green bottom-left quadrant: {string.Join(",", corner)}.");
        await CheckLayoutAsync(page);

        await page.Locator("#image-editor-clear").ClickAsync();
        await Assertions.Expect(page.Locator("#image-editor-result-empty")).ToBeVisibleAsync();
        await Assertions.Expect(preview).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("#image-editor-download")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("#image-editor-status")).ToContainTextAsync("Result removed");
        await page.Locator("#image-editor-demo").ClickAsync();
        editor = await ReadyEditorAsync(page);
        await editor.GetByRole(AriaRole.Button, new() { Name = "Cancel", Exact = true }).ClickAsync();
        await Assertions.Expect(page.Locator("#image-editor-result-empty")).ToBeVisibleAsync();
        Assert.Empty(s.AppErrors);
    }

    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Ratios_fields_gestures_zoom_flip_crop_and_reset_edit_the_picture_as_in_Dnet_Blazor(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/ImageEditor", "light", "en", browser, 1440, 1000);
        var page = s.Page;
        await page.Locator("#image-editor-demo").ClickAsync();
        var editor = await ReadyEditorAsync(page);
        var container = editor.Locator(".dnet-crop-container");
        var fields = editor.Locator(".dnet-image-editor-fields input");
        async Task<string> Fields() => string.Join(",", await fields.EvaluateAllAsync<string[]>("els => els.map(e => e.value)"));
        async Task Chip(string text) => await editor.Locator(".dnet-image-editor-ratios .dnet-chip", new() { HasTextString = text }).ClickAsync();
        async Task<string> Chips() => string.Join(" ", await editor.Locator(".dnet-image-editor-ratios .dnet-chip").EvaluateAllAsync<string[]>(
            "els => els.map(e => e.textContent.trim() + '=' + e.getAttribute('aria-pressed'))"));

        await Assertions.Expect(container).ToHaveAttributeAsync("style", "--_crop-left:43px;--_crop-top:43px;--_crop-width:100px;--_crop-height:100px;");
        await Assertions.Expect(editor.Locator(".dnet-crop-box-size")).ToHaveTextAsync("100 × 100");
        Assert.Equal("43,43,100,100", await Fields());
        Assert.Equal("Free=true 1:1=false 4:3=false 16:9=false", await Chips());

        await Chip("16:9");
        await Assertions.Expect(container).ToHaveAttributeAsync("style", "--_crop-left:43px;--_crop-top:43px;--_crop-width:100px;--_crop-height:56px;");
        await Chip("16:9");
        await Chip("Free");
        Assert.Equal("Free=true 1:1=false 4:3=false 16:9=false", await Chips());

        await fields.Nth(0).FillAsync("10");
        await fields.Nth(0).PressAsync("Tab");
        await Assertions.Expect(container).ToHaveAttributeAsync("style", "--_crop-left:10px;--_crop-top:43px;--_crop-width:100px;--_crop-height:56px;");
        await fields.Nth(2).FillAsync("150");
        await fields.Nth(2).PressAsync("Tab");
        await Assertions.Expect(editor.Locator(".dnet-crop-box-size")).ToHaveTextAsync("150 × 56");
        Assert.Equal("10,43,150,56", await Fields());

        await DragAsync(page, editor.Locator(".dnet-crop-box"), 0, 20);
        await Assertions.Expect(container).ToHaveAttributeAsync("style", "--_crop-left:10px;--_crop-top:63px;--_crop-width:150px;--_crop-height:56px;");
        Assert.Equal("10,63,150,56", await Fields());
        await DragAsync(page, editor.Locator(".dnet-crop-box-resizer-bottom-right"), -30, 20);
        await Assertions.Expect(container).ToHaveAttributeAsync("style", "--_crop-left:10px;--_crop-top:63px;--_crop-width:120px;--_crop-height:76px;");
        await Assertions.Expect(editor.Locator(".dnet-crop-box-size")).ToHaveTextAsync("120 × 76");
        await Assertions.Expect(editor.Locator(".dnet-image-preview-canvas")).ToHaveAttributeAsync("width", "120");

        await editor.GetByRole(AriaRole.Button, new() { Name = "Zoom in", Exact = true }).ClickAsync();
        await Assertions.Expect(editor.Locator(".dnet-image-editor-zoom-value")).ToHaveTextAsync("150%");
        // The rectangle scales with the picture; the top edge comes from the pointer, which can land between pixels.
        await Assertions.Expect(container).ToHaveAttributeAsync("style", new Regex(@"^--_crop-left:15px;--_crop-top:9[45](\.5)?px;--_crop-width:180px;--_crop-height:114px;$"));
        Assert.Equal("10,63,120,76", await Fields());
        await editor.GetByRole(AriaRole.Button, new() { Name = "Zoom out", Exact = true }).ClickAsync();
        await Assertions.Expect(editor.Locator(".dnet-image-editor-zoom-value")).ToHaveTextAsync("100%");

        var before = await PixelAsync(page, ".dnet-editing-image-canvas", 2, 2);
        await editor.GetByRole(AriaRole.Button, new() { Name = "Flip horizontal", Exact = true }).ClickAsync();
        await editor.GetByRole(AriaRole.Button, new() { Name = "Flip horizontal", Exact = true }).ClickAsync();
        Assert.Equal(before, await PixelAsync(page, ".dnet-editing-image-canvas", 2, 2));   // two flips are lossless

        await editor.GetByRole(AriaRole.Button, new() { Name = "Crop", Exact = true }).ClickAsync();
        await Assertions.Expect(editor.Locator(".dnet-image-editor-subtitle")).ToHaveTextAsync("120 × 76 px");
        await Assertions.Expect(editor.Locator(".dnet-image-editor-caption")).ToHaveTextAsync("120 × 76 px");
        await Assertions.Expect(editor.Locator(".dnet-editing-image-canvas")).ToHaveAttributeAsync("width", "120");
        Assert.Equal("0,0,120,76", await Fields());

        await editor.GetByRole(AriaRole.Button, new() { Name = "Reset", Exact = true }).ClickAsync();
        await Assertions.Expect(editor.Locator(".dnet-image-editor-subtitle")).ToHaveTextAsync("186 × 186 px");
        await Assertions.Expect(container).ToHaveAttributeAsync("style", "--_crop-left:43px;--_crop-top:43px;--_crop-width:100px;--_crop-height:100px;");
        Assert.Equal("Free=true 1:1=false 4:3=false 16:9=false", await Chips());

        // The toolbar's tooltips, after their delay.
        await editor.GetByRole(AriaRole.Button, new() { Name = "Rotate left", Exact = true }).HoverAsync();
        await Assertions.Expect(page.Locator(".dnet-tooltip")).ToHaveTextAsync("Rotate left");
        await page.Mouse.MoveAsync(1, 1);
        await Assertions.Expect(page.Locator(".dnet-tooltip")).ToHaveCountAsync(0);

        // A cropped selection is what Apply hands over.
        await Chip("1:1");
        await editor.GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true }).ClickAsync();
        await WaitForPreviewAsync(page, "image/png", 100, 100);
        Assert.Empty(s.AppErrors);
    }

    [Theory]
    [InlineData("image/png", "chromium")]
    [InlineData("image/jpeg", "chromium")]
    [InlineData("image/png", "webkit")]
    public async Task Default_editor_matches_capped_downloads_without_requesting_Photon(string mime, string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/ImageEditor?imageMax=320", "light", "en", browser);
        var page = s.Page;
        var file = await CreateFixtureAsync(page, mime);
        var requests = new List<string>();
        page.Request += (_, request) =>
        {
            if (request.Url.Contains("/photon/photon_rs", StringComparison.Ordinal)
                || request.Url.EndsWith("/worker/dispatch.mjs", StringComparison.Ordinal)) requests.Add(request.Url);
        };

        async Task<byte[]> Edit()
        {
            await page.Locator("#image-editor-file").SetInputFilesAsync(file);
            var editor = await ReadyEditorAsync(page);
            foreach (var action in new[] { "Rotate right", "Flip horizontal", "Apply" })
                await editor.GetByRole(AriaRole.Button, new() { Name = action, Exact = true }).ClickAsync();
            await WaitForPreviewAsync(page, mime, 200, 320);
            return await DownloadAsync(page);
        }

        var managed = await Edit();
        Assert.DoesNotContain(requests, url => url.Contains("/photon/photon_rs", StringComparison.Ordinal));
        requests.Clear();
        Assert.False(await page.EvaluateAsync<bool>("performance.getEntriesByType('resource').some(e => e.name.includes('/photon/photon_rs'))"));
        // Only the explicit reference run can fetch the pinned files. The app publishes neither.
        var reference = Path.Combine(ShowcaseServer.FindRoot(), "tools/e2e/image/reference");
        foreach (var fileName in new[] { "photon_rs.js", "photon_rs_bg.wasm" })
        {
            await page.RouteAsync("**/_content/Dnet.NetWasm.ImageEditor/photon/" + fileName,
                route => route.FulfillAsync(new()
                {
                    Path = Path.Combine(reference, fileName),
                    ContentType = fileName.EndsWith(".js", StringComparison.Ordinal) ? "text/javascript" : "application/wasm"
                }));
        }
        await s.GotoAsync("/ImageEditor?imageEngine=original&imageMax=320", "light", "en");
        var original = await Edit();
        Assert.DoesNotContain(requests, url => url.EndsWith("/worker/dispatch.mjs", StringComparison.Ordinal));
        Assert.Contains(requests, url => url.EndsWith("photon_rs_bg.wasm", StringComparison.Ordinal));
        Assert.NotEmpty(original);
        Assert.Equal(original, managed);
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Default_editor_exports_a_reduced_image_without_the_original_module()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Buttons", lang: "en");
        var page = s.Page;
        var requests = new List<string>();
        page.Request += (_, request) => requests.Add(request.Url);
        await s.GotoAsync("/ImageEditor?imageMax=96", lang: "en");
        await page.Locator("#image-editor-demo").ClickAsync();
        var editor = await ReadyEditorAsync(page);
        await editor.GetByRole(AriaRole.Button, new() { Name = "Rotate right", Exact = true }).ClickAsync();
        await editor.GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true }).ClickAsync();
        await WaitForPreviewAsync(page, "image/png", 96, 96);
        Assert.DoesNotContain(requests, url => url.Contains("/photon/", StringComparison.Ordinal));
        Assert.Empty(s.AppErrors);
    }

    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Capped_edits_start_workers_only_above_one_band_and_close_them_on_reset(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Buttons", lang: "en", browserName: browser);
        var page = s.Page;
        await ContentSecurityPolicy.ApplyAsync(page.Context, ContentSecurityPolicy.Showcase);
        await page.AddInitScriptAsync("""
            window.jobs = { workers: 0, closed: 0, encodes: 0 };
            window.Worker = class extends Worker {
                constructor(...args) { super(...args); jobs.workers++; }
                postMessage(data, transfer) {
                    if (data.type === "encode") this.addEventListener("message", e => {
                        if (e.data.result?.length) jobs.encodes++;
                    }, { once: true });
                    super.postMessage(data, transfer);
                }
                terminate() { jobs.closed++; super.terminate(); }
            };
            """);
        foreach (var (scale, cap) in new[] { (1, 640), (1, 320), (2, 640) })
        {
            var file = await CreateFixtureAsync(page, "image/png", scale);
            await s.GotoAsync($"/ImageEditor?imageMax={cap}", lang: "en");
            await page.Locator("#image-editor-file").SetInputFilesAsync(file);
            var editor = await ReadyEditorAsync(page);
            async Task Click(string label) =>
                await editor.GetByRole(AriaRole.Button, new() { Name = label, Exact = true }).ClickAsync();
            Assert.Equal(0, await page.EvaluateAsync<int>("jobs.workers"));
            await Click("Flip horizontal");
            int expected = scale == 2 ? 1 : 0;
            Assert.Equal(expected, await page.EvaluateAsync<int>("jobs.workers"));
            await Click("Reset");
            Assert.Equal(expected, await page.EvaluateAsync<int>("jobs.closed"));
            await Click("Rotate right");
            await Click("Flip horizontal");
            Assert.Equal(expected * 2, await page.EvaluateAsync<int>("jobs.workers"));
            await Click("Apply");
            await WaitForPreviewAsync(page, "image/png", cap * 5 / 8, cap);
            Assert.Equal(expected, await page.EvaluateAsync<int>("jobs.encodes"));
            Assert.Equal(expected * 2, await page.EvaluateAsync<int>("jobs.closed"));
            Assert.Empty(await ContentSecurityPolicy.ViolationsAsync(page));
        }
        Assert.Empty(s.AppErrors);
    }

    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Large_exports_use_workers_lazily_and_match_the_blocked_worker_fallback(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Buttons", lang: "en", browserName: browser);
        var page = s.Page;
        await ContentSecurityPolicy.ApplyAsync(page.Context, ContentSecurityPolicy.Showcase);
        await page.AddInitScriptAsync("""
            window.jobs = { workers: 0, closed: 0, encodes: 0, blocked: 0 };
            window.Worker = class extends Worker {
                constructor(...args) {
                    if (window.blockWorkers) {
                        jobs.blocked++;
                        throw new DOMException("Worker disabled by host", "SecurityError");
                    }
                    super(...args);
                    jobs.workers++;
                }
                postMessage(data, transfer) {
                    if (data.type === "encode") this.addEventListener("message", e => {
                        if (e.data.result?.length) jobs.encodes++;
                    }, { once: true });
                    super.postMessage(data, transfer);
                }
                terminate() { jobs.closed++; super.terminate(); }
            };
            """);
        await s.GotoAsync("/ImageEditor?imageMax=512", lang: "en");
        var file = await CreateFixtureAsync(page, "image/png", 4);
        async Task<byte[]> Export()
        {
            await page.Locator("#image-editor-file").SetInputFilesAsync(file);
            var editor = await ReadyEditorAsync(page);
            await editor.GetByRole(AriaRole.Button, new() { Name = "Flip horizontal", Exact = true }).ClickAsync();
            await editor.GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true }).ClickAsync();
            await WaitForPreviewAsync(page, "image/png", 512, 320);
            return await DownloadAsync(page);
        }

        Assert.Equal(0, await page.EvaluateAsync<int>("jobs.workers"));
        var parallel = await Export();
        Assert.Equal(1, await page.EvaluateAsync<int>("jobs.encodes"));
        Assert.True(await page.EvaluateAsync<bool>("jobs.workers > 0 && jobs.workers === jobs.closed"));
        await page.Locator("#image-editor-clear").ClickAsync();
        await page.EvaluateAsync("window.blockWorkers = true");
        Assert.Equal(parallel, await Export());
        Assert.Equal(1, await page.EvaluateAsync<int>("jobs.blocked"));
        Assert.Empty(await ContentSecurityPolicy.ViolationsAsync(page));
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Repeated_edit_cycles_leave_no_nodes_listeners_or_heap_behind()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/ImageEditor", lang: "en", browserName: "chromium");
        var page = s.Page;
        var cdp = await page.Context.NewCDPSessionAsync(page);
        await cdp.SendAsync("Performance.enable");

        async Task<(double Nodes, double Listeners, double Heap, int Attached)> Measure()
        {
            await cdp.SendAsync("HeapProfiler.collectGarbage");
            await cdp.SendAsync("HeapProfiler.collectGarbage");
            var metrics = (await cdp.SendAsync("Performance.getMetrics"))!.Value.GetProperty("metrics");
            double nodes = 0, listeners = 0, heap = 0;
            foreach (var metric in metrics.EnumerateArray())
            {
                var name = metric.GetProperty("name").GetString();
                if (name == "Nodes") nodes = metric.GetProperty("value").GetDouble();
                if (name == "JSEventListeners") listeners = metric.GetProperty("value").GetDouble();
                if (name == "JSHeapUsedSize") heap = metric.GetProperty("value").GetDouble();
            }

            var attached = await page.EvaluateAsync<int>("(() => { let n = 0; const w = document.createTreeWalker(document, NodeFilter.SHOW_ALL); while (w.nextNode()) n++; return n; })()");
            return (nodes, listeners, heap, attached);
        }

        // Open the sample's logo, turn it, apply (an export through the browser) and clear; then open and cancel.
        async Task Once()
        {
            await page.Locator("#image-editor-demo").ClickAsync();
            var editor = await ReadyEditorAsync(page);
            await editor.GetByRole(AriaRole.Button, new() { Name = "Rotate right", Exact = true }).ClickAsync();
            await editor.GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true }).ClickAsync();
            await page.Locator("#image-editor-result-image").WaitForAsync();
            await page.Locator("#image-editor-clear").ClickAsync();
            await page.Locator("#image-editor-demo").ClickAsync();
            editor = await ReadyEditorAsync(page);
            await editor.GetByRole(AriaRole.Button, new() { Name = "Cancel", Exact = true }).ClickAsync();
            await page.Locator(".cdk-overlay-pane").WaitForAsync(new() { State = WaitForSelectorState.Detached });
        }

        await Once();
        var warm = await Measure();
        for (var i = 0; i < 25; i++) await Once();
        var first = await Measure();
        for (var i = 0; i < 25; i++) await Once();
        var second = await Measure();
        var report = $"attached {warm.Attached} → {first.Attached} → {second.Attached}; live nodes {warm.Nodes} → {first.Nodes} → {second.Nodes}; " +
            $"listeners {warm.Listeners} → {first.Listeners} → {second.Listeners}; JS heap {warm.Heap / 1048576:0.0} → {first.Heap / 1048576:0.0} → {second.Heap / 1048576:0.0} MiB";
        Assert.True(first.Attached == warm.Attached && second.Attached == warm.Attached, report);
        Assert.True(first.Listeners <= warm.Listeners && second.Listeners <= warm.Listeners, report);
        Assert.True(second.Nodes <= first.Nodes, report);
        Assert.True(second.Heap <= first.Heap + 2 * 1048576, report);
        Assert.Empty(s.AppErrors);
        Console.WriteLine("Image editor cycles: " + report);
    }

    private static async Task<ILocator> ReadyEditorAsync(IPage page)
    {
        var editor = page.Locator(".dnet-image-editor");
        await Assertions.Expect(editor).ToBeVisibleAsync();
        await Assertions.Expect(editor.GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true })).ToBeEnabledAsync();
        await Assertions.Expect(editor.Locator(".dnet-crop-container")).ToBeVisibleAsync();
        await page.WaitForFunctionAsync("() => document.querySelector('.dnet-editing-image-canvas')?.width > 1");
        return editor;
    }

    private static async Task WaitForPreviewAsync(IPage page, string mime, int width, int height)
    {
        await Assertions.Expect(page.Locator(".dnet-image-editor")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("#image-editor-result-image")).ToHaveAttributeAsync("src", new Regex($"^data:{Regex.Escape(mime)};base64,"));
        await page.WaitForFunctionAsync("""
            expected => {
                const image = document.getElementById('image-editor-result-image');
                return image?.complete && image.naturalWidth === expected.width && image.naturalHeight === expected.height;
            }
            """, new { width, height });
    }

    private static async Task<byte[]> DownloadAsync(IPage page)
    {
        var link = page.Locator("#image-editor-download");
        var filename = await link.GetAttributeAsync("download");
        var download = await page.RunAndWaitForDownloadAsync(() => link.ClickAsync());
        Assert.Equal(filename, download.SuggestedFilename);
        Assert.Null(await download.FailureAsync());
        return await File.ReadAllBytesAsync((await download.PathAsync())!);
    }

    private static async Task<FilePayload> CreateFixtureAsync(IPage page, string mime, int scale = 1, int height = 400)
    {
        var base64 = await page.EvaluateAsync<string>("""
            ({ mime, scale, height }) => {
                const canvas = document.createElement('canvas'); canvas.width = 640 * scale; canvas.height = height * scale;
                const context = canvas.getContext('2d');
                context.scale(scale, scale);
                for (const [x, y, color] of [[0, 0, 'rgb(220,35,45)'], [320, 0, 'rgb(25,90,210)'], [0, 200, 'rgb(20,160,80)'], [320, 200, 'rgb(235,185,30)']]) {
                    context.fillStyle = color; context.fillRect(x, y, 320, 200);
                }
                return canvas.toDataURL(mime, 0.95).split(',')[1];
            }
            """, new { mime, scale, height });
        return new FilePayload
        {
            Name = $"workspace-fixture.{(mime == "image/png" ? "png" : "jpg")}", MimeType = mime, Buffer = Convert.FromBase64String(base64),
        };
    }

    private static Task<int[]> CornerAsync(ILocator image) => image.EvaluateAsync<int[]>("""
        image => {
            const canvas = document.createElement('canvas');
            canvas.width = image.naturalWidth; canvas.height = image.naturalHeight;
            const context = canvas.getContext('2d'); context.drawImage(image, 0, 0);
            return Array.from(context.getImageData(20, 20, 1, 1).data);
        }
        """);

    private static Task<int[]> PixelAsync(IPage page, string selector, int x, int y) => page.EvaluateAsync<int[]>(
        "([selector, x, y]) => Array.from(document.querySelector(selector).getContext('2d').getImageData(x, y, 1, 1).data)", new object[] { selector, x, y });

    private static async Task DragAsync(IPage page, ILocator handle, int dx, int dy)
    {
        var box = await handle.BoundingBoxAsync();
        var x = box!.X + box.Width / 2;
        var y = box.Y + box.Height / 2;
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        for (var i = 1; i <= 5; i++)
        {
            await page.Mouse.MoveAsync(x + dx * i / 5f, y + dy * i / 5f);
            await page.WaitForTimeoutAsync(40);
        }

        await page.Mouse.UpAsync();
    }

    private static async Task CheckLayoutAsync(IPage page)
    {
        var issues = await page.EvaluateAsync<string[]>("""
            () => {
                const issues = [], root = document.getElementById('demo-image-editor');
                if (root.scrollWidth > root.clientWidth + 1) issues.push('Showcase horizontal overflow');
                for (const id of ['image-editor-upload-card', 'image-editor-result-card', 'image-editor-tools-card']) {
                    const card = document.getElementById(id), rect = card.getBoundingClientRect();
                    if (rect.left < -1 || rect.right > innerWidth + 1 || card.scrollWidth > card.clientWidth + 1) issues.push(`${id} overflows`);
                }
                const editor = document.querySelector('.dnet-image-editor');
                if (editor) {
                    const rect = editor.getBoundingClientRect();
                    if (rect.left < -1 || rect.right > innerWidth + 1 || editor.scrollWidth > editor.clientWidth + 1) issues.push('Editor horizontal overflow');
                }
                return issues;
            }
            """);
        Assert.True(issues.Length == 0, string.Join(Environment.NewLine, issues));
    }
}
