using System;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Photon;

namespace PhotonBench;

public static partial class Exports
{
    [JSExport("imageWidth")]
    public static int ImageWidth() => image.Width;

    [JSExport("imageHeight")]
    public static int ImageHeight() => image.Height;

    [JSExport("crop")]
    public static void Crop(int x1, int y1, int x2, int y2) => image = Transform.Crop(image, x1, y1, x2, y2);

    [JSExport("fliph")]
    public static void FlipH() => Transform.FlipH(image);

    [JSExport("flipv")]
    public static void FlipV() => Transform.FlipV(image);

    [JSExport("shearx")]
    public static void ShearX(double shear) => image = Transform.ShearX(image, (float)shear);

    [JSExport("sheary")]
    public static void ShearY(double shear) => image = Transform.ShearY(image, (float)shear);

    [JSExport("rotate")]
    public static void Rotate(double angle) => image = Transform.Rotate(image, (float)angle);

    [JSExport("resample")]
    public static void Resample(int width, int height) => image = Transform.Resample(image, width, height);

    [JSExport("seam_carve")]
    public static void SeamCarve(int width, int height) => image = Transform.SeamCarve(image, width, height);

    [JSExport("compress")]
    public static void Compress(int quality) => image = Transform.Compress(image, quality);

    [JSExport("gaussian_blur")]
    public static void GaussianBlur(int radius) => Convolution.GaussianBlur(image, radius);

    [JSExport("padding_uniform")]
    public static void PaddingUniform(int size, int r, int g, int b, int a) =>
        image = Transform.PaddingUniform(image, size, new Rgba((byte)r, (byte)g, (byte)b, (byte)a));

    [JSExport("padding_left")]
    public static void PaddingLeft(int size, int r, int g, int b, int a) =>
        image = Transform.PaddingLeft(image, size, new Rgba((byte)r, (byte)g, (byte)b, (byte)a));

    [JSExport("padding_right")]
    public static void PaddingRight(int size, int r, int g, int b, int a) =>
        image = Transform.PaddingRight(image, size, new Rgba((byte)r, (byte)g, (byte)b, (byte)a));

    [JSExport("padding_top")]
    public static void PaddingTop(int size, int r, int g, int b, int a) =>
        image = Transform.PaddingTop(image, size, new Rgba((byte)r, (byte)g, (byte)b, (byte)a));

    [JSExport("padding_bottom")]
    public static void PaddingBottom(int size, int r, int g, int b, int a) =>
        image = Transform.PaddingBottom(image, size, new Rgba((byte)r, (byte)g, (byte)b, (byte)a));

    [JSExport("noise_reduction")]
    public static void NoiseReduction() => Convolution.NoiseReduction(image);

    [JSExport("sharpen")]
    public static void Sharpen() => Convolution.Sharpen(image);

    [JSExport("edge_detection")]
    public static void EdgeDetection() => Convolution.EdgeDetection(image);

    [JSExport("identity")]
    public static void Identity() => Convolution.Identity(image);

    [JSExport("detect_horizontal_lines")]
    public static void DetectHorizontalLines() => Convolution.DetectHorizontalLines(image);

    [JSExport("detect_vertical_lines")]
    public static void DetectVerticalLines() => Convolution.DetectVerticalLines(image);

    [JSExport("detect_45_deg_lines")]
    public static void Detect45DegLines() => Convolution.Detect45DegLines(image);

    [JSExport("detect_135_deg_lines")]
    public static void Detect135DegLines() => Convolution.Detect135DegLines(image);

    [JSExport("laplace")]
    public static void Laplace() => Convolution.Laplace(image);

    [JSExport("edge_one")]
    public static void EdgeOne() => Convolution.EdgeOne(image);

    [JSExport("emboss")]
    public static void Emboss() => Convolution.Emboss(image);

    [JSExport("sobel_horizontal")]
    public static void SobelHorizontal() => Convolution.SobelHorizontal(image);

    [JSExport("prewitt_horizontal")]
    public static void PrewittHorizontal() => Convolution.PrewittHorizontal(image);

    [JSExport("sobel_vertical")]
    public static void SobelVertical() => Convolution.SobelVertical(image);

    [JSExport("sobel_global")]
    public static void SobelGlobal() => Convolution.SobelGlobal(image);

    [JSImport("create", "canvas")]
    private static extern int CreateCanvas(int width, int height);

    [JSImport("crop", "canvas")]
    private static extern int CropTarget(int source, int pixelWidth, int pixelHeight, double left, double top, double width, double height);

    [JSImport("draw", "canvas")]
    private static extern void Draw(int target, int source, double left, double top, double width, double height);

    [JSImport("put", "canvas")]
    private static extern void Put(int target, [JSMarshalAs<JSType.MemoryView>] ReadOnlySpan<byte> pixels, int width, int height);

    private sealed partial class CanvasHost : IPhotonCanvas<int>
    {
        public int Create(int width, int height) => CreateCanvas(width, height);

        public int CreateCrop(int source, int pixelWidth, int pixelHeight, double left, double top, double width, double height) =>
            CropTarget(source, pixelWidth, pixelHeight, left, top, width, height);

        public void DrawImage(int target, int source, double left, double top, double width, double height) =>
            Draw(target, source, left, top, width, height);

        public void PutImageData(int target, PhotonImage data) => Put(target, data.Pixels, data.Width, data.Height);
    }

    private static readonly CanvasHost Canvas = new();

    [JSExport("crop_img_browser")]
    public static int CropCanvas(int source, double width, double height, double left, double top) =>
        Transform.CropImageBrowser(Canvas, source, width, height, left, top);

    [JSExport("resize_img_browser")]
    public static int ResizeCanvas(int width, int height, int filter) =>
        Transform.ResizeImageBrowser(Canvas, image, width, height, (SamplingFilter)filter);
}
