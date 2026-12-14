using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.ImageEditor;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Constants;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Enums;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Models;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// /ImageEditor — port of samples/Dnet.Shared/Pages/ImageEditor.razor: choose a PNG or JPEG (or the sample's logo), edit it in
/// the image editor dialog and keep, download, edit again or remove the last confirmed result.
/// </summary>
public sealed partial class ImageEditorPage : Component
{
    private const long MaxFileSize = DnetImageEditor.DefaultMaxFileSize;
    private const string FileInputId = "image-editor-file";
    private static readonly List<string> AllowedFormats = new() { ImageFormat.JPEG, ImageFormat.PNG };
    private static readonly List<ImageEditorControlType> EditingControls = new()
    {
        ImageEditorControlType.Crop, ImageEditorControlType.RotateCounterClockWise,
        ImageEditorControlType.RotateClockWise, ImageEditorControlType.FlipHorizontal, ImageEditorControlType.FlipVertical,
    };

    [JSImport("selectedFile", "showcase.browser")]
    private static partial object[]? SelectedFile(string id);

    [JSImport("readSelectedFile", "showcase.browser")]
    private static partial Task<byte[]> ReadSelectedFile(string id);

    [JSImport("fetchBytes", "showcase.browser")]
    private static partial Task<byte[]> FetchBytes(string url);

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var isLoading = new Signal<bool>(false);
        var status = new Signal<string>("Todo listo para elegir una imagen.");
        var error = new Signal<string>(string.Empty);
        var imageUrl = new Signal<string>(string.Empty);
        var resultName = new Signal<string>(string.Empty);
        var resultMime = new Signal<string>(string.Empty);
        var resultBytes = new Signal<byte[]>(Array.Empty<byte>());
        MemoryStream? pendingStream = null;
        var editingName = string.Empty;
        var disposed = false;

        void ShowError(string message)
        {
            if (disposed) return;
            Scheduler.Batch(() =>
            {
                error.Value = message;
                status.Value = "Elige otra imagen para continuar.";
            });
        }

        void DisposePendingStream()
        {
            pendingStream?.Dispose();
            pendingStream = null;
        }

        void OnImageSelected(MemoryStream image)
        {
            try
            {
                if (disposed) return;
                var bytes = image.ToArray();
                var mime = GetMimeType(bytes);
                if (mime is null)
                {
                    ShowError("No se ha podido preparar el resultado. Prueba de nuevo con tu imagen.");
                    return;
                }

                var stem = Path.GetFileNameWithoutExtension(editingName);
                if (!stem.EndsWith("-editada", StringComparison.OrdinalIgnoreCase)) stem += "-editada";
                Scheduler.Batch(() =>
                {
                    resultBytes.Value = bytes;
                    resultMime.Value = mime;
                    resultName.Value = $"{stem}.{(mime == ImageFormat.PNG ? "png" : "jpg")}";
                    imageUrl.Value = $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
                    error.Value = string.Empty;
                    status.Value = "Imagen lista. Puedes descargarla o seguir editando.";
                });
            }
            finally
            {
                if (ReferenceEquals(image, pendingStream)) pendingStream = null;
                image.Dispose();
                DisposePendingStream();
            }
        }

        void OnCancel()
        {
            DisposePendingStream();
            if (disposed) return;
            status.Value = resultBytes.Peek().Length > 0
                ? "Edición cancelada. Tu último resultado sigue disponible."
                : "Edición cancelada. Puedes elegir otra imagen cuando quieras.";
        }

        var photoPresets = new List<ImageEditorPreset>
        {
            new() { Label = s.Culture.Language == "en" ? "Warm" : "Cálido", PreferWebGpu = BrowserPreferences.ImageGpu(), Exposure = 0.25, Temperature = 18, Black = 3, White = 249, Gamma = 1.08 },
            new() { Label = s.Culture.Language == "en" ? "Blur" : "Desenfoque", PreferWebGpu = BrowserPreferences.ImageGpu(), BlurRadius = 4 },
            new() { Label = s.Culture.Language == "en" ? "Edges" : "Bordes", PreferWebGpu = BrowserPreferences.ImageGpu(), Sobel = true },
        };

        bool english = s.Culture.Language == "en";
        var layers = new ImageEditorLayerTools(english ? "Layers" : "Capas", english ? "Text" : "Texto",
            english ? "Add text" : "Añadir texto", english ? "Hide" : "Ocultar", english ? "Show" : "Mostrar",
            english ? "Raise" : "Subir", english ? "Lower" : "Bajar", english ? "Delete" : "Eliminar",
            english ? "Undo" : "Deshacer", english ? "Redo" : "Rehacer",
            english ? "Cropping, rotating and flipping merge visible layers into the photo."
                    : "Recortar, girar y voltear fusiona las capas visibles con la foto.")
        {
            Project = english
                ? new("Opacity (%)", "Normal", "Multiply", "Screen", "Difference", "Ellipse mask", "Save project", "Open project", "Update text", "Revert photo adjustments")
                : new("Opacidad (%)", "Normal", "Multiplicar", "Trama", "Diferencia", "Máscara elíptica", "Guardar proyecto", "Abrir proyecto", "Actualizar texto", "Quitar ajustes de foto"),
            Presets =
            [
                new(english ? "Arrow" : "Flecha", """
                    <svg width="100" height="48"><path d="M0 17H60V0L100 24 60 48V31H0Z" fill="#ffb400"/></svg>
                    """),
                new(english ? "Highlight" : "Resaltar", """
                    <svg width="100" height="60"><rect width="100" height="60" fill="#fff200" fill-opacity="0.5"/></svg>
                    """)
            ]
        };

        var imageEditor = new DnetImageEditor
        {
            MaxFileSizes = MaxFileSize,
            MaxOutputDimension = BrowserPreferences.ImageMaxDimension(),
            ImageEditingControls = EditingControls,
            AllowedFormats = AllowedFormats,
            OnImageSelected = OnImageSelected,
            OnCancel = OnCancel,
        };

        async Task OpenEditor(MemoryStream memory, string name, bool sampleLogo = false)
        {
            if (disposed)
            {
                memory.Dispose();
                return;
            }

            if (GetMimeType(memory) is null)
            {
                memory.Dispose();
                ShowError("El archivo no contiene una imagen PNG o JPEG válida.");
                return;
            }

            DisposePendingStream();
            pendingStream = memory;
            // Keep the original framing demo for the built-in logo. User
            // photos and subsequent edits also offer the photo adjustments.
            imageEditor.LayerTools = new Prop<ImageEditorLayerTools?>(sampleLogo ? null : layers);
            imageEditor.Presets = sampleLogo ? new List<ImageEditorPreset>() : photoPresets;
            editingName = name;
            memory.Position = 0;
            try
            {
                await imageEditor.ShowDialog(memory);
                if (!disposed) Scheduler.Batch(() => status.Value = "Imagen abierta. Confirma con Apply para guardar el resultado.");
            }
            catch (Exception)
            {
                DisposePendingStream();
                ShowError("No se ha podido abrir el editor. Vuelve a seleccionar la imagen.");
            }
        }

        async void LoadFiles()
        {
            if (isLoading.Peek() || disposed) return;
            error.Value = string.Empty;
            if (SelectedFile(FileInputId) is not { Length: 3 } file) return;
            var name = file[0] as string ?? string.Empty;
            var contentType = file[1] as string ?? string.Empty;
            var size = file[2] is double length ? (long)length : 0;
            if (size > MaxFileSize)
            {
                ShowError("La imagen supera los 15 MB. Elige un archivo más pequeño.");
                return;
            }

            var extension = Path.GetExtension(name);
            var allowedType = contentType.Equals(ImageFormat.PNG, StringComparison.OrdinalIgnoreCase)
                || contentType.Equals(ImageFormat.JPEG, StringComparison.OrdinalIgnoreCase);
            var allowedExtension = extension.Equals(".png", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase);
            if (!allowedType && !(string.IsNullOrEmpty(contentType) && allowedExtension))
            {
                ShowError("Ese formato no está admitido. Selecciona una imagen PNG o JPEG.");
                return;
            }

            Scheduler.Batch(() =>
            {
                isLoading.Value = true;
                status.Value = "Preparando tu imagen…";
            });
            try
            {
                var bytes = await ReadSelectedFile(FileInputId);
                await OpenEditor(new MemoryStream(bytes, 0, bytes.Length, writable: true, publiclyVisible: true), name);
            }
            catch (Exception)
            {
                ShowError("No se ha podido abrir la imagen. Comprueba el archivo y vuelve a intentarlo.");
            }
            finally
            {
                if (!disposed) Scheduler.Batch(() => isLoading.Value = false);
            }
        }

        async void LoadDemoImage()
        {
            if (isLoading.Peek() || disposed) return;
            Scheduler.Batch(() =>
            {
                isLoading.Value = true;
                error.Value = string.Empty;
                status.Value = "Preparando el ejemplo…";
            });
            try
            {
                var bytes = await FetchBytes("img/blazor-logo.png");
                await OpenEditor(new MemoryStream(bytes, 0, bytes.Length, writable: true, publiclyVisible: true), "blazor-logo.png", sampleLogo: true);
            }
            catch (Exception)
            {
                ShowError("No se ha podido cargar el ejemplo. Puedes elegir una imagen de tu equipo.");
            }
            finally
            {
                if (!disposed) Scheduler.Batch(() => isLoading.Value = false);
            }
        }

        async void ReopenResult()
        {
            if (isLoading.Peek() || disposed || resultBytes.Peek().Length == 0) return;
            Scheduler.Batch(() =>
            {
                isLoading.Value = true;
                error.Value = string.Empty;
            });
            try
            {
                var current = resultBytes.Peek();
                await OpenEditor(new MemoryStream(current, 0, current.Length, writable: false, publiclyVisible: true), resultName.Peek());
            }
            catch (Exception)
            {
                ShowError("No se ha podido volver a abrir el resultado. Vuelve a intentarlo.");
            }
            finally
            {
                if (!disposed) Scheduler.Batch(() => isLoading.Value = false);
            }
        }

        void ClearResult() => Scheduler.Batch(() =>
        {
            resultBytes.Value = Array.Empty<byte>();
            imageUrl.Value = resultName.Value = resultMime.Value = error.Value = string.Empty;
            status.Value = "Resultado eliminado. Todo listo para empezar de nuevo.";
        });

        string FormatSize(long bytes) => bytes < 1024 * 1024
            ? s.Culture.FormatNumber(Math.Round(bytes / 1024d, 1, MidpointRounding.AwayFromZero)) + " KB"
            : s.Culture.FormatNumber(Math.Round(bytes / (1024d * 1024d), 1, MidpointRounding.AwayFromZero)) + " MB";

        OnCleanup(() =>
        {
            disposed = true;
            DisposePendingStream();
        });

        Content Step(string number, string title, string text) => Li(
            Span(Class("image-step-number"), Attr("aria-hidden", "true"), number),
            Div(Strong(s.T(title)), P(s.T(text))));

        Content Tool(Func<Content> icon, string title, string text) => Div(
            Span(Class("image-tool-symbol"), Attr("aria-hidden", "true"), icon()),
            Div(H3(s.T(title)), P(s.T(text))));

        return new DemoPage
        {
            Id = "demo-image-editor",
            Title = () => s["ImageEditor.ImageEditor"],
            Category = () => s["ImageEditor.ImagesAndContent"],
            Description = () => s["ImageEditor.FindTheFramingAdjustTheOrientationAndPrepare"],
            Badge = () => s["ImageEditor.Experimental"],
            ChildContent = new Slot(() => Spread(
                new DemoCard
                {
                    Id = "image-editor-upload-card", Title = () => s["ImageEditor.AGoodResultStartsWithYourImage"], Eyebrow = () => s["ImageEditor.01ChooseAndEdit"],
                    Description = () => s["ImageEditor.OpenAnImageAndPreviewYourSelectionBefore"],
                    ChildContent = new Slot(() => Div(Class("image-workspace"),
                        Div(Class("image-upload-zone"),
                            Span(Class("image-upload-symbol"), Attr("aria-hidden", "true"), UploadIcon()),
                            H3(s.T("ImageEditor.MakeRoomForANewImage")),
                            P(s.T("ImageEditor.ChooseAPhotoOrGraphicToGetStarted")),
                            Label(Class("image-file-action"), Attr("aria-disabled", () => isLoading.Value ? "true" : "false"),
                                Span(Text(() => s.Display(isLoading.Value ? "Preparando imagen…" : "Seleccionar imagen"))),
                                Input(Type("file"), Id(FileInputId), Class("image-file-input"), On("change", _ => LoadFiles()),
                                    Attr("accept", "image/png,image/jpeg,.png,.jpg,.jpeg"), Disabled(() => isLoading.Value),
                                    Attr("aria-label", () => s["ImageEditor.SelectAPNGOrJPEGImage"]), Attr("aria-describedby", "image-editor-file-help"))),
                            Span(Id("image-editor-file-help"), Class("image-upload-hint"), s.T("ImageEditor.PNGOrJPEGUpTo15MBPer")),
                            Div(Class("image-demo-action"),
                                new DnetButton
                                {
                                    Variant = DnetButtonVariant.Outlined, OnClick = LoadDemoImage,
                                    Attributes = [Id("image-editor-demo"), Disabled(() => isLoading.Value)],
                                    ChildContent = s.TS("ImageEditor.TryTheLogo"),
                                })),
                        Aside(Class("image-workflow"), Attr("aria-labelledby", "image-editor-guide-title"),
                            Span(Class("image-tag"), s.T("ImageEditor.FromStartToFinish")),
                            H3(Id("image-editor-guide-title"), s.T("ImageEditor.YourImageInThreeSteps")),
                            Ol(Class("image-steps"),
                                Step("1", "ImageEditor.ChooseTheFile", "ImageEditor.WorkWithAnImageFromYourDeviceOr"),
                                Step("2", "ImageEditor.RefineTheFraming", "ImageEditor.AdjustTheSelectionRotateOrFlipTheImage"),
                                Step("3", "ImageEditor.ApplyAndDownload", "ImageEditor.ConfirmWithApplyYourResultWillAppearHere")),
                            P(Class("image-local-note"), s.T("ImageEditor.EditingTakesPlaceInYourBrowser"))))),
                    Footer = new Slot(() => Spread(
                        P(Id("image-editor-status"), Class("demo-status"), Attr("role", "status"), Text(() => s.Display(status.Value))),
                        When(() => !string.IsNullOrEmpty(error.Value),
                            () => P(Id("image-editor-error"), Class("image-error"), Attr("role", "alert"), Text(() => s.Display(error.Value)))))),
                },
                Div(Class("demo-grid"),
                    new DemoCard
                    {
                        Id = "image-editor-result-card", Title = () => s["ImageEditor.YourImageReady"], Eyebrow = () => s["ImageEditor.02ReviewTheResult"],
                        Description = () => s["ImageEditor.YourLastConfirmedEditStaysHereWhileYou"],
                        ChildContent = new Slot(() => Div(Class("demo-stack"),
                            When(() => string.IsNullOrEmpty(imageUrl.Value), () => Div(Id("image-editor-result-empty"), Class("image-result-empty"),
                                SvgEl("svg", Attr("aria-hidden", "true"), Attr("viewBox", "0 0 32 32"), Attr("fill", "none"), Attr("stroke", "currentColor"), Attr("stroke-width", "1.5"),
                                    SvgEl("rect", Attr("x", "4"), Attr("y", "5"), Attr("width", "24"), Attr("height", "22"), Attr("rx", "4")),
                                    SvgEl("path", Attr("d", "m10 17 4 4 8-9"))),
                                Strong(s.T("ImageEditor.YourNextCropGoesHere")),
                                P(s.T("ImageEditor.ApplyChangesInTheEditorToPreviewAnd")))),
                            // Dnet.Blazor's else branch has three siblings; a When branch has one root, so each has its own.
                            When(() => !string.IsNullOrEmpty(imageUrl.Value), () => Div(Class("image-result-preview"),
                                Img(Id("image-editor-result-image"), Attr("src", () => imageUrl.Value),
                                    Attr("alt", () => s.Format("Common.EditedImageOf0", resultName.Value))))),
                            When(() => !string.IsNullOrEmpty(imageUrl.Value), () => Dl(Class("image-result-facts"),
                                Div(Dt(s.T("ImageEditor.File")), Dd(Id("image-editor-result-name"), Text(() => resultName.Value))),
                                Div(Dt(s.T("ImageEditor.Format")), Dd(Id("image-editor-result-format"), Text(() => s.Display(resultMime.Value == ImageFormat.PNG ? "PNG" : "JPEG")))),
                                Div(Dt(s.T("ImageEditor.Size")), Dd(Id("image-editor-result-size"), Text(() => FormatSize(resultBytes.Value.Length)))))),
                            When(() => !string.IsNullOrEmpty(imageUrl.Value), () => Div(Class("demo-actions"),
                                A(Id("image-editor-download"), Class("image-download"), Attr("href", () => imageUrl.Value), Attr("download", () => resultName.Value),
                                    s.T("ImageEditor.DownloadImage"), " ", Span(Attr("aria-hidden", "true"), "↓")),
                                new DnetButton
                                {
                                    Variant = DnetButtonVariant.Outlined, OnClick = ReopenResult,
                                    Attributes = [Id("image-editor-reopen"), Disabled(() => isLoading.Value)],
                                    ChildContent = s.TS("ImageEditor.EditAgain"),
                                },
                                new DnetButton
                                {
                                    Variant = DnetButtonVariant.Outlined, OnClick = ClearResult,
                                    Attributes = [Id("image-editor-clear"), Disabled(() => isLoading.Value)],
                                    ChildContent = s.TS("ImageEditor.RemoveImage"),
                                })))),
                        Footer = new Slot(() => Span(Class("demo-info"), s.T("ImageEditor.CancellingAnEditPreservesYourLastConfirmedResult"))),
                    },
                    new DemoCard
                    {
                        Id = "image-editor-tools-card", Title = () => s["ImageEditor.SmallAdjustmentsADifferentView"], Eyebrow = () => s["ImageEditor.ExploreTheTools"],
                        Description = () => s["ImageEditor.EverythingYouNeedToPrepareTheFramingIn"],
                        ChildContent = new Slot(() => Div(Class("image-tool-list"),
                            Tool(CropIcon, "ImageEditor.FindTheRightRatio", "ImageEditor.ChooseAFreeSquare43Or16"),
                            Tool(RotateIcon, "ImageEditor.ChangeOrientation", "ImageEditor.RotateLeftOrRightAndFlipHorizontallyOr"),
                            Tool(ZoomIcon, "ImageEditor.GetCloserToTheDetail", "ImageEditor.UseZoomForPreciseAdjustmentsAndCheckThe"),
                            Tool(ResetIcon, "ImageEditor.TryWithConfidence", "ImageEditor.ResetRestoresTheImageYouOpenedCancelCloses"))),
                        Footer = new Slot(() => Span(Class("demo-info"), s.T("ImageEditor.UnchangedImagesKeepTheirOriginalBytesEditedResults"))),
                    }),
                imageEditor)),
        }.Render();
    }

    private static string? GetMimeType(MemoryStream stream)
    {
        var header = new byte[8];
        stream.Position = 0;
        var length = stream.Read(header, 0, header.Length);
        stream.Position = 0;
        return GetMimeType(new ReadOnlySpan<byte>(header, 0, length));
    }

    private static string? GetMimeType(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4e && bytes[3] == 0x47
            && bytes[4] == 0x0d && bytes[5] == 0x0a && bytes[6] == 0x1a && bytes[7] == 0x0a) return ImageFormat.PNG;
        if (bytes.Length >= 3 && bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[2] == 0xff) return ImageFormat.JPEG;
        return null;
    }

    // Elements Html has no helper for.
    private static Element Aside(params Content[] content) => El("aside", content);

    private static Element Dl(params Content[] content) => El("dl", content);

    private static Element Dt(params Content[] content) => El("dt", content);

    private static Element Dd(params Content[] content) => El("dd", content);

    private static Content Icon(params Content[] shapes) =>
        SvgEl("svg", Attr("viewBox", "0 0 24 24"), Attr("fill", "none"), Attr("stroke", "currentColor"), Attr("stroke-width", "1.5"), Spread(shapes));

    private static Content UploadIcon() =>
        SvgEl("svg", Attr("viewBox", "0 0 32 32"), Attr("fill", "none"), Attr("stroke", "currentColor"), Attr("stroke-width", "1.5"),
            SvgEl("rect", Attr("x", "4"), Attr("y", "5"), Attr("width", "24"), Attr("height", "22"), Attr("rx", "4")),
            SvgEl("circle", Attr("cx", "11"), Attr("cy", "12"), Attr("r", "2.5")),
            SvgEl("path", Attr("d", "m5 23 7-7 5 5 4-4 6 6")));

    private static Content CropIcon() => Icon(SvgEl("path", Attr("d", "M7 3v14h14M3 7h14v14")));

    private static Content RotateIcon() => Icon(SvgEl("path", Attr("d", "M4 10a8 8 0 1 1 1 7M4 4v6h6")));

    private static Content ZoomIcon() => Icon(SvgEl("circle", Attr("cx", "10"), Attr("cy", "10"), Attr("r", "6")), SvgEl("path", Attr("d", "m15 15 6 6M7 10h6M10 7v6")));

    private static Content ResetIcon() => Icon(SvgEl("path", Attr("d", "M4 10a8 8 0 1 1 1 7M4 4v6h6M12 7v5l3 2")));
}
