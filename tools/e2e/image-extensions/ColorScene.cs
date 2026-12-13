using Dnet.Image;
using Dnet.Image.ColorManagement;

namespace ImageExtensions;

internal static class ColorScene
{
    internal static readonly ImageDocument Source = Create();

    private static ImageDocument Create()
    {
        const int width = 640, height = 360;
        var rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int p = (y * width + x) * 4;
            rgba[p] = (byte)(x * 255 / (width - 1));
            rgba[p + 1] = (byte)(y * 255 / (height - 1));
            rgba[p + 2] = (byte)((y / 60) * 51);
            rgba[p + 3] = y < 300 ? (byte)255 : (byte)(255 - rgba[p]);
        }
        return new ImageDocument(RgbaImage.TakeOwnership(rgba, width, height),
            new ImageMetadata(icc: IccProfile.Srgb.Bytes));
    }

    internal static byte[] Convert() => ColorExport.Convert(Source, IccProfile.DisplayP3)[0].Image.Pixels.ToArray();
}
