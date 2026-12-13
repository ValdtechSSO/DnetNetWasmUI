// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal static class PixelFormats
{
    public static int GetBytesPerPixel(PixelFormat format) => format switch
    {
        PixelFormat.Rgba32 or PixelFormat.Bgra32 or PixelFormat.La32 or PixelFormat.Argb32 or PixelFormat.Abgr32 or PixelFormat.Rgba1010102 or PixelFormat.Cmyk32 or PixelFormat.GrayFloat or PixelFormat.LaHalf => 4,
        PixelFormat.Rgb24 => 3,
        PixelFormat.Rgba64 or PixelFormat.RgbaHalf or PixelFormat.Cmyk64 or PixelFormat.LaFloat => 8,
        PixelFormat.Gray8 or PixelFormat.A8 => 1,
        PixelFormat.Gray16 or PixelFormat.La16 or PixelFormat.Bgr565 or PixelFormat.GrayHalf => 2,
        PixelFormat.Rgb48 => 6,
        PixelFormat.RgbaFloat => 16,
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    public static int GetBitsPerComponent(PixelFormat format) => format switch
    {
        PixelFormat.Rgba32 or PixelFormat.Bgra32 or PixelFormat.Rgb24 or PixelFormat.Gray8 or PixelFormat.La16 or PixelFormat.A8 or PixelFormat.Argb32 or PixelFormat.Abgr32 or PixelFormat.Cmyk32 => 8,
        PixelFormat.Rgba64 or PixelFormat.Gray16 or PixelFormat.RgbaHalf or PixelFormat.La32 or PixelFormat.Rgb48 or PixelFormat.Cmyk64 or PixelFormat.GrayHalf or PixelFormat.LaHalf => 16,
        PixelFormat.RgbaFloat or PixelFormat.GrayFloat or PixelFormat.LaFloat => 32,
        PixelFormat.Bgr565 => 6,
        PixelFormat.Rgba1010102 => 10,
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    public static int GetComponentCount(PixelFormat format) => format switch
    {
        PixelFormat.Rgba32 or PixelFormat.Bgra32 or PixelFormat.Rgba64 or PixelFormat.RgbaFloat or PixelFormat.RgbaHalf or PixelFormat.Argb32 or PixelFormat.Abgr32 or PixelFormat.Rgba1010102 or PixelFormat.Cmyk32 or PixelFormat.Cmyk64 => 4,
        PixelFormat.Rgb24 or PixelFormat.Rgb48 or PixelFormat.Bgr565 => 3,
        PixelFormat.La16 or PixelFormat.La32 or PixelFormat.LaFloat or PixelFormat.LaHalf => 2,
        PixelFormat.Gray8 or PixelFormat.Gray16 or PixelFormat.A8 or PixelFormat.GrayFloat or PixelFormat.GrayHalf => 1,
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    public static bool HasAlpha(PixelFormat format) => format switch
    {
        PixelFormat.Rgba32 or PixelFormat.Bgra32 or PixelFormat.Rgba64 or PixelFormat.RgbaFloat or PixelFormat.RgbaHalf or PixelFormat.La16 or PixelFormat.La32 or PixelFormat.A8 or PixelFormat.Argb32 or PixelFormat.Abgr32 or PixelFormat.Rgba1010102 or PixelFormat.LaFloat or PixelFormat.LaHalf => true,
        PixelFormat.Rgb24 or PixelFormat.Gray8 or PixelFormat.Gray16 or PixelFormat.Rgb48 or PixelFormat.Bgr565 or PixelFormat.Cmyk32 or PixelFormat.Cmyk64 or PixelFormat.GrayFloat or PixelFormat.GrayHalf => false,
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    public static bool IsGrayscale(PixelFormat format) => format switch
    {
        PixelFormat.Gray8 or PixelFormat.Gray16 or PixelFormat.La16 or PixelFormat.La32 or PixelFormat.GrayFloat or PixelFormat.GrayHalf or PixelFormat.LaFloat or PixelFormat.LaHalf => true,
        PixelFormat.Rgba32 or PixelFormat.Bgra32 or PixelFormat.Rgb24 or PixelFormat.Rgba64 or PixelFormat.RgbaFloat or PixelFormat.RgbaHalf or PixelFormat.Rgb48 or PixelFormat.A8 or PixelFormat.Argb32 or PixelFormat.Abgr32 or PixelFormat.Bgr565 or PixelFormat.Rgba1010102 or PixelFormat.Cmyk32 or PixelFormat.Cmyk64 => false,
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    public static bool IsFloatingPoint(PixelFormat format) => format switch
    {
        PixelFormat.RgbaFloat or PixelFormat.RgbaHalf or PixelFormat.GrayFloat or PixelFormat.GrayHalf or PixelFormat.LaFloat or PixelFormat.LaHalf => true,
        PixelFormat.Rgba32 or PixelFormat.Bgra32 or PixelFormat.Rgb24 or PixelFormat.Rgba64 or PixelFormat.Gray8 or PixelFormat.Gray16 or PixelFormat.La16 or PixelFormat.La32 or PixelFormat.Rgb48 or PixelFormat.A8 or PixelFormat.Argb32 or PixelFormat.Abgr32 or PixelFormat.Bgr565 or PixelFormat.Rgba1010102 or PixelFormat.Cmyk32 or PixelFormat.Cmyk64 => false,
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    public static bool HasColor(PixelFormat format) => format switch
    {
        PixelFormat.A8 => false,
        PixelFormat.Rgba32 or PixelFormat.Bgra32 or PixelFormat.Rgb24 or PixelFormat.Rgba64 or PixelFormat.Gray8 or PixelFormat.Gray16 or PixelFormat.RgbaFloat or PixelFormat.RgbaHalf or PixelFormat.La16 or PixelFormat.La32 or PixelFormat.Rgb48 or PixelFormat.Argb32 or PixelFormat.Abgr32 or PixelFormat.Bgr565 or PixelFormat.Rgba1010102 or PixelFormat.Cmyk32 or PixelFormat.Cmyk64 or PixelFormat.GrayFloat or PixelFormat.GrayHalf or PixelFormat.LaFloat or PixelFormat.LaHalf => true,
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    public static bool IsCmyk(PixelFormat format) => format switch
    {
        PixelFormat.Cmyk32 or PixelFormat.Cmyk64 => true,
        PixelFormat.Rgba32 or PixelFormat.Bgra32 or PixelFormat.Rgb24 or PixelFormat.Rgba64 or PixelFormat.Gray8 or PixelFormat.Gray16 or PixelFormat.RgbaFloat or PixelFormat.RgbaHalf or PixelFormat.La16 or PixelFormat.La32 or PixelFormat.Rgb48 or PixelFormat.A8 or PixelFormat.Argb32 or PixelFormat.Abgr32 or PixelFormat.Bgr565 or PixelFormat.Rgba1010102 or PixelFormat.GrayFloat or PixelFormat.GrayHalf or PixelFormat.LaFloat or PixelFormat.LaHalf => false,
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };
}
