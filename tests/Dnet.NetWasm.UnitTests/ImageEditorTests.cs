using Dnet.NetWasm.Components.ImageEditor;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Constants;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Enums;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Models;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Services;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Components.Tooltip.Infrastructure.Interfaces;
using Dnet.NetWasm.Localization;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

public class ImageEditorTests
{
    // The browser module, recorded: a 186 × 186 PNG shown at 100 %, with Dnet.Blazor's centred 100 × 100 selection.
    private sealed class FakeBrowser : IImageEditorBrowser, IImageEditorProcessor, IImageEditorLayers
    {
        public readonly List<string> Calls = new();
        public Action<string, DraggedData?>? Listener;
        public bool Disposed;
        public bool SubscriptionDisposed;
        public Exception? InitializeFailure;
        public byte[] Result = [1, 2, 3];
        public byte[] ReceivedImage = [];
        public int Width = 186, Height = 186;
        public DraggedData Selection = Rect(43, 43, 100, 100);

        public static DraggedData Rect(double left, double top, double width, double height, double scale = 1) => new()
        {
            Left = left, Top = top, Width = width, Height = height,
            OutputLeft = left * scale, OutputTop = top * scale, OutputWidth = width * scale, OutputHeight = height * scale,
        };

        private ImageEditorViewState View(double zoom = 1) => new() { SourceWidth = Width, SourceHeight = Height, Zoom = zoom, Selection = Selection };

        public Task<ImageEditorSourceData> InitializeSource(string editorId, ArraySegment<byte> image, Element canvas, Element preview, Element viewport, ImageEditorOptions options)
        {
            Calls.Add($"init {image.Count} preview {options.PreviewWidth}x{options.PreviewHeight} max {options.MaxOutputDimension} format {options.OutputFormat ?? "-"} quality {options.OutputQuality}");
            ReceivedImage = image.ToArray();
            if (InitializeFailure is not null) return Task.FromException<ImageEditorSourceData>(InitializeFailure);
            return Task.FromResult(new ImageEditorSourceData
            {
                SourceWidth = Width, SourceHeight = Height, SourceFormat = "image/png", DisplayWidth = Width, DisplayHeight = Height, Zoom = 1,
                CropLeft = 43, CropTop = 43, CropWidth = 100, CropHeight = 100,
            });
        }

        public IDisposable Subscribe(string editorId, Action<string, DraggedData?> notification)
        {
            Calls.Add("subscribe");
            Listener = notification;
            return new Disposer(() => SubscriptionDisposed = true);
        }

        public DraggedData AttachCrop(string editorId, Element board, Element cropContainer, Element cropBox, Element selectionBadge)
        {
            Calls.Add("attach");
            return Selection;
        }

        public ImageEditorViewState SetZoom(string editorId, double factor) { Calls.Add(FormattableString.Invariant($"zoom {factor}")); return View(factor); }

        public DraggedData SetAspectRatio(string editorId, double ratio) { Calls.Add(FormattableString.Invariant($"ratio {ratio:0.###}")); return Selection; }

        public DraggedData SetCropInSource(string editorId, double left, double top, double width, double height)
        {
            Calls.Add(FormattableString.Invariant($"crop-in-source {left},{top},{width},{height}"));
            Selection = Rect(left, top, width, height);
            return Selection;
        }

        public ImageEditorViewState Rotate(string editorId, bool clockwise)
        {
            Calls.Add(clockwise ? "rotate right" : "rotate left");
            (Width, Height) = (Height, Width);
            return View();
        }

        public ImageEditorViewState CropToSelection(string editorId)
        {
            Calls.Add("crop");
            Width = (int)Selection.OutputWidth;
            Height = (int)Selection.OutputHeight;
            Selection = Rect(0, 0, Width, Height);
            return View();
        }

        public Task<ImageEditorViewState> Reset(string editorId)
        {
            Calls.Add("reset");
            (Width, Height) = (186, 186);
            Selection = Rect(43, 43, 100, 100);
            return Task.FromResult(View());
        }

        public bool RejectLayerChange;
        public IReadOnlyList<ImageEditorLayer> Layers = [];
        public void SetLayerMode(string editorId, bool editing, bool crop, int selected) =>
            Calls.Add($"layers {editing} {crop} {selected}");
        public Task SetLayers(string editorId, IReadOnlyList<ImageEditorLayer> layers)
        {
            if (RejectLayerChange) return Task.FromException(new InvalidOperationException("Layer rejected."));
            Layers = layers;
            return Task.CompletedTask;
        }

        public Task ApplyPreset(string editorId, ImageEditorPreset preset)
        {
            Calls.Add("preset " + preset.Label);
            return Task.CompletedTask;
        }

        public void Flip(string editorId, bool horizontal) => Calls.Add(horizontal ? "flip h" : "flip v");

        public Task<ImageEditorExportResult> ExportImage(string editorId, bool useCrop)
        {
            Calls.Add($"export crop={useCrop}");
            var width = useCrop ? (int)Selection.OutputWidth : Width;
            var height = useCrop ? (int)Selection.OutputHeight : Height;
            return Task.FromResult(new ImageEditorExportResult { Width = width, Height = height, Format = "image/png", Size = Result.Length });
        }

        public Task<byte[]> GetResult(string editorId) { Calls.Add("result"); return Task.FromResult(Result); }

        public Task PreloadPhotonWasm() { Calls.Add("photon"); return Task.CompletedTask; }

        public void Dispose(string editorId) { Calls.Add("dispose"); Disposed = true; }

        private sealed class Disposer(Action action) : IDisposable
        {
            public void Dispose() => action();
        }
    }

    private sealed class Page : Component
    {
        public DnetImageEditor Editor = null!;
        public readonly List<MemoryStream> Selected = new();
        public readonly List<string> Events = new();
        public List<ImageEditorControlType> Controls = new();
        public List<ImageEditorPreset> Presets = new();
        public ImageEditorLayerTools? LayerTools;
        public List<string> Formats = new();
        public ImageEditorFile? File;
        public long MaxFileSize;

        protected override Node Build()
        {
            Editor = new DnetImageEditor
            {
                ImageEditingControls = Controls,
                AllowedFormats = Formats,
                Presets = Presets,
                LayerTools = LayerTools,
                ImageFile = new Prop<ImageEditorFile?>(() => File),
                MaxFileSizes = new Prop<long>(() => MaxFileSize),
                MaxOutputDimension = 800,
                OutputFormat = ImageFormat.JPEG,
                OutputQuality = 80,
                OnImageSelected = s => { Events.Add("selected"); Selected.Add(s); },
                OnCancel = () => Events.Add("cancel"),
                OnStarLoadingImage = () => Events.Add("start"),
                OnEndLoadingImage = () => Events.Add("end"),
            };
            return Div(Editor, new DnetOverlay { BaseZindex = 1000 });
        }
    }

    private sealed class Session : IDisposable
    {
        public TestRenderer R = null!;
        public Page Page = null!;
        public FakeBrowser Browser = null!;
        public DnetLocalizer Localizer = null!;
        public MemoryStream Image = null!;

        public TestElement Button(string text) => R.FindAll(".dnet-image-editor button").Single(b => b.Text.Trim() == text);

        public TestElement Labelled(string label) => R.FindAll(".dnet-image-editor button").Single(b => b.GetAttribute("aria-label") == label);

        public string[] Fields() => R.FindAll(".dnet-image-editor-fields input").Select(i => i.Value ?? "").ToArray();

        public string[] Chips() => R.FindAll(".dnet-image-editor-ratios .dnet-chip").Select(c => c.Text.Trim() + "=" + c.GetAttribute("aria-pressed")).ToArray();

        public void Dispose() => R.Dispose();
    }

    private static readonly ImageEditorLayerTools Tools = new("Layers", "Text", "Add text", "Hide", "Show",
        "Raise", "Lower", "Delete", "Undo", "Redo", "Pixel edits merge visible layers.")
    {
        Presets = [new("Marker", "<svg width='10' height='10'><circle cx='5' cy='5' r='5'/></svg>")]
    };

    [Fact]
    public void Layers_are_optional_and_undoing_the_last_add_preserves_the_original()
    {
        using var s = Open(p => p.LayerTools = Tools);
        s.R.Click(s.Button("Layers"));
        s.R.Click(s.Button("Marker"));
        Assert.Equal(93, Assert.Single(s.Browser.Layers).X);
        s.R.Click(s.Button("Hide"));
        Assert.False(s.Browser.Layers[0].Visible);
        s.R.Click(s.Button("Undo"));
        Assert.True(s.Browser.Layers[0].Visible);
        s.R.Click(s.Button("Redo"));
        Assert.False(s.Browser.Layers[0].Visible);
        s.R.Click(s.Button("Delete"));
        Assert.Empty(s.Browser.Layers);
        s.R.Click(s.R.Find(".dnet-image-editor-primary"));
        Assert.DoesNotContain("export crop=False", s.Browser.Calls);
        Assert.Same(s.Image, Assert.Single(s.Page.Selected));
    }

    [Fact]
    public void Layer_drag_and_order_changes_invalidate_the_export_but_do_not_select_a_crop()
    {
        using var s = Open(p => p.LayerTools = Tools);
        s.R.Click(s.Button("Layers"));
        s.R.Click(s.Button("Marker"));
        s.Browser.Listener!("OnLayerMove", FakeBrowser.Rect(12, 14, 0, 0));
        s.R.Click(s.Button("Marker"));
        s.R.Click(s.Button("Lower"));
        Assert.Equal(12, s.Browser.Layers[1].X);
        Assert.Equal(14, s.Browser.Layers[1].Y);
        s.R.Click(s.R.Find(".dnet-image-editor-primary"));
        Assert.Contains("export crop=False", s.Browser.Calls);
        Assert.Equal(s.Browser.Result, Assert.Single(s.Page.Selected).ToArray());
    }

    [Fact]
    public void Rejected_layer_changes_leave_the_composite_and_undo_state_intact()
    {
        using var s = Open(p => p.LayerTools = Tools);
        s.R.Click(s.Button("Layers"));
        s.R.Click(s.Button("Marker"));
        s.Browser.RejectLayerChange = true;
        s.R.Click(s.Button("Hide"));
        Assert.True(Assert.Single(s.Browser.Layers).Visible);
        Assert.Equal("alert", s.R.Find(".dnet-image-editor-error").GetAttribute("role"));
        s.Browser.RejectLayerChange = false;
        s.R.Click(s.Button("Undo"));
        Assert.Empty(s.Browser.Layers);
        Assert.Empty(s.R.FindAll(".dnet-image-editor-error"));
        s.R.Click(s.Button("Redo"));
        Assert.True(Assert.Single(s.Browser.Layers).Visible);
    }

    [Fact]
    public void Large_sources_enable_layers_only_after_a_crop_fits_the_overlay_budget()
    {
        using var s = Open(p => p.LayerTools = Tools, browser: b => (b.Width, b.Height) = (4097, 4096));
        Assert.DoesNotContain(s.R.FindAll(".dnet-image-editor button"), b => b.Text.Trim() == "Layers");
        s.R.Click(s.Button("Recortar"));
        s.R.Click(s.Button("Layers"));
        s.R.Click(s.Button("Marker"));
        Assert.Equal(50, Assert.Single(s.Browser.Layers).X);
        s.R.Click(s.Button("Delete"));
        s.R.Click(s.R.Find(".dnet-image-editor-primary"));
        Assert.Equal(s.Browser.Result, Assert.Single(s.Page.Selected).ToArray());
    }

    [Fact]
    public void Layer_history_is_bounded_and_new_edits_discard_redo()
    {
        using var s = Open(p => p.LayerTools = Tools);
        s.R.Click(s.Button("Layers"));
        s.R.Click(s.Button("Marker"));
        for (int i = 1; i <= 51; i++)
            s.Browser.Listener!("OnLayerMove", FakeBrowser.Rect(i, 10, 0, 0));
        for (int i = 0; i < 50; i++) s.R.Click(s.Button("Undo"));
        Assert.Equal(1, Assert.Single(s.Browser.Layers).X);
        Assert.True(s.Button("Undo").HasAttribute("disabled"));
        Assert.False(s.Button("Redo").HasAttribute("disabled"));
        s.R.Click(s.Button("Hide"));
        Assert.True(s.Button("Redo").HasAttribute("disabled"));
    }

    private static readonly byte[] Png = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 0, 0, 0, 13];

    private static Session Open(Action<Page>? configure = null, bool withBrowser = true, string culture = "es-ES", Action<FakeBrowser>? browser = null)
    {
        var page = new Page();
        configure?.Invoke(page);
        var fake = new FakeBrowser();
        browser?.Invoke(fake);
        var localizer = new DnetLocalizer(culture);
        var services = new Services().AddDnet().Add(localizer);
        if (withBrowser) services.Add<IImageEditorBrowser>(fake);
        var r = TestRenderer.Render(page, services);
        r.Viewport = new Rect(0, 0, 1440, 1000);
        r.DispatchWindow(new DomEvent("resize"));
        var image = new MemoryStream();
        image.Write(Png, 0, Png.Length);
        var task = page.Editor.ShowDialog(image);
        Assert.True(task.IsCompletedSuccessfully);
        Scheduler.Flush();
        return new Session { R = r, Page = page, Browser = fake, Localizer = localizer, Image = image };
    }

    [Fact]
    public void The_editor_renders_nothing_until_ShowDialog_opens_the_dialog_with_Dnet_Blazors_markup()
    {
        using (var r = TestRenderer.Render(new Page(), new Services().AddDnet().Add<IImageEditorBrowser>(new FakeBrowser())))
        {
            Assert.Empty(r.FindAll(".dnet-image-editor"));
            Assert.Empty(r.FindAll(".cdk-overlay-pane"));
        }

        using var s = Open();
        Assert.Equal(["start", "end"], s.Page.Events);
        Assert.Equal("Editor de imágenes", s.R.Find(".dnet-dialog-title").Text);
        var pane = s.R.Find(".cdk-overlay-pane");
        Assert.Contains("width:1024px;height:780px;", pane.GetAttribute("style"));
        Assert.Single(s.R.FindAll(".cdk-overlay-backdrop.cdk-overlay-dark-backdrop"));

        // Every control by default, in Dnet.Blazor's order, with its classes, styles and accessible names.
        var toolbar = s.R.FindAll(".dnet-image-editor-toolbar button");
        Assert.Equal(6, toolbar.Count);
        Assert.Equal("dnet-button dnet-button-size-medium dnet-button-variant-outlined dnet-image-editor-tool", toolbar[0].GetAttribute("class"));
        Assert.Equal("--dnet-btn-padding: 0 var(--dnet-sys-space-3); --dnet-btn-min-width: 0;", toolbar[0].GetAttribute("style"));
        Assert.Equal("Recortar", toolbar[0].Text.Trim());
        Assert.Equal(new string?[] { "Girar a la izquierda", "Girar a la derecha", "Voltear horizontalmente", "Voltear verticalmente" },
            toolbar.Skip(1).Take(4).Select(b => b.GetAttribute("aria-label")).ToArray());
        Assert.Equal("--dnet-btn-padding: 0; --dnet-btn-min-width: 0;", toolbar[1].GetAttribute("style"));
        Assert.Contains("dnet-icon-button dnet-image-editor-icon-button", toolbar[1].GetAttribute("class"));
        Assert.Equal("Restablecer", s.R.Find(".dnet-image-editor-toolbar-end button").Text.Trim());

        Assert.Equal("--_editor-stage-width:640px;--_editor-stage-height:480px;", s.R.Find(".dnet-image-editor-stage").GetAttribute("style"));
        Assert.Equal("--_preview-max-width:170px;--_preview-max-height:170px;", s.R.Find(".dnet-image-preview-canvas").GetAttribute("style"));
        Assert.Equal("1", s.R.Find(".dnet-editing-image-canvas").GetAttribute("width"));
        Assert.Equal(["Vista previa", "Proporción", "Selección"], s.R.FindAll(".dnet-image-editor-section-title").Select(t => t.Text).ToArray());
        Assert.Equal(["X", "Y", "An", "Al"], s.R.FindAll(".dnet-image-editor-field-label").Select(t => t.Text).ToArray());
        var apply = s.R.Find(".dnet-image-editor-primary");
        Assert.Equal("dnet-button dnet-button-size-medium dnet-button-variant-filled dnet-button-initial-focus dnet-image-editor-primary", apply.GetAttribute("class"));
        Assert.Equal("--dnet-btn-padding: 0 var(--dnet-sys-space-4);", apply.GetAttribute("style"));
        Assert.Equal("Cancelar", s.R.Find(".dnet-image-editor-secondary").Text.Trim());
    }

    [Fact]
    public void Once_decoded_the_editor_shows_the_picture_the_crop_chrome_and_the_selection()
    {
        using var s = Open();
        Assert.Equal(["subscribe", "init 12 preview 170x170 max 800 format image/jpeg quality 80", "attach", "photon"], s.Browser.Calls);
        Assert.Equal(Png.Concat(new byte[] { 0, 0, 0, 13 }).Take(12), s.Browser.ReceivedImage);
        Assert.Equal("186 × 186 px", s.R.Find(".dnet-image-editor-subtitle").Text);
        Assert.Equal("100%", s.R.Find(".dnet-image-editor-zoom-value").Text);
        Assert.Equal("--_crop-left:43px;--_crop-top:43px;--_crop-width:100px;--_crop-height:100px;", s.R.Find(".dnet-crop-container").GetAttribute("style"));
        Assert.Equal("100 × 100 px", s.R.Find(".dnet-crop-box-size").Text);
        Assert.Equal("100 × 100 px", s.R.Find(".dnet-image-editor-caption").Text);
        Assert.Equal(["43", "43", "100", "100"], s.Fields());
        Assert.Equal(["Libre=true", "1:1=false", "4:3=false", "16:9=false"], s.Chips());
        Assert.Equal(
            ["top-center", "bottom-center", "left-center", "right-center", "top-left", "top-right", "bottom-left", "bottom-right"],
            s.R.FindAll(".dnet-crop-box-resizer").Select(e => e.GetAttribute("class")!.Replace("dnet-crop-box-resizer dnet-crop-box-resizer-", "")).ToArray());
        Assert.False(s.R.Find(".dnet-image-editor-primary").HasAttribute("disabled"));
        Assert.All(s.R.FindAll(".dnet-image-editor-toolbar button"), b => Assert.False(b.HasAttribute("disabled")));
    }

    [Fact]
    public void A_picture_that_cannot_be_decoded_shows_the_error_and_leaves_only_cancel()
    {
        using var s = Open(browser: b => b.InitializeFailure = new InvalidOperationException("decode"));
        Assert.Equal("role=alert", "role=" + s.R.Find(".dnet-image-editor-error").GetAttribute("role"));
        Assert.Equal("No se pudo abrir la imagen. Cancela y selecciona otra imagen.", s.R.Find(".dnet-image-editor-error").Text);
        Assert.Empty(s.R.FindAll(".dnet-image-editor-subtitle"));
        Assert.Empty(s.R.FindAll(".dnet-crop-container"));
        Assert.True(s.R.Find(".dnet-image-editor-primary").HasAttribute("disabled"));
        Assert.All(s.R.FindAll(".dnet-image-editor-toolbar button"), b => Assert.True(b.HasAttribute("disabled")));

        s.R.Click(s.R.Find(".dnet-image-editor-primary"));
        Assert.Single(s.R.FindAll(".dnet-image-editor"));
        s.R.Click(s.R.Find(".dnet-image-editor-secondary"));
        Assert.Empty(s.R.FindAll(".dnet-image-editor"));
        Assert.Equal(["start", "end", "cancel"], s.Page.Events);
        Assert.True(s.Browser.Disposed);
    }

    [Fact]
    public void Without_the_browser_package_the_editor_reports_the_initialization_error()
    {
        using var s = Open(withBrowser: false);
        Assert.Single(s.R.FindAll(".dnet-image-editor-error[role=alert]"));
        Assert.True(s.R.Find(".dnet-image-editor-primary").HasAttribute("disabled"));
    }

    [Fact]
    public void ShowDialog_refuses_large_images_and_formats_outside_AllowedFormats_through_its_task()
    {
        var page = new Page { MaxFileSize = 4 };
        using var r = TestRenderer.Render(page, new Services().AddDnet());
        var tooLarge = page.Editor.ShowDialog(new MemoryStream(Png));
        Assert.True(tooLarge.IsFaulted);
        Assert.Equal("The image exceeds the configured maximum size of 4 bytes.", tooLarge.Exception!.InnerException!.Message);

        page.MaxFileSize = 0;
        page.Formats.AddRange([ImageFormat.PNG, ".jpg"]);
        page.File = new ImageEditorFile { Name = "photo.gif", ContentType = "image/gif" };
        var wrongFormat = page.Editor.ShowDialog(new MemoryStream(Png));
        Assert.True(wrongFormat.IsFaulted);
        Assert.Equal("The image format 'image/gif' is not allowed.", wrongFormat.Exception!.InnerException!.Message);
        Assert.True(page.Editor.ShowDialog(null!).IsFaulted);
        Assert.Empty(page.Events);

        // A format matches the content type, or the file extension.
        page.File = new ImageEditorFile { Name = "photo.JPG", ContentType = "" };
        Assert.True(page.Editor.ShowDialog(new MemoryStream(Png)).IsCompletedSuccessfully);
        Assert.Equal(["start", "end"], page.Events);
    }

    [Fact]
    public void The_file_name_titles_the_picture_and_the_toolbar_shows_only_the_chosen_controls()
    {
        using var s = Open(p =>
        {
            p.File = new ImageEditorFile { Name = "logo.png", ContentType = "image/png" };
            p.Controls.AddRange([ImageEditorControlType.RotateClockWise, ImageEditorControlType.FlipVertical]);
        });
        Assert.Equal("logo.png · 186 × 186 px", s.R.Find(".dnet-image-editor-subtitle").Text);
        Assert.Equal(new string?[] { "Girar a la derecha", "Voltear verticalmente", null },
            s.R.FindAll(".dnet-image-editor-toolbar button").Select(b => b.GetAttribute("aria-label")).ToArray());
    }

    [Fact]
    public void Rotate_flip_and_zoom_go_to_the_browser_and_the_view_follows()
    {
        using var s = Open();
        s.Browser.Calls.Clear();
        s.R.Click(s.Labelled("Girar a la derecha"));
        s.Browser.Width = 120;
        s.R.Click(s.Labelled("Girar a la izquierda"));
        Assert.Equal("186 × 120 px", s.R.Find(".dnet-image-editor-subtitle").Text);
        s.R.Click(s.Labelled("Voltear horizontalmente"));
        s.R.Click(s.Labelled("Voltear verticalmente"));

        // From 100 %, the zoom steps through 0.25 … 4 and stops at both ends.
        s.R.Click(s.Labelled("Acercar"));
        Assert.Equal("150%", s.R.Find(".dnet-image-editor-zoom-value").Text);
        foreach (var _ in Enumerable.Range(0, 4)) s.R.Click(s.Labelled("Acercar"));
        Assert.Equal("400%", s.R.Find(".dnet-image-editor-zoom-value").Text);
        foreach (var _ in Enumerable.Range(0, 8)) s.R.Click(s.Labelled("Alejar"));
        Assert.Equal("25%", s.R.Find(".dnet-image-editor-zoom-value").Text);
        Assert.Equal(["rotate right", "rotate left", "flip h", "flip v", "zoom 1.5", "zoom 2", "zoom 4", "zoom 4", "zoom 4",
            "zoom 2", "zoom 1.5", "zoom 1", "zoom 0.75", "zoom 0.5", "zoom 0.25", "zoom 0.25", "zoom 0.25"], s.Browser.Calls);
    }

    [Fact]
    public void Ratio_chips_lock_the_selection_and_always_show_the_ratio_in_use()
    {
        using var s = Open();
        s.Browser.Calls.Clear();
        var chips = s.R.FindAll(".dnet-image-editor-ratios .dnet-chip");
        s.R.Click(chips[1]);
        Assert.Equal(["Libre=false", "1:1=true", "4:3=false", "16:9=false"], s.Chips());
        s.R.Click(chips[3]);
        Assert.Equal(["Libre=false", "1:1=false", "4:3=false", "16:9=true"], s.Chips());
        s.R.Click(chips[3]);   // deselecting releases the ratio, which is Free
        Assert.Equal(["Libre=true", "1:1=false", "4:3=false", "16:9=false"], s.Chips());
        s.R.Click(chips[0]);   // as in Dnet.Blazor, the Free chip stays selected
        Assert.Equal(["Libre=true", "1:1=false", "4:3=false", "16:9=false"], s.Chips());
        Assert.Equal(["ratio 1", "ratio 1.778", "ratio 0", "ratio 0"], s.Browser.Calls);
    }

    [Fact]
    public void The_fields_move_the_selection_in_source_pixels_and_programmatic_updates_do_not_echo()
    {
        using var s = Open();
        s.Browser.Calls.Clear();
        var inputs = s.R.FindAll(".dnet-image-editor-fields input");
        s.R.Change(inputs[0], "10");
        Assert.Equal(["crop-in-source 10,43,100,100"], s.Browser.Calls);
        Assert.Equal("--_crop-left:10px;--_crop-top:43px;--_crop-width:100px;--_crop-height:100px;", s.R.Find(".dnet-crop-container").GetAttribute("style"));

        s.R.Change(inputs[2], "60");
        Assert.Equal("crop-in-source 10,43,60,100", s.Browser.Calls[^1]);
        Assert.Equal(["10", "43", "60", "100"], s.Fields());
        Assert.Equal("60 × 100 px", s.R.Find(".dnet-crop-box-size").Text);
        Assert.Equal(2, s.Browser.Calls.Count);
    }

    [Fact]
    public void Gestures_update_the_fields_while_moving_and_commit_the_geometry_when_they_end() => SingleThread.Run(async () =>
    {
        using var s = Open();
        s.Browser.Listener!("OnDragStart", null);
        s.Browser.Listener("OnDrag", FakeBrowser.Rect(50, 60, 100, 100, 2));
        Assert.Equal(["100", "120", "200", "200"], s.Fields());
        Assert.Equal("--_crop-left:43px;--_crop-top:43px;--_crop-width:100px;--_crop-height:100px;", s.R.Find(".dnet-crop-container").GetAttribute("style"));
        s.Browser.Listener("OnDragEnd", FakeBrowser.Rect(55, 65, 100, 100, 2));
        Assert.Equal("--_crop-left:55px;--_crop-top:65px;--_crop-width:100px;--_crop-height:100px;", s.R.Find(".dnet-crop-container").GetAttribute("style"));
        s.Browser.Listener("OnResizeStart", null);
        s.Browser.Listener("OnResize", FakeBrowser.Rect(55, 65, 80, 90));
        s.Browser.Listener("OnResizeEnd", FakeBrowser.Rect(55, 65, 80, 90));
        Assert.Equal(["55", "65", "80", "90"], s.Fields());
        Assert.Equal("80 × 90 px", s.R.Find(".dnet-crop-box-size").Text);

        // A moved selection is exported with the crop on Apply.
        s.Browser.Calls.Clear();
        s.Browser.Selection = FakeBrowser.Rect(55, 65, 80, 90);
        s.R.Click(s.R.Find(".dnet-image-editor-primary"));
        await Task.Yield();
        Assert.Equal(["export crop=True", "result", "dispose"], s.Browser.Calls);
        Assert.Equal([1, 2, 3], s.Page.Selected.Single().ToArray());
    });

    [Fact]
    public void Apply_without_changes_hands_back_the_callers_own_stream()
    {
        using var s = Open();
        s.Browser.Calls.Clear();
        s.R.Click(s.R.Find(".dnet-image-editor-primary"));
        Assert.DoesNotContain(s.Browser.Calls, c => c.StartsWith("export"));
        Assert.Same(s.Image, s.Page.Selected.Single());
        Assert.Equal(0, s.Image.Position);
        Assert.Empty(s.R.FindAll(".dnet-image-editor"));
        Assert.True(s.Browser.Disposed);
        Assert.True(s.Browser.SubscriptionDisposed);
        Assert.Equal(["start", "end", "selected"], s.Page.Events);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Applying_a_preset_marks_the_pixels_dirty_until_reset(bool reset)
    {
        using var s = Open(p => p.Presets.Add(new() { Label = "Warm", Exposure = 0.25 }));
        s.Browser.Calls.Clear();
        s.R.Click(s.Button("Warm"));
        Assert.Contains("preset Warm", s.Browser.Calls);
        if (reset) s.R.Click(s.Button("Restablecer"));
        s.R.Click(s.R.Find(".dnet-image-editor-primary"));
        if (reset) Assert.Same(s.Image, s.Page.Selected.Single());
        else
        {
            Assert.Contains("export crop=False", s.Browser.Calls);
            Assert.Equal(s.Browser.Result, s.Page.Selected.Single().ToArray());
        }
    }

    [Fact]
    public void A_quarter_turn_exports_the_whole_picture()
    {
        using var s = Open();
        s.Browser.Calls.Clear();
        s.R.Click(s.Labelled("Girar a la derecha"));
        s.R.Click(s.R.Find(".dnet-image-editor-primary"));
        Assert.Equal(["rotate right", "export crop=False", "result", "dispose"], s.Browser.Calls);
        Assert.Equal([1, 2, 3], s.Page.Selected.Single().ToArray());
    }

    [Fact]
    public void Crop_applies_the_selection_and_exports_it_at_once()
    {
        using var c = Open();
        c.Browser.Calls.Clear();
        c.R.Click(c.Button("Recortar"));
        Assert.Equal(["crop", "export crop=True", "result"], c.Browser.Calls);
        Assert.Equal("100 × 100 px", c.R.Find(".dnet-image-editor-subtitle").Text);
        Assert.Equal("100 × 100 px", c.R.Find(".dnet-image-editor-caption").Text);
        Assert.Equal(["0", "0", "100", "100"], c.Fields());
        c.Browser.Calls.Clear();
        c.R.Click(c.R.Find(".dnet-image-editor-primary"));
        Assert.Equal(["dispose"], c.Browser.Calls);   // the cropped result is already at hand
        Assert.Equal([1, 2, 3], c.Page.Selected.Single().ToArray());
    }

    [Fact]
    public void Reset_returns_to_the_untouched_picture_rebuilds_the_ratios_and_hands_back_the_original()
    {
        using var s = Open();
        s.R.Click(s.R.FindAll(".dnet-image-editor-ratios .dnet-chip")[2]);
        s.R.Click(s.Labelled("Girar a la izquierda"));
        var before = s.R.Find(".dnet-image-editor-ratios .dnet-chip-list");
        s.R.Click(s.Button("Restablecer"));
        Assert.Equal(["Libre=true", "1:1=false", "4:3=false", "16:9=false"], s.Chips());
        Assert.NotSame(before, s.R.Find(".dnet-image-editor-ratios .dnet-chip-list"));
        Assert.Equal("186 × 186 px", s.R.Find(".dnet-image-editor-subtitle").Text);
        Assert.Equal(["43", "43", "100", "100"], s.Fields());

        s.Browser.Calls.Clear();
        s.R.Click(s.R.Find(".dnet-image-editor-primary"));
        Assert.DoesNotContain(s.Browser.Calls, c => c.StartsWith("export"));
        Assert.Same(s.Image, s.Page.Selected.Single());
    }

    [Fact]
    public void Cancel_raises_OnCancel_and_releases_the_browser_state()
    {
        using var s = Open();
        s.R.Click(s.R.Find(".dnet-image-editor-secondary"));
        Assert.Equal(["start", "end", "cancel"], s.Page.Events);
        Assert.True(s.Browser.Disposed);
        Assert.Empty(s.R.FindAll(".cdk-overlay-pane"));
    }

    [Fact]
    public void Escape_closes_the_editor_as_a_cancel()
    {
        using var e = Open();
        e.R.DispatchDocument(new DomEvent("keydown", key: "Escape"));
        Assert.Equal(["start", "end", "cancel"], e.Page.Events);
        Assert.True(e.Browser.Disposed);
        Assert.True(e.Browser.SubscriptionDisposed);
    }

    [Fact]
    public void The_dialog_follows_the_language()
    {
        using var s = Open();
        s.Localizer.SetCulture("en-US");
        Scheduler.Flush();
        Assert.Equal("Image Editor", s.R.Find(".dnet-dialog-title").Text);
        Assert.Equal("Crop", s.R.Find(".dnet-image-editor-tool").Text.Trim());
        Assert.Equal("Rotate left", s.R.FindAll(".dnet-image-editor-toolbar button")[1].GetAttribute("aria-label"));
        Assert.Equal(["Preview", "Ratio", "Selection"], s.R.FindAll(".dnet-image-editor-section-title").Select(t => t.Text).ToArray());
        Assert.Equal(["X", "Y", "W", "H"], s.R.FindAll(".dnet-image-editor-field-label").Select(t => t.Text).ToArray());
        Assert.Equal("Free", s.R.Find(".dnet-image-editor-ratios .dnet-chip").Text.Trim());
        Assert.Equal("Apply", s.R.Find(".dnet-image-editor-primary").Text.Trim());
    }

    [Fact]
    public void Toolbar_tooltips_show_the_localized_name_after_the_delay_and_hide_on_leave() => SingleThread.Run(async () =>
    {
        using var s = Open();
        var trigger = s.Labelled("Girar a la izquierda").Parent!;
        s.R.Dispatch(trigger, new DomEvent("mouseenter"));
        Assert.Empty(s.R.FindAll(".dnet-tooltip"));
        for (var i = 0; i < 100 && s.R.FindAll(".dnet-tooltip").Count == 0; i++)
        {
            await Task.Delay(10);
            Scheduler.Flush();
        }

        Assert.Equal("Girar a la izquierda", s.R.Find(".dnet-tooltip").Text.Trim());
        s.R.Dispatch(trigger, new DomEvent("mouseleave"));
        Scheduler.Flush();
        Assert.Empty(s.R.FindAll(".dnet-tooltip"));
        s.R.Click(s.R.Find(".dnet-image-editor-secondary"));
    });

    [Fact]
    public void Style_service_and_resizers_match_Dnet_Blazor()
    {
        var styles = new StyleService();
        Assert.Equal("--_crop-left:1.5px;--_crop-top:2px;--_crop-width:4px;--_crop-height:3px;", styles.GetStyles(1.5, 2, 3, 4));
        Assert.Equal("--_editor-stage-width:640px;--_editor-stage-height:480px;", styles.GetCropContainerStyles(480, 640));
        Assert.Equal("--_preview-max-width:170px;--_preview-max-height:120px;", styles.GetImagePreviewStyles(120, 170));
        var resizers = new ImageEditorService().InitializeResizers();
        Assert.Equal(8, resizers.Count);
        Assert.Equal("TopCenter ns-resize|BottomCenter ns-resize|LeftCenter ew-resize|RightCenter ew-resize|TopLeft nwse-resize|TopRight nesw-resize|BottomLeft nesw-resize|BottomRight nwse-resize",
            string.Join("|", resizers.Select(x => x.ResizerType + " " + x.Cursor)));
        Assert.All(resizers, x => Assert.Equal((8d, 8d), (x.Width, x.Height)));
    }

    [Fact]
    public void The_interop_forwards_gesture_notifications_to_its_owner_until_disposed()
    {
        var browser = new FakeBrowser();
        var owner = new Owner();
        var interop = new DnetImageEditorInterop(owner, browser, "a");
        var stream = new MemoryStream(Png, 0, Png.Length, writable: false, publiclyVisible: true);
        _ = interop.InitializeSource(stream, null!, null!, null!, new ImageEditorOptions());
        Assert.Equal(Png, browser.ReceivedImage);
        browser.Listener!("OnDragStart", null);
        browser.Listener("OnDrag", FakeBrowser.Rect(1, 2, 3, 4));
        browser.Listener("OnResizeEnd", FakeBrowser.Rect(5, 6, 7, 8));
        browser.Listener("Unknown", null);
        interop.Dispose();
        browser.Listener("OnDragEnd", FakeBrowser.Rect(1, 1, 1, 1));
        Assert.Equal(["drag-start", "drag 1", "resize-end 5"], owner.Calls);
        Assert.True(browser.Disposed);
        Assert.True(browser.SubscriptionDisposed);
    }

    private sealed class Owner : IDragAndDropJsCallbacks
    {
        public readonly List<string> Calls = new();
        public void OnDragEnd(DraggedData d) => Calls.Add("drag-end " + d.Left);
        public void OnDragStart() => Calls.Add("drag-start");
        public void OnDrag(DraggedData d) => Calls.Add("drag " + d.Left);
        public void OnResizeEnd(DraggedData d) => Calls.Add("resize-end " + d.Left);
        public void OnResizeStart() => Calls.Add("resize-start");
        public void OnResize(DraggedData d) => Calls.Add("resize " + d.Left);
    }
}
