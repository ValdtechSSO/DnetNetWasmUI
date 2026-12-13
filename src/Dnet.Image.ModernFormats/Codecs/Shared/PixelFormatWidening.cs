// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal static class PixelFormatWidening
{
    public static bool IsWidened(PixelFormat format) => format is PixelFormat.La16 or PixelFormat.La32 or PixelFormat.Rgb48 or PixelFormat.A8 or PixelFormat.Argb32 or PixelFormat.Abgr32 or PixelFormat.Bgr565 or PixelFormat.Rgba1010102 or PixelFormat.GrayFloat or PixelFormat.GrayHalf or PixelFormat.LaFloat or PixelFormat.LaHalf;

    public static PixelFormat GetWidenedFormat(PixelFormat format) => format switch
    {
        PixelFormat.La16 or PixelFormat.A8 or PixelFormat.Argb32 or PixelFormat.Abgr32 => PixelFormat.Rgba32,
        PixelFormat.Bgr565 => PixelFormat.Rgb24,
        PixelFormat.La32 or PixelFormat.Rgb48 or PixelFormat.Rgba1010102 => PixelFormat.Rgba64,
        PixelFormat.GrayFloat or PixelFormat.LaFloat => PixelFormat.RgbaFloat,
        PixelFormat.GrayHalf or PixelFormat.LaHalf => PixelFormat.RgbaHalf,
        _ => format,
    };
}
