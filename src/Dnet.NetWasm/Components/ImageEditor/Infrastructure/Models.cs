using System.Collections.Generic;
using System.IO;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Enums;
using NetWasm.UI;

namespace Dnet.NetWasm.Components.ImageEditor.Infrastructure.Constants
{
    /// <summary>The image formats the editor names. Port of Dnet.Blazor's <c>ImageFormat</c>.</summary>
    public static class ImageFormat
    {
        /// <summary>JPEG.</summary>
        public static readonly string JPEG = "image/jpeg";

        /// <summary>PNG.</summary>
        public static readonly string PNG = "image/png";
    }

    /// <summary>The eight handles of the crop box. Port of Dnet.Blazor's <c>ResizerType</c>.</summary>
    public static class ResizerType
    {
        /// <summary>Top-left corner.</summary>
        public static readonly string TopLeft = "TopLeft";

        /// <summary>Top-right corner.</summary>
        public static readonly string TopRight = "TopRight";

        /// <summary>Bottom-left corner.</summary>
        public static readonly string BottomLeft = "BottomLeft";

        /// <summary>Bottom-right corner.</summary>
        public static readonly string BottomRight = "BottomRight";

        /// <summary>Middle of the top edge.</summary>
        public static readonly string TopCenter = "TopCenter";

        /// <summary>Middle of the bottom edge.</summary>
        public static readonly string BottomCenter = "BottomCenter";

        /// <summary>Middle of the left edge.</summary>
        public static readonly string LeftCenter = "LeftCenter";

        /// <summary>Middle of the right edge.</summary>
        public static readonly string RightCenter = "RightCenter";
    }
}

namespace Dnet.NetWasm.Components.ImageEditor.Infrastructure.Enums
{
    /// <summary>The editing controls the toolbar can show. Port of Dnet.Blazor's <c>ImageEditorControlType</c>.</summary>
    public enum ImageEditorControlType
    {
        /// <summary>Crop to the selection.</summary>
        Crop = 1,

        /// <summary>Kept for compatibility: Dnet.Blazor 6.2.1 renders no control for it.</summary>
        Resize = 2,

        /// <summary>Quarter turn to the right.</summary>
        RotateClockWise = 3,

        /// <summary>Quarter turn to the left.</summary>
        RotateCounterClockWise = 4,

        /// <summary>Mirror horizontally.</summary>
        FlipHorizontal = 5,

        /// <summary>Mirror vertically.</summary>
        FlipVertical = 6,
    }
}

namespace Dnet.NetWasm.Components.ImageEditor.Infrastructure.Models
{
    /// <summary>A reusable SVG supplied by the application, with a localized button label.</summary>
    public sealed record ImageEditorLayerPreset(string Label, string Svg);

    /// <summary>Localized labels and optional SVG stamps for the layer panel.</summary>
    public sealed record ImageEditorLayerTools(string Title, string Text, string AddText, string Hide, string Show,
        string Raise, string Lower, string Delete, string Undo, string Redo, string MergeNotice)
    {
        /// <summary>Trusted static SVG artwork. No external resources are fetched.</summary>
        public List<ImageEditorLayerPreset> Presets { get; init; } = new();

        /// <summary>Optional localized labels for opacity, blend modes, masks and project files.</summary>
        public ImageEditorProjectTools? Project { get; init; }
    }

    /// <summary>Localized controls for editable image projects.</summary>
    public sealed record ImageEditorProjectTools(string Opacity, string Normal, string Multiply, string Screen,
        string Difference, string Mask, string Save, string Open, string UpdateText, string RevertPhoto);

    /// <summary>Group compositing modes for a layer.</summary>
    public enum ImageEditorBlend
    {
        /// <summary>Source over.</summary>
        Normal,
        /// <summary>Multiply channels.</summary>
        Multiply,
        /// <summary>Multiply inverted channels and invert.</summary>
        Screen,
        /// <summary>Absolute channel distance.</summary>
        Difference
    }

    /// <summary>The new view and editable overlays after opening a project.</summary>
    public sealed record ImageEditorProject(ImageEditorViewState View, ImageEditorLayer[] Layers, bool HasAdjustments);

    /// <summary>An overlay centred on X,Y in source pixels. A null SVG draws the label as plain text.</summary>
    public sealed record ImageEditorLayer(string Label, string? Svg, int X, int Y, int Width, bool Visible = true)
    {
        /// <summary>Opacity as a percentage.</summary>
        public int Opacity { get; init; } = 100;
        /// <summary>How to blend with the photo and preceding layers.</summary>
        public ImageEditorBlend Blend { get; init; }
        /// <summary>Clip the layer to an ellipse inscribed in its bounds.</summary>
        public bool EllipseMask { get; init; }
    }

    /// <summary>A named group of RGBA8 adjustments applied to the current working canvas in one action.</summary>
    public sealed class ImageEditorPreset
    {
        /// <summary>Localized text of the toolbar button.</summary>
        public string Label { get; set; } = string.Empty;

        /// <summary>Linear-light exposure correction in stops, from -16 to 16.</summary>
        public double Exposure { get; set; }

        /// <summary>Temperature correction from -100 to 100.</summary>
        public double Temperature { get; set; }

        /// <summary>Input black point, below White.</summary>
        public byte Black { get; set; }

        /// <summary>Input white point, above Black.</summary>
        public byte White { get; set; } = 255;

        /// <summary>Positive gamma for levels after exposure and temperature.</summary>
        public double Gamma { get; set; } = 1;

        /// <summary>Optional Gaussian radius in source pixels, applied after the point adjustments.</summary>
        public int BlurRadius { get; set; }

        /// <summary>Finish with the global Sobel edge detector.</summary>
        public bool Sobel { get; set; }

        /// <summary>Try the WebGPU lookup path for point adjustments. Blur and Sobel always use the managed processor.</summary>
        public bool PreferWebGpu { get; set; }
    }

    /// <summary>Carries everything the editor dialog needs to render and export an image. Port of Dnet.Blazor's <c>DialogData</c>.</summary>
    public class DialogData
    {
        /// <summary>Gets or sets the image being edited.</summary>
        public MemoryStream imageFile { get; set; } = null!;

        /// <summary>Gets or sets the name of the file being edited, shown under the dialog title.</summary>
        public string? FileName { get; set; }

        /// <summary>Gets or sets the working image stream. Points at the same image as <see cref="imageFile"/>.</summary>
        public MemoryStream? WorkingImageStream { get; set; }

        /// <summary>Gets or sets the height of the box that displays the image.</summary>
        public int ImageContainerHeight { get; set; }

        /// <summary>Gets or sets the width of the box that displays the image.</summary>
        public int ImageContainerWidth { get; set; }

        /// <summary>Gets or sets the height of the preview box.</summary>
        public int ImagePreviewHeight { get; set; }

        /// <summary>Gets or sets the width of the preview box.</summary>
        public int ImagePreviewWidth { get; set; }

        /// <summary>Gets or sets the dialog height.</summary>
        public int ModalDialogHeight { get; set; }

        /// <summary>Gets or sets the dialog width.</summary>
        public int ModalDialogWidth { get; set; }

        /// <summary>Gets or sets the largest image, in bytes, that the editor may read back from the browser.</summary>
        public long MaxFileSizes { get; set; }

        /// <summary>Gets or sets the formats that may be selected.</summary>
        public List<string>? AllowedFormats { get; set; }

        /// <summary>Gets or sets the controls the toolbar shows; empty shows all of them.</summary>
        public List<ImageEditorControlType>? ImageEditingControls { get; set; }

        /// <summary>Optional named adjustments exposed by the browser processor.</summary>
        public List<ImageEditorPreset>? Presets { get; set; }

        /// <summary>Optional localized layer controls.</summary>
        public ImageEditorLayerTools? LayerTools { get; set; }

        /// <summary>Gets or sets the longest edge allowed in the exported image. Zero keeps the native resolution of the selection.</summary>
        public int MaxOutputDimension { get; set; }

        /// <summary>Gets or sets the format the editor must export. A null or empty value keeps the format of the source image.</summary>
        public string? OutputFormat { get; set; }

        /// <summary>Gets or sets the quality used by lossy output formats, from 1 to 100.</summary>
        public int OutputQuality { get; set; } = 95;
    }

    /// <summary>A crop rectangle, in display pixels and in source pixels. Port of Dnet.Blazor's <c>DraggedData</c>.</summary>
    public class DraggedData
    {
        /// <summary>Gets or sets the top edge of the crop box, in display pixels.</summary>
        public double Top { get; set; }

        /// <summary>Gets or sets the left edge of the crop box, in display pixels.</summary>
        public double Left { get; set; }

        /// <summary>Gets or sets the height of the crop box, in display pixels.</summary>
        public double Height { get; set; }

        /// <summary>Gets or sets the width of the crop box, in display pixels.</summary>
        public double Width { get; set; }

        /// <summary>Gets or sets the left edge of the selection in source pixels.</summary>
        public double OutputLeft { get; set; }

        /// <summary>Gets or sets the top edge of the selection in source pixels.</summary>
        public double OutputTop { get; set; }

        /// <summary>Gets or sets the width of the selection in source pixels, which is the size the export will have.</summary>
        public double OutputWidth { get; set; }

        /// <summary>Gets or sets the height of the selection in source pixels, which is the size the export will have.</summary>
        public double OutputHeight { get; set; }
    }

    /// <summary>An element's bounding box. Port of Dnet.Blazor's <c>FlexibleConnectedPositionStrategyOrigin</c>.</summary>
    public class FlexibleConnectedPositionStrategyOrigin
    {
        /// <summary>The x coordinate.</summary>
        public double X { get; set; }

        /// <summary>The y coordinate.</summary>
        public double Y { get; set; }

        /// <summary>The width.</summary>
        public double Width { get; set; }

        /// <summary>The height.</summary>
        public double Height { get; set; }

        /// <summary>The top edge.</summary>
        public double Top { get; set; }

        /// <summary>The bottom edge.</summary>
        public double Bottom { get; set; }

        /// <summary>The left edge.</summary>
        public double Left { get; set; }

        /// <summary>The right edge.</summary>
        public double Right { get; set; }
    }

    /// <summary>Describes the image the browser has already encoded and kept ready for the caller.</summary>
    public class ImageEditorExportResult
    {
        /// <summary>Gets or sets the width of the encoded image, in pixels.</summary>
        public int Width { get; set; }

        /// <summary>Gets or sets the height of the encoded image, in pixels.</summary>
        public int Height { get; set; }

        /// <summary>Gets or sets the MIME type the image was encoded with.</summary>
        public string Format { get; set; } = string.Empty;

        /// <summary>Gets or sets the size of the encoded image, in bytes.</summary>
        public long Size { get; set; }
    }

    /// <summary>Options the editor sends to the browser when the image is decoded.</summary>
    public class ImageEditorOptions
    {
        /// <summary>Gets or sets the smallest width the crop box may have, in display pixels.</summary>
        public double MinCropWidth { get; set; } = 50;

        /// <summary>Gets or sets the smallest height the crop box may have, in display pixels.</summary>
        public double MinCropHeight { get; set; } = 50;

        /// <summary>Gets or sets the width of the preview box, in pixels.</summary>
        public int PreviewWidth { get; set; }

        /// <summary>Gets or sets the height of the preview box, in pixels.</summary>
        public int PreviewHeight { get; set; }

        /// <summary>Gets or sets the longest edge allowed in the exported image. Zero keeps the native resolution.</summary>
        public int MaxOutputDimension { get; set; }

        /// <summary>Gets or sets the format the export must use. A null or empty value keeps the source format.</summary>
        public string? OutputFormat { get; set; }

        /// <summary>Gets or sets the quality used by lossy output formats, from 1 to 100.</summary>
        public int OutputQuality { get; set; } = 95;
    }

    /// <summary>Source and display geometry reported by the browser once the image has been decoded.</summary>
    public class ImageEditorSourceData
    {
        /// <summary>Gets or sets the width of the image in source pixels.</summary>
        public int SourceWidth { get; set; }

        /// <summary>Gets or sets the height of the image in source pixels.</summary>
        public int SourceHeight { get; set; }

        /// <summary>Gets or sets the detected MIME type of the source image.</summary>
        public string SourceFormat { get; set; } = string.Empty;

        /// <summary>Gets or sets the width the image is displayed at.</summary>
        public int DisplayWidth { get; set; }

        /// <summary>Gets or sets the height the image is displayed at.</summary>
        public int DisplayHeight { get; set; }

        /// <summary>Gets or sets the zoom factor the picture is displayed with, where 1 shows one source pixel per CSS pixel.</summary>
        public double Zoom { get; set; } = 1;

        /// <summary>Gets or sets the initial left offset of the crop box, in display pixels.</summary>
        public double CropLeft { get; set; }

        /// <summary>Gets or sets the initial top offset of the crop box, in display pixels.</summary>
        public double CropTop { get; set; }

        /// <summary>Gets or sets the initial width of the crop box, in display pixels.</summary>
        public double CropWidth { get; set; }

        /// <summary>Gets or sets the initial height of the crop box, in display pixels.</summary>
        public double CropHeight { get; set; }
    }

    /// <summary>Source geometry, zoom and selection reported after an operation that changes the view.</summary>
    public class ImageEditorViewState
    {
        /// <summary>Gets or sets the width of the working image in source pixels.</summary>
        public int SourceWidth { get; set; }

        /// <summary>Gets or sets the height of the working image in source pixels.</summary>
        public int SourceHeight { get; set; }

        /// <summary>Gets or sets the zoom the picture is displayed with.</summary>
        public double Zoom { get; set; } = 1;

        /// <summary>Gets or sets the selection the crop box frames.</summary>
        public DraggedData Selection { get; set; } = new();
    }

    /// <summary>A handle of the crop box. Port of Dnet.Blazor's <c>ResizerData</c>.</summary>
    public class ResizerData
    {
        /// <summary>The handle, a <see cref="Constants.ResizerType"/> value.</summary>
        public string ResizerType { get; set; } = string.Empty;

        /// <summary>Kept for compatibility: the geometry lives in the stylesheet.</summary>
        public double Top { get; set; }

        /// <summary>Kept for compatibility: the geometry lives in the stylesheet.</summary>
        public double Left { get; set; }

        /// <summary>The handle height.</summary>
        public double Height { get; set; }

        /// <summary>The handle width.</summary>
        public double Width { get; set; }

        /// <summary>The cursor the handle shows.</summary>
        public string Cursor { get; set; } = string.Empty;

        /// <summary>The rendered handle (Dnet.Blazor's <c>ElementReference</c>).</summary>
        public Element? Reference { get; set; }
    }
}
