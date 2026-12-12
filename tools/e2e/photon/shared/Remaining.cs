using System;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Photon;

namespace PhotonBench;

public static partial class Exports
{
    [JSExport("monochrome")]
    public static void Monochrome(int r, int g, int b) => Dnet.Photon.Monochrome.Apply(image, (uint)r, (uint)g, (uint)b);

    [JSExport("sepia")]
    public static void Sepia() => Dnet.Photon.Monochrome.Sepia(image);

    [JSExport("grayscale")]
    public static void Grayscale() => Dnet.Photon.Monochrome.Grayscale(image);

    [JSExport("grayscale_human_corrected")]
    public static void GrayscaleHumanCorrected() => Dnet.Photon.Monochrome.GrayscaleHumanCorrected(image);

    [JSExport("desaturate")]
    public static void Desaturate() => Dnet.Photon.Monochrome.Desaturate(image);

    [JSExport("decompose_min")]
    public static void DecomposeMin() => Dnet.Photon.Monochrome.DecomposeMin(image);

    [JSExport("decompose_max")]
    public static void DecomposeMax() => Dnet.Photon.Monochrome.DecomposeMax(image);

    [JSExport("grayscale_shades")]
    public static void GrayscaleShades(int shades) => Dnet.Photon.Monochrome.GrayscaleShades(image, (byte)shades);

    [JSExport("r_grayscale")]
    public static void RGrayscale() => Dnet.Photon.Monochrome.RGrayscale(image);

    [JSExport("g_grayscale")]
    public static void GGrayscale() => Dnet.Photon.Monochrome.GGrayscale(image);

    [JSExport("b_grayscale")]
    public static void BGrayscale() => Dnet.Photon.Monochrome.BGrayscale(image);

    [JSExport("single_channel_grayscale")]
    public static void SingleChannelGrayscale(int channel) => Dnet.Photon.Monochrome.SingleChannelGrayscale(image, channel);

    [JSExport("threshold")]
    public static void Threshold(int threshold) => Dnet.Photon.Monochrome.Threshold(image, (uint)threshold);

    private static PhotonImage other = new([], 0, 0);

    [JSExport("loadOther")]
    public static void LoadOther(byte[] bytes, int width, int height) => other = PhotonImage.TakeOwnership(bytes, width, height);

    [JSExport("blend")]
    public static void Blend(string mode) => Multiple.Blend(image, other, mode);

    [JSExport("watermark")]
    public static void Watermark(int x, int y) => Multiple.Watermark(image, other, x, y);

    [JSExport("create_gradient")]
    public static void CreateGradient(int width, int height) => image = Multiple.CreateGradient(width, height);

    [JSExport("apply_gradient")]
    public static void ApplyGradient() => Multiple.ApplyGradient(image);

    [JSExport("draw_text")]
    public static void DrawText(string text, int x, int y, double size) => Text.DrawText(image, text, x, y, (float)size);

    [JSExport("draw_text_with_border")]
    public static void DrawTextWithBorder(string text, int x, int y, double size) => Text.DrawTextWithBorder(image, text, x, y, (float)size);

    private static uint state;
    private static double Sample()
    {
        state = state * 1664525 + 1013904223;
        return state / 4294967296d;
    }

    [JSExport("add_noise_rand")]
    public static void AddNoiseRand(int seed)
    {
        state = (uint)seed;
        Noise.AddNoiseRand(image, seed == 0 ? null : Sample);
    }

    [JSExport("pink_noise")]
    public static void PinkNoise(int seed)
    {
        state = (uint)seed;
        Noise.PinkNoise(image, seed == 0 ? null : Sample);
    }

    [JSImport("encodeBase64Text", "canvas")]
    private static extern void EncodeBase64Text([JSMarshalAs<JSType.MemoryView>] Span<byte> destination);

    // Every standard Base64 digit is one UTF-8 byte. The host checks complete conversion.
    private static byte[] ReadBase64(int length)
    {
        var input = GC.AllocateUninitializedArray<byte>(length);
        EncodeBase64Text(input);
        return input;
    }

    [JSExport("base64_to_vec")]
    public static byte[] Base64ToVec(int length) => PhotonBase64.Base64ToVec(ReadBase64(length));

    [JSExport("base64_to_image")]
    public static void Base64ToImage(int length) => image = PhotonBase64.Base64ToImage(ReadBase64(length));

    [JSImport("append", "canvas")]
    private static extern void Append(string text);

    [JSImport("read", "canvas")]
    private static extern int ReadCanvas(int canvas);

    [JSImport("data", "canvas")]
    private static extern int MakeData([JSMarshalAs<JSType.MemoryView>] ReadOnlySpan<byte> pixels, int width, int height, int released);

    [JSImport("copy", "canvas")]
    private static extern void CopyData(int data, [JSMarshalAs<JSType.MemoryView>] Span<byte> target);

    [JSImport("width", "canvas")]
    private static extern int DataWidth(int data);

    [JSImport("height", "canvas")]
    private static extern int DataHeight(int data);

    private sealed partial class CanvasHost : IPhotonBrowser<int, int>
    {
        public void AppendParagraph(string text) => Append(text);
        public int Read(int canvas) => ReadCanvas(canvas);
        public byte[] CopyPixels(int data)
        {
            var bytes = GC.AllocateUninitializedArray<byte>(checked(Width(data) * Height(data) * 4));
            CopyData(data, bytes);
            return bytes;
        }
        public void CopyPixels(int data, Span<byte> destination) => CopyData(data, destination);
        public int Width(int data) => DataWidth(data);
        public int Height(int data) => DataHeight(data);
        public int CreateImageData(ReadOnlySpan<byte> pixels, int width, int height) => MakeData(pixels, width, height, -1);
        public int CreateImageData(ReadOnlySpan<byte> pixels, int width, int height, int released) =>
            MakeData(pixels, width, height, released);
        public int CreateImageData(byte[] pixels, int width, int height) => MakeData(pixels, width, height, -1);
    }

    private static readonly PhotonBrowser<int, int> Browser = new(new CanvasHost());

    [JSExport("run")]
    public static void Run() => Browser.Run();

    [JSExport("get_image_data")]
    public static int GetImageData(int canvas) => Browser.GetImageData(canvas);

    [JSExport("load_image_data")]
    public static void LoadImageData(int data) => image = Browser.LoadImageData(data, image);

    [JSExport("putImageData")]
    public static void PutImageData(int canvas) => Browser.PutImageData(canvas, image);

    [JSExport("open_image")]
    public static void OpenImage(int canvas) => image = Browser.OpenImage(canvas);

    [JSExport("to_image_data")]
    // Zero (also the default for an omitted JS argument) always requests a fresh snapshot.
    public static int ToImageData(int releasedSlot = 0) => releasedSlot > 0
        ? Browser.ToImageData(image, releasedSlot - 1)
        : Browser.ToImageData(image);

    [JSExport("to_raw_pixels")]
    public static byte[] ToRawPixels(int data) => Browser.ToRawPixels(data);
}
